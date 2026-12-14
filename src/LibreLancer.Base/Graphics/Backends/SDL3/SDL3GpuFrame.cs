using System;
using System.Collections.Generic;
using System.Linq;
using LibreLancer.Platforms;

namespace LibreLancer.Graphics.Backends.SDL3Gpu;

/// <summary>Owns one SDL_GPU command-buffer frame through submission or cancellation.</summary>
internal sealed class SDL3GpuFrame : IDisposable
{
    private SDL3GpuCommandBuffer? commandBuffer;
    private readonly IntPtr device;
    private readonly SDL3GpuWorkQueue? workQueue;
    private readonly List<Action> retireAfterSubmit = new();
    private Dictionary<(string Target, string Pass, string Shader, IntPtr Vertex, IntPtr Fragment), (int Draws, long Vertices)>? drawCounts;
    private Dictionary<(string Target, string Pass, string Shader), int>? shaderSelections;
    private string? traceMarker;
    private static readonly bool traceDraws = Environment.GetEnvironmentVariable("LANCER_SDL_GPU_TRACE_DRAWS") == "1";
    private static readonly object traceLock = new();
    private static long nextTraceAt;
    private static int traceCount;
    internal static bool TraceDrawsEnabled => traceDraws;
    internal string? TraceMarker => traceMarker;

    internal void SetTraceMarker(string? marker)
    {
        if (traceDraws)
            traceMarker = marker;
    }

    public IntPtr Device => commandBuffer != null
        ? device
        : throw new ObjectDisposedException(nameof(SDL3GpuFrame));
    public IntPtr CommandBuffer => commandBuffer?.Handle ??
        throw new ObjectDisposedException(nameof(SDL3GpuFrame));
    private readonly IntPtr swapchainTexture;
    private readonly uint width;
    private readonly uint height;

    public IntPtr SwapchainTexture
    {
        get { EnsureActive(); return swapchainTexture; }
    }
    public uint Width
    {
        get { EnsureActive(); return width; }
    }
    public uint Height
    {
        get { EnsureActive(); return height; }
    }

    private SDL3GpuFrame(IntPtr device, SDL3GpuCommandBuffer commandBuffer,
        IntPtr swapchainTexture, uint width, uint height, SDL3GpuWorkQueue? workQueue)
    {
        this.device = device;
        this.commandBuffer = commandBuffer;
        this.swapchainTexture = swapchainTexture;
        this.width = width;
        this.height = height;
        this.workQueue = workQueue;
    }

    /// <summary>Returns null when SDL has no drawable swapchain image, such as while minimized.</summary>
    public static SDL3GpuFrame? TryAcquire(IntPtr device, SDL3GpuWindowBinding window,
        SDL3GpuWorkQueue? workQueue = null)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (window.Device != device)
            throw new ArgumentException("SDL_GPU frame and window binding must use the same device.", nameof(window));
        if (workQueue != null && workQueue.Device != device)
            throw new ArgumentException("SDL_GPU frame and retirement queue must use the same device.", nameof(workQueue));
        var commandBuffer = SDL3GpuCommandBuffer.Acquire(device);
        try
        {
            if (!window.TryAcquire(commandBuffer.Handle, out var texture, out var width, out var height))
            {
                commandBuffer.Dispose();
                return null;
            }
            return new SDL3GpuFrame(device, commandBuffer, texture, width, height, workQueue);
        }
        catch
        {
            commandBuffer.Dispose();
            throw;
        }
    }

    /// <summary>Creates a command-buffer frame for rendering to owned offscreen targets.</summary>
    public static SDL3GpuFrame CreateOffscreen(IntPtr device, uint width, uint height,
        SDL3GpuWorkQueue workQueue)
    {
        if (device == IntPtr.Zero)
            throw new ArgumentException("SDL_GPU device handle is null.", nameof(device));
        ArgumentNullException.ThrowIfNull(workQueue);
        if (workQueue.Device != device)
            throw new ArgumentException("SDL_GPU offscreen frame and retirement queue must use the same device.", nameof(workQueue));
        if (width == 0 || height == 0)
            throw new ArgumentOutOfRangeException(nameof(width));
        return new SDL3GpuFrame(device, SDL3GpuCommandBuffer.Acquire(device),
            IntPtr.Zero, width, height, workQueue);
    }

    private void EnsureActive()
    {
        ObjectDisposedException.ThrowIf(commandBuffer == null, this);
    }

    internal void RecordDraw(string target, string shader, IntPtr vertexShader, IntPtr fragmentShader, uint vertices)
    {
        if (!traceDraws)
            return;
        var key = (target, traceMarker ?? "<unmarked>", shader, vertexShader, fragmentShader);
        drawCounts ??= new();
        drawCounts.TryGetValue(key, out var count);
        drawCounts[key] = (count.Draws + 1, count.Vertices + vertices);
    }

    internal void RecordShaderSelection(string target, string shader)
    {
        if (!traceDraws)
            return;
        shaderSelections ??= new();
        var key = (target, traceMarker ?? "<unmarked>", shader);
        shaderSelections.TryGetValue(key, out var count);
        shaderSelections[key] = count + 1;
    }

    internal void LogDrawTrace()
    {
        if (!traceDraws || (drawCounts == null && shaderSelections == null))
            return;
        lock (traceLock)
        {
            var now = Environment.TickCount64;
            if (traceCount >= 30 || now < nextTraceAt)
                return;
            traceCount++;
            nextTraceAt = now + 1000;
        }
        var summary = drawCounts?.OrderByDescending(x => x.Value.Draws).Take(16)
            .Select(x => $"{x.Key.Target} {x.Key.Pass} {x.Key.Shader} vs=0x{(nuint)x.Key.Vertex:X}/fs=0x{(nuint)x.Key.Fragment:X}:draws={x.Value.Draws},vertices={x.Value.Vertices}");
        var selections = shaderSelections?.OrderByDescending(x => x.Value).Take(16)
            .Select(x => $"{x.Key.Target} {x.Key.Pass} {x.Key.Shader}:{x.Value}");
        var draws = 0;
        long vertices = 0;
        if (drawCounts != null)
        {
            foreach (var item in drawCounts.Values)
            {
                draws += item.Draws;
                vertices += item.Vertices;
            }
        }
        FLLog.Info("Graphics", $"SDL_GPU frame draw trace {width}x{height}: calls={draws}, vertices={vertices}, shader-pairs={drawCounts?.Count ?? 0}; selected=[{string.Join("; ", selections ?? Array.Empty<string>())}]; draws=[{string.Join("; ", summary ?? Array.Empty<string>())}]");
    }

    public IntPtr SubmitAndAcquireFence()
    {
        if (retireAfterSubmit.Count != 0)
            throw new InvalidOperationException("Use SDL3GpuFrame.Submit() when frame-owned resources are pending retirement.");
        var owned = commandBuffer ?? throw new ObjectDisposedException(nameof(SDL3GpuFrame));
        var fence = owned.SubmitAndAcquireFence();
        commandBuffer = null;
        return fence;
    }

    /// <summary>Defers a native resource release until this frame's submitted commands finish.</summary>
    public void RetireAfterSubmit(Action release)
    {
        ArgumentNullException.ThrowIfNull(release);
        EnsureActive();
        if (workQueue == null)
            throw new InvalidOperationException("Frame resource retirement requires an SDL_GPU work queue.");
        retireAfterSubmit.Add(release);
    }

    /// <summary>Submits this frame and transfers its fence to the retirement queue when needed.</summary>
    public void Submit()
    {
        var owned = commandBuffer ?? throw new ObjectDisposedException(nameof(SDL3GpuFrame));
        if (retireAfterSubmit.Count == 0)
        {
            owned.Submit();
            commandBuffer = null;
            return;
        }

        var queue = workQueue ?? throw new InvalidOperationException("Frame resource retirement requires an SDL_GPU work queue.");
        var fence = owned.SubmitAndAcquireFence();
        commandBuffer = null;
        var callbacks = retireAfterSubmit.ToArray();
        retireAfterSubmit.Clear();
        try
        {
            queue.RetireAfterFence(fence, () => ReleaseAll(callbacks));
        }
        catch
        {
            // The frame is already queued. Drain it before releasing resources if
            // ownership of its fence could not be transferred to the queue.
            var idle = SDL3.SDL_WaitForGPUIdle(device);
            SDL3.SDL_ReleaseGPUFence(device, fence);
            if (!idle)
                throw new InvalidOperationException($"SDL_GPU frame retirement registration failed and the device could not be drained: {SDL3.SDL_GetError()}");
            ReleaseAll(callbacks);
            throw;
        }
    }

    public void Dispose()
    {
        var owned = commandBuffer;
        commandBuffer = null;
        if (owned == null)
            return;
        try
        {
            owned.Dispose();
        }
        finally
        {
            if (retireAfterSubmit.Count > 0)
            {
                var callbacks = retireAfterSubmit.ToArray();
                retireAfterSubmit.Clear();
                if (workQueue != null)
                {
                    try { workQueue.AfterGpuWork(() => ReleaseAll(callbacks)); }
                    catch
                    {
                        if (!SDL3.SDL_WaitForGPUIdle(device))
                            throw new InvalidOperationException($"SDL_GPU frame cancellation could not retire resources because the device did not become idle: {SDL3.SDL_GetError()}");
                        ReleaseAll(callbacks);
                        throw;
                    }
                }
                else
                    ReleaseAll(callbacks);
            }
        }
    }

    private static void ReleaseAll(Action[] callbacks)
    {
        List<Exception>? errors = null;
        foreach (var callback in callbacks)
        {
            try { callback(); }
            catch (Exception exception) { (errors ??= new()).Add(exception); }
        }
        if (errors != null)
            throw new AggregateException("SDL_GPU frame resource retirement failed.", errors);
    }
}
