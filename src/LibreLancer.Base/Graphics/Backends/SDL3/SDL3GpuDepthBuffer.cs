using System;
using LibreLancer.Graphics.Backends;
using LibreLancer.Platforms;

namespace LibreLancer.Graphics.Backends.SDL3Gpu;

/// <summary>Owns an SDL_GPU depth/stencil attachment with deferred device-safe release.</summary>
internal sealed class SDL3GpuDepthBuffer : IDepthBuffer
{
    private readonly SDL3GpuTexture texture;
    public uint Width => texture.Width;
    public uint Height => texture.Height;
    public bool HasStencil { get; }
    public SDL3GpuTexture Resource => texture;

    public SDL3GpuDepthBuffer(IntPtr device, SDL3GpuWorkQueue workQueue, int width, int height,
        bool stencil = false)
    {
        if (device == IntPtr.Zero)
            throw new ArgumentException("SDL_GPU device handle is null.", nameof(device));
        ArgumentNullException.ThrowIfNull(workQueue);
        if (workQueue.Device != device)
            throw new ArgumentException("SDL_GPU depth buffer and retirement queue must use the same device.", nameof(workQueue));
        if (width <= 0 || height <= 0)
            throw new ArgumentOutOfRangeException(nameof(width));

        HasStencil = stencil;
        var usage = SDL3.SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_DEPTH_STENCIL_TARGET;
        var format = SelectFormat(device, stencil, usage);
        var handle = SDL3.SDL_CreateGPUTexture(device, new SDL3.SDL_GPUTextureCreateInfo
        {
            type = SDL3.SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_2D,
            format = format,
            usage = usage,
            width = (uint)width,
            height = (uint)height,
            layer_count_or_depth = 1,
            num_levels = 1,
            sample_count = SDL3.SDL_GPUSampleCount.SDL_GPU_SAMPLECOUNT_1
        });
        if (handle == IntPtr.Zero)
            throw new InvalidOperationException($"Creating SDL_GPU depth buffer failed: {SDL3.SDL_GetError()}");
        try
        {
            texture = new SDL3GpuTexture(device, handle, workQueue, format, usage,
                (uint)width, (uint)height, 1, 1);
        }
        catch
        {
            SDL3.SDL_ReleaseGPUTexture(device, handle);
            throw;
        }
    }

    public void Dispose() => texture.Dispose();

    private static SDL3.SDL_GPUTextureFormat SelectFormat(IntPtr device, bool stencil,
        SDL3.SDL_GPUTextureUsageFlags usage)
    {
        ReadOnlySpan<SDL3.SDL_GPUTextureFormat> candidates = stencil
            ? [SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_D32_FLOAT_S8_UINT,
                SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_D24_UNORM_S8_UINT]
            : [SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_D32_FLOAT,
                SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_D24_UNORM,
                SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_D16_UNORM];
        foreach (var format in candidates)
        {
            if (SDL3.SDL_GPUTextureSupportsFormat(device, format,
                    SDL3.SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_2D, usage))
                return format;
        }
        throw new NotSupportedException($"SDL_GPU device does not support a {(stencil ? "stencil" : "depth")} attachment format.");
    }
}
