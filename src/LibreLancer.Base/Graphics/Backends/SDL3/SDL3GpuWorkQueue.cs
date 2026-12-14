using System;
using System.Collections.Generic;
using LibreLancer.Platforms;

namespace LibreLancer.Graphics.Backends.SDL3Gpu;

/// <summary>Retires GPU resources after the SDL_GPU queue has completed their last use.</summary>
internal sealed class SDL3GpuWorkQueue : IDisposable
{
    private readonly List<(IntPtr Fence, Action Callback)> pending = new();
    private IntPtr device;
    public IntPtr Device => device != IntPtr.Zero
        ? device
        : throw new ObjectDisposedException(nameof(SDL3GpuWorkQueue));

    public SDL3GpuWorkQueue(IntPtr device)
    {
        if (device == IntPtr.Zero)
            throw new ArgumentException("SDL_GPU device handle is null.", nameof(device));
        this.device = device;
    }

    public void AfterGpuWork(Action release)
    {
        ArgumentNullException.ThrowIfNull(release);
        EnsureDevice();

        using var commandBuffer = SDL3GpuCommandBuffer.Acquire(device);
        var fence = commandBuffer.SubmitAndAcquireFence();
        pending.Add((fence, release));
    }

    /// <summary>Takes ownership of a fence produced by a submitted frame.</summary>
    public void RetireAfterFence(IntPtr fence, Action release)
    {
        ArgumentNullException.ThrowIfNull(release);
        EnsureDevice();
        if (fence == IntPtr.Zero)
            throw new ArgumentException("SDL_GPU fence handle is null.", nameof(fence));
        pending.Add((fence, release));
    }

    public void QueryFences()
    {
        EnsureDevice();
        List<Exception>? errors = null;
        while (pending.Count > 0)
        {
            var entry = pending[0];
            if (!SDL3.SDL_QueryGPUFence(device, entry.Fence))
                break;

            SDL3.SDL_ReleaseGPUFence(device, entry.Fence);
            pending.RemoveAt(0);
            try { entry.Callback(); }
            catch (Exception ex) { (errors ??= new()).Add(ex); }
        }

        if (errors != null)
            throw new AggregateException("SDL_GPU resource retirement callbacks failed", errors);
    }

    public void CompleteGpuWork()
    {
        EnsureDevice();
        if (!SDL3.SDL_WaitForGPUIdle(device))
            throw Failure("Waiting for SDL_GPU work to complete failed; resources remain pending");

        List<Exception>? errors = null;
        while (pending.Count > 0)
        {
            var entry = pending[0];
            SDL3.SDL_ReleaseGPUFence(device, entry.Fence);
            pending.RemoveAt(0);
            try { entry.Callback(); }
            catch (Exception ex) { (errors ??= new()).Add(ex); }
        }

        if (errors != null)
            throw new AggregateException("SDL_GPU resource retirement callbacks failed", errors);
    }

    public void Dispose()
    {
        if (device == IntPtr.Zero)
            return;
        CompleteGpuWork();
        device = IntPtr.Zero;
    }

    private void EnsureDevice()
    {
        ObjectDisposedException.ThrowIf(device == IntPtr.Zero, this);
    }

    private static InvalidOperationException Failure(string operation) =>
        new($"{operation}: {SDL3.SDL_GetError()}");
}
