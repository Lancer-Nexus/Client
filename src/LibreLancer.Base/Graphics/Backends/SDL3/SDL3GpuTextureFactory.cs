using System;
using LibreLancer.Graphics;
using LibreLancer.Platforms;

namespace LibreLancer.Graphics.Backends.SDL3Gpu;

internal enum SDL3GpuTextureAccess
{
    Sampled,
    GraphicsStorageRead
}

/// <summary>Centralizes SDL_GPU texture creation by the access declared at allocation time.</summary>
internal static class SDL3GpuTextureFactory
{
    public static SDL3GpuTexture2D Create2D(IntPtr device, SDL3GpuWorkQueue workQueue,
        SDL3GpuBufferHost uploads, int width, int height, bool mipMaps, SurfaceFormat format,
        SDL3GpuTextureAccess access = SDL3GpuTextureAccess.Sampled) =>
        new(device, workQueue, uploads, width, height, mipMaps, format,
            graphicsStorageReadOnly: access switch
            {
                SDL3GpuTextureAccess.Sampled => false,
                SDL3GpuTextureAccess.GraphicsStorageRead => true,
                _ => throw new ArgumentOutOfRangeException(nameof(access), access, null)
            });

    public static SDL3GpuTextureCube CreateCube(IntPtr device, SDL3GpuWorkQueue workQueue,
        SDL3GpuBufferHost uploads, int size, bool mipMaps, SurfaceFormat format,
        SDL3GpuTextureAccess access = SDL3GpuTextureAccess.Sampled) =>
        new(device, workQueue, uploads, size, mipMaps, format,
            graphicsStorageReadOnly: access switch
            {
                SDL3GpuTextureAccess.Sampled => false,
                SDL3GpuTextureAccess.GraphicsStorageRead => true,
                _ => throw new ArgumentOutOfRangeException(nameof(access), access, null)
            });
}
