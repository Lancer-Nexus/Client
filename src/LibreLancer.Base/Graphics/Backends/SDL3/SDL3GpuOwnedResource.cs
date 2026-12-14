using System;

namespace LibreLancer.Graphics.Backends.SDL3Gpu;

/// <summary>Defers release of an SDL_GPU handle until its last submitted use completes.</summary>
internal sealed class SDL3GpuOwnedResource : IDisposable
{
    private readonly IntPtr device;
    private readonly SDL3GpuWorkQueue workQueue;
    private readonly Action<IntPtr, IntPtr> release;
    private IntPtr handle;

    public IntPtr Device => device;

    public IntPtr Handle => handle != IntPtr.Zero
        ? handle
        : throw new ObjectDisposedException(nameof(SDL3GpuOwnedResource));

    public SDL3GpuOwnedResource(IntPtr device, IntPtr handle, SDL3GpuWorkQueue workQueue,
        Action<IntPtr, IntPtr> release)
    {
        if (device == IntPtr.Zero)
            throw new ArgumentException("SDL_GPU device handle is null.", nameof(device));
        if (handle == IntPtr.Zero)
            throw new ArgumentException("SDL_GPU resource handle is null.", nameof(handle));
        ArgumentNullException.ThrowIfNull(workQueue);
        ArgumentNullException.ThrowIfNull(release);
        if (workQueue.Device != device)
            throw new ArgumentException("SDL_GPU resource and retirement queue must use the same device.", nameof(workQueue));
        this.device = device;
        this.handle = handle;
        this.workQueue = workQueue;
        this.release = release;
    }

    public void Dispose()
    {
        var owned = handle;
        if (owned == IntPtr.Zero)
            return;

        workQueue.AfterGpuWork(() => release(device, owned));
        handle = IntPtr.Zero;
    }

    /// <summary>Transfers the native handle to a caller that will retire it by another lifetime.</summary>
    public IntPtr Detach()
    {
        var owned = Handle;
        handle = IntPtr.Zero;
        return owned;
    }
}
