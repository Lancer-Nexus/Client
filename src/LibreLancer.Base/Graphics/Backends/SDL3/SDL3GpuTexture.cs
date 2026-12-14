using System;
using LibreLancer.Platforms;

namespace LibreLancer.Graphics.Backends.SDL3Gpu;

/// <summary>Owns an SDL_GPU texture and records the metadata required by backend bindings.</summary>
internal sealed class SDL3GpuTexture : IDisposable
{
    private readonly SDL3GpuOwnedResource resource;

    public IntPtr Device => resource.Device;
    public IntPtr Handle => resource.Handle;
    public SDL3.SDL_GPUTextureFormat Format { get; }
    public SDL3.SDL_GPUTextureUsageFlags Usage { get; }
    public uint Width { get; }
    public uint Height { get; }
    public uint LayerCount { get; }
    public uint LevelCount { get; }

    public SDL3GpuTexture(IntPtr device, IntPtr handle, SDL3GpuWorkQueue workQueue,
        SDL3.SDL_GPUTextureFormat format, SDL3.SDL_GPUTextureUsageFlags usage,
        uint width, uint height, uint layerCount, uint levelCount)
    {
        if (format == SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_INVALID)
            throw new ArgumentOutOfRangeException(nameof(format));
        if (width == 0 || height == 0 || layerCount == 0 || levelCount == 0)
            throw new ArgumentOutOfRangeException(nameof(width), "SDL_GPU texture dimensions and levels must be nonzero.");
        resource = new SDL3GpuOwnedResource(device, handle, workQueue, SDL3.SDL_ReleaseGPUTexture);
        Format = format;
        Usage = usage;
        Width = width;
        Height = height;
        LayerCount = layerCount;
        LevelCount = levelCount;
    }

    public void Dispose() => resource.Dispose();
}
