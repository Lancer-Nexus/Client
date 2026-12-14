using System;
using LibreLancer.Graphics;
using LibreLancer.Platforms;

namespace LibreLancer.Graphics.Backends.SDL3Gpu;

/// <summary>Provides upload and draw operations required by SDL_GPU-backed mesh buffers.</summary>
internal interface ISDL3GpuBufferHost
{
    IntPtr Device { get; }
    SDL3GpuBuffer CreateBuffer(uint sizeInBytes, SDL3.SDL_GPUBufferUsageFlags usage);
    SDL3GpuBuffer ExpandBuffer(SDL3GpuBuffer source, uint newSizeInBytes, uint preserveSizeInBytes);
    void UploadBuffer(SDL3GpuBuffer destination, uint offsetInBytes, ReadOnlySpan<byte> data);

    void Draw(SDL3GpuVertexBuffer vertexBuffer, PrimitiveTypes primitiveType,
        int baseVertex, int startIndex, int primitiveCount);
    void Draw(SDL3GpuVertexBuffer vertexBuffer, PrimitiveTypes primitiveType,
        int startVertex, int primitiveCount);
    void DrawImmediateElements(SDL3GpuVertexBuffer vertexBuffer, PrimitiveTypes primitiveType,
        int baseVertex, ReadOnlySpan<ushort> indices);
}
