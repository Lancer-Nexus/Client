using System;
using LibreLancer.Graphics;
using LibreLancer.Platforms;

namespace LibreLancer.Graphics.Backends.SDL3Gpu;

/// <summary>Reuses the readable final color/depth target used to render SDL_GPU screen frames.</summary>
internal sealed class SDL3GpuPresentationTargetCache : IDisposable
{
    private readonly IntPtr device;
    private readonly SDL3GpuWorkQueue workQueue;
    private readonly SDL3GpuBufferHost buffers;
    private readonly int ownerThread = Environment.CurrentManagedThreadId;
    private SDL3GpuTexture2D? color;
    private SDL3GpuDepthBuffer? depth;
    private SDL3GpuRenderTarget2D? target;
    private bool disposed;

    public IntPtr Device => device;

    public SDL3GpuPresentationTargetCache(IntPtr device, SDL3GpuWorkQueue workQueue,
        SDL3GpuBufferHost buffers)
    {
        if (device == IntPtr.Zero)
            throw new ArgumentException("SDL_GPU device handle is null.", nameof(device));
        ArgumentNullException.ThrowIfNull(workQueue);
        ArgumentNullException.ThrowIfNull(buffers);
        if (workQueue.Device != device || buffers.Device != device)
            throw new ArgumentException("SDL_GPU presentation target, buffers and work queue must use the same device.");
        this.device = device;
        this.workQueue = workQueue;
        this.buffers = buffers;
    }

    public SDL3GpuRenderTarget2D Get(int width, int height)
    {
        CheckThread();
        ObjectDisposedException.ThrowIf(disposed, this);
        if (width <= 0 || height <= 0)
            throw new ArgumentOutOfRangeException(nameof(width));
        if (target is { } current && current.Width == width && current.Height == height)
            return current;

        SDL3GpuTexture2D? replacementColor = null;
        SDL3GpuDepthBuffer? replacementDepth = null;
        SDL3GpuRenderTarget2D? replacementTarget = null;
        try
        {
            replacementColor = SDL3GpuTextureFactory.Create2D(device, workQueue, buffers,
                width, height, mipMaps: false, SurfaceFormat.Bgra8);
            if ((replacementColor.Resource.Usage & SDL3.SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_COLOR_TARGET) == 0)
                throw new NotSupportedException("SDL_GPU device cannot use BGRA8 textures as color targets.");
            replacementDepth = new SDL3GpuDepthBuffer(device, workQueue, width, height);
            replacementTarget = new SDL3GpuRenderTarget2D(replacementColor, replacementDepth);

            var previousTarget = target;
            var previousColor = color;
            var previousDepth = depth;
            target = replacementTarget;
            color = replacementColor;
            depth = replacementDepth;
            replacementTarget = null;
            replacementColor = null;
            replacementDepth = null;
            DisposeOwned(previousTarget, previousColor, previousDepth);
            return target;
        }
        catch
        {
            replacementTarget?.Dispose();
            replacementColor?.Dispose();
            replacementDepth?.Dispose();
            throw;
        }
    }

    public void Readback(Span<Bgra8> pixels, int width, int height)
    {
        CheckThread();
        ObjectDisposedException.ThrowIf(disposed, this);
        var activeTarget = target ?? throw new InvalidOperationException("SDL_GPU presentation target has not rendered a frame yet.");
        if (activeTarget.Width != width || activeTarget.Height != height)
            throw new ArgumentException("SDL_GPU screenshot dimensions must match the rendered presentation target.");
        var pixelCount = checked(width * height);
        if (pixels.Length < pixelCount)
            throw new ArgumentException("SDL_GPU screenshot destination is too small.", nameof(pixels));
        var data = new Bgra8[pixelCount];
        color!.GetData(data);
        data.AsSpan().CopyTo(pixels);
    }

    public void Dispose()
    {
        CheckThread();
        if (disposed)
            return;
        disposed = true;
        var oldTarget = target;
        var oldColor = color;
        var oldDepth = depth;
        target = null;
        color = null;
        depth = null;
        DisposeOwned(oldTarget, oldColor, oldDepth);
    }

    private static void DisposeOwned(SDL3GpuRenderTarget2D? target,
        SDL3GpuTexture2D? color, SDL3GpuDepthBuffer? depth)
    {
        Exception? error = null;
        try { target?.Dispose(); }
        catch (Exception exception) { error = exception; }
        try { color?.Dispose(); }
        catch (Exception exception) { error = error == null ? exception : new AggregateException(error, exception); }
        try { depth?.Dispose(); }
        catch (Exception exception) { error = error == null ? exception : new AggregateException(error, exception); }
        if (error != null)
            throw error;
    }

    private void CheckThread()
    {
        if (Environment.CurrentManagedThreadId != ownerThread)
            throw new InvalidOperationException("SDL_GPU presentation targets must be accessed on their render thread.");
    }
}
