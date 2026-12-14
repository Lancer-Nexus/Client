using System;
using LibreLancer.Platforms;

namespace LibreLancer.Graphics.Backends.SDL3Gpu;

/// <summary>Reuses the SDL_GPU depth attachment across frames and replaces it only when the drawable size changes.</summary>
internal sealed class SDL3GpuSwapchainDepthCache : IDisposable
{
    private readonly IntPtr device;
    private readonly SDL3GpuWorkQueue workQueue;
    private SDL3GpuDepthBuffer? depth;
    private int ownerThread = Environment.CurrentManagedThreadId;
    private bool disposed;

    public IntPtr Device => device;

    public SDL3GpuSwapchainDepthCache(IntPtr device, SDL3GpuWorkQueue workQueue)
    {
        if (device == IntPtr.Zero)
            throw new ArgumentException("SDL_GPU device handle is null.", nameof(device));
        ArgumentNullException.ThrowIfNull(workQueue);
        if (workQueue.Device != device)
            throw new ArgumentException("SDL_GPU depth cache and work queue must use the same device.", nameof(workQueue));
        this.device = device;
        this.workQueue = workQueue;
    }

    public SDL3GpuDepthBuffer Get(int width, int height)
    {
        CheckThread();
        ObjectDisposedException.ThrowIf(disposed, this);
        if (width <= 0 || height <= 0)
            throw new ArgumentOutOfRangeException(nameof(width));
        if (depth is { } current && current.Width == (uint)width && current.Height == (uint)height)
            return current;

        var replacement = new SDL3GpuDepthBuffer(device, workQueue, width, height);
        var previous = depth;
        depth = replacement;
        previous?.Dispose();
        return replacement;
    }

    public void Dispose()
    {
        CheckThread();
        if (disposed)
            return;
        disposed = true;
        var owned = depth;
        depth = null;
        owned?.Dispose();
    }

    private void CheckThread()
    {
        if (Environment.CurrentManagedThreadId != ownerThread)
            throw new InvalidOperationException("SDL_GPU depth cache operations require its render thread.");
    }
}
