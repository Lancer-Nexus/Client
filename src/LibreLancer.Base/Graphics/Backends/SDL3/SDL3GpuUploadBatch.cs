using System;
using LibreLancer.Platforms;

namespace LibreLancer.Graphics.Backends.SDL3Gpu;

/// <summary>Records resource uploads into one SDL_GPU copy pass and one command-buffer submission.</summary>
internal sealed class SDL3GpuUploadBatch : IDisposable
{
    private readonly SDL3GpuCommandBuffer commandBuffer;
    public IntPtr Device { get; }
    private IntPtr copyPass;
    private bool submitted;

    public int UploadCount { get; private set; }

    public SDL3GpuUploadBatch(IntPtr device)
    {
        if (device == IntPtr.Zero)
            throw new ArgumentException("SDL_GPU device handle is null.", nameof(device));
        Device = device;
        commandBuffer = SDL3GpuCommandBuffer.Acquire(device);
        copyPass = SDL3.SDL_BeginGPUCopyPass(commandBuffer.Handle);
        if (copyPass == IntPtr.Zero)
        {
            try { commandBuffer.Dispose(); }
            catch { /* Preserve the original copy-pass creation failure. */ }
            throw Failure("Beginning the SDL_GPU upload batch copy pass failed");
        }
    }

    public void UploadBuffer(in SDL3.SDL_GPUTransferBufferLocation source,
        in SDL3.SDL_GPUBufferRegion destination, bool cycle = false)
    {
        EnsureRecording();
        SDL3.SDL_UploadToGPUBuffer(copyPass, source, destination, cycle);
        UploadCount++;
    }

    public void CopyBuffer(in SDL3.SDL_GPUBufferLocation source,
        in SDL3.SDL_GPUBufferLocation destination, uint size, bool cycle = false)
    {
        EnsureRecording();
        if (size == 0)
            throw new ArgumentOutOfRangeException(nameof(size));
        SDL3.SDL_CopyGPUBufferToBuffer(copyPass, source, destination, size, cycle);
        UploadCount++;
    }

    public void UploadTexture(in SDL3.SDL_GPUTextureTransferInfo source,
        in SDL3.SDL_GPUTextureRegion destination, bool cycle = false)
    {
        EnsureRecording();
        SDL3.SDL_UploadToGPUTexture(copyPass, source, destination, cycle);
        UploadCount++;
    }

    public void Submit()
    {
        EnsureRecording();
        var pass = copyPass;
        copyPass = IntPtr.Zero;
        SDL3.SDL_EndGPUCopyPass(pass);
        commandBuffer.Submit();
        submitted = true;
    }

    public void Dispose()
    {
        if (copyPass != IntPtr.Zero)
        {
            var pass = copyPass;
            copyPass = IntPtr.Zero;
            SDL3.SDL_EndGPUCopyPass(pass);
        }
        commandBuffer.Dispose();
    }

    private void EnsureRecording()
    {
        ObjectDisposedException.ThrowIf(submitted || copyPass == IntPtr.Zero, this);
    }

    private static InvalidOperationException Failure(string operation) =>
        new($"{operation}: {SDL3.SDL_GetError()}");
}
