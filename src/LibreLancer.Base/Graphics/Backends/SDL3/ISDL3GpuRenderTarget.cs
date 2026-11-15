using System;
using LibreLancer.Graphics.Backends;

namespace LibreLancer.Graphics.Backends.SDL3Gpu;

/// <summary>Shared attachment and pass contract for SDL_GPU render targets.</summary>
internal interface ISDL3GpuRenderTarget : IRenderTarget
{
    int Width { get; }
    int Height { get; }
    int SampleCount { get; }
    IntPtr Device { get; }
    SDL3.SDL_GPUTextureFormat GpuColorFormat { get; }
    SDL3.SDL_GPUTextureFormat GpuDepthFormat { get; }
    SDL3GpuTexture BlitColorResource { get; }
    bool HasActiveSession { get; }
    SDL3GpuRenderPass BeginPass(IntPtr device, IntPtr commandBuffer, SDL3.SDL_FColor clearColor,
        float clearDepth = 1.0f, bool clearColorAttachment = true,
        bool clearDepthAttachment = true, bool clearStencilAttachment = true);
    void AttachSession(SDL3GpuOffscreenSession session);
    void DetachSession(SDL3GpuOffscreenSession session);
    void EnsureActive();
}
