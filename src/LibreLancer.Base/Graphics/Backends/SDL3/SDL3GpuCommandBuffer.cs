using System;
using LibreLancer.Platforms;

namespace LibreLancer.Graphics.Backends.SDL3Gpu;

/// <summary>Owns one acquired SDL_GPU command buffer until it is submitted or cancelled.</summary>
internal sealed class SDL3GpuCommandBuffer : IDisposable
{
    private IntPtr commandBuffer;

    public IntPtr Handle => commandBuffer != IntPtr.Zero
        ? commandBuffer
        : throw new ObjectDisposedException(nameof(SDL3GpuCommandBuffer));

    private SDL3GpuCommandBuffer(IntPtr commandBuffer) => this.commandBuffer = commandBuffer;

    public static SDL3GpuCommandBuffer Acquire(IntPtr device)
    {
        if (device == IntPtr.Zero)
            throw new ArgumentException("SDL_GPU device handle is null.", nameof(device));
        var commandBuffer = SDL3.SDL_AcquireGPUCommandBuffer(device);
        if (commandBuffer == IntPtr.Zero)
            throw Failure("Acquiring an SDL_GPU command buffer failed");
        return new SDL3GpuCommandBuffer(commandBuffer);
    }

    public static void SubmitCopy(IntPtr device, Action<IntPtr> encodeCopyPass)
    {
        ArgumentNullException.ThrowIfNull(encodeCopyPass);
        using var commandBuffer = Acquire(device);
        var copyPass = SDL3.SDL_BeginGPUCopyPass(commandBuffer.Handle);
        if (copyPass == IntPtr.Zero)
            throw Failure("Beginning the SDL_GPU copy pass failed");
        try
        {
            encodeCopyPass(copyPass);
        }
        finally
        {
            SDL3.SDL_EndGPUCopyPass(copyPass);
        }
        commandBuffer.Submit();
    }

    public void Submit()
    {
        var handle = Handle;
        if (!SDL3.SDL_SubmitGPUCommandBuffer(handle))
            throw Failure("Submitting the SDL_GPU command buffer failed");
        commandBuffer = IntPtr.Zero;
    }

    public IntPtr SubmitAndAcquireFence()
    {
        var handle = Handle;
        var fence = SDL3.SDL_SubmitGPUCommandBufferAndAcquireFence(handle);
        if (fence == IntPtr.Zero)
            throw Failure("Submitting the SDL_GPU command buffer and acquiring a fence failed");
        commandBuffer = IntPtr.Zero;
        return fence;
    }

    public void Dispose()
    {
        var handle = commandBuffer;
        if (handle == IntPtr.Zero)
            return;
        commandBuffer = IntPtr.Zero;
        if (!SDL3.SDL_CancelGPUCommandBuffer(handle))
            throw Failure("Cancelling the unsubmitted SDL_GPU command buffer failed");
    }

    private static InvalidOperationException Failure(string operation) =>
        new($"{operation}: {SDL3.SDL_GetError()}");
}
