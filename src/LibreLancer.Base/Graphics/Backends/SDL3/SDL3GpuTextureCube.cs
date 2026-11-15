using System;
using System.Runtime.InteropServices;
using LibreLancer.Graphics.Backends;
using LibreLancer.Platforms;

namespace LibreLancer.Graphics.Backends.SDL3Gpu;

/// <summary>Uploads engine cubemap faces into one SDL_GPU cube texture.</summary>
internal sealed class SDL3GpuTextureCube : ITextureCube
{
    private readonly SDL3GpuBufferHost uploads;
    private readonly SDL3GpuTexture texture;
    private readonly SDL3GpuTexture2D.FormatInfo formatInfo;
    private bool disposed;
    private int maxLevel;

    public int Size { get; }
    public SurfaceFormat Format { get; }
    public int EstimatedTextureMemory { get; }
    public int LevelCount => checked((int)texture.LevelCount);
    public bool IsDisposed => disposed;
    public SDL3GpuTexture Resource => !disposed ? texture : throw new ObjectDisposedException(nameof(SDL3GpuTextureCube));

    public SDL3GpuTextureCube(IntPtr device, SDL3GpuWorkQueue workQueue,
        SDL3GpuBufferHost uploads, int size, bool mipMap, SurfaceFormat format,
        bool graphicsStorageReadOnly = false)
    {
        if (device == IntPtr.Zero)
            throw new ArgumentException("SDL_GPU device handle is null.", nameof(device));
        ArgumentNullException.ThrowIfNull(workQueue);
        ArgumentNullException.ThrowIfNull(uploads);
        if (workQueue.Device != device || uploads.Device != device)
            throw new ArgumentException("SDL_GPU cubemap, upload host and work queue must use the same device.");
        if (size <= 0)
            throw new ArgumentOutOfRangeException(nameof(size));
        if (format == SurfaceFormat.Depth)
            throw new NotSupportedException("SDL_GPU depth cubemaps are not supported by the current color upload path.");

        Size = size;
        Format = format;
        this.uploads = uploads;
        formatInfo = SDL3GpuTexture2D.GetFormatInfo(format, device);
        if (graphicsStorageReadOnly && formatInfo.Compressed)
            throw new NotSupportedException($"SDL_GPU {format} cubemaps cannot use graphics storage-read usage.");
        var levels = mipMap ? SDL3GpuTexture2D.CalculateMipLevels(size, size) : 1;
        var usage = graphicsStorageReadOnly
            ? SDL3.SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_GRAPHICS_STORAGE_READ
            : SDL3.SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_SAMPLER;
        if (!SDL3.SDL_GPUTextureSupportsFormat(device, formatInfo.GpuFormat,
                SDL3.SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_CUBE, usage))
            throw new NotSupportedException($"SDL_GPU device does not support {format} cubemaps with usage {usage}.");

        var handle = SDL3.SDL_CreateGPUTexture(device, new SDL3.SDL_GPUTextureCreateInfo
        {
            type = SDL3.SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_CUBE,
            format = formatInfo.GpuFormat,
            usage = usage,
            width = (uint)size,
            height = (uint)size,
            layer_count_or_depth = 6,
            num_levels = (uint)levels,
            sample_count = SDL3.SDL_GPUSampleCount.SDL_GPU_SAMPLECOUNT_1
        });
        if (handle == IntPtr.Zero)
            throw new InvalidOperationException($"Creating SDL_GPU {format} cubemap failed: {SDL3.SDL_GetError()}");
        try
        {
            texture = new SDL3GpuTexture(device, handle, workQueue, formatInfo.GpuFormat,
                usage, (uint)size, (uint)size, 6, (uint)levels);
        }
        catch
        {
            SDL3.SDL_ReleaseGPUTexture(device, handle);
            throw;
        }

        long bytesPerFace = 0;
        for (var level = 0; level < levels; level++)
        {
            var dimension = Math.Max(1, size >> level);
            bytesPerFace += SDL3GpuTexture2D.RequiredBytes(dimension, dimension, formatInfo);
        }
        EstimatedTextureMemory = checked((int)(bytesPerFace * 6));
    }

    public SDL3GpuSamplerResource GetSamplerResource(uint originalBinding,
        SamplerState samplerState, SDL3GpuSamplerCache samplers, int anisotropyLevel)
    {
        EnsureActive();
        ArgumentNullException.ThrowIfNull(samplers);
        if (samplers.Device != texture.Device)
            throw new ArgumentException("SDL_GPU cubemap and sampler cache must use the same device.", nameof(samplers));
        return new SDL3GpuSamplerResource(originalBinding, texture.Handle,
            samplers.Get(samplerState, maxLevel, anisotropyLevel));
    }

    public void SetData<T>(CubeMapFace face, int level, Rectangle? rect,
        T[] data, int start, int count) where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(data);
        EnsureActive();
        if ((uint)face >= 6)
            throw new ArgumentOutOfRangeException(nameof(face));
        if ((uint)level >= (uint)LevelCount)
            throw new ArgumentOutOfRangeException(nameof(level));
        if (start < 0 || count < 0 || start > data.Length - count)
            throw new ArgumentOutOfRangeException(nameof(start));
        var dimension = Math.Max(1, Size >> level);
        var region = rect ?? new Rectangle(0, 0, dimension, dimension);
        if (region.X < 0 || region.Y < 0 || region.Width <= 0 || region.Height <= 0 ||
            region.X > dimension - region.Width || region.Y > dimension - region.Height)
            throw new ArgumentOutOfRangeException(nameof(rect), "Cubemap upload region is outside the selected mip face.");
        var required = SDL3GpuTexture2D.RequiredBytes(region.Width, region.Height, formatInfo);
        var elementSize = Marshal.SizeOf<T>();
        if (count != required / elementSize ||
            (formatInfo.Compressed ? elementSize != 1 : elementSize != 1 && elementSize != formatInfo.BytesPerPixel))
            throw new ArgumentException($"Cubemap upload has {count} elements; the {region.Width}x{region.Height} {Format} face region requires {required} bytes with {elementSize}-byte elements.", nameof(count));
        var bytes = MemoryMarshal.AsBytes(data.AsSpan(start, count));
        if (bytes.Length != required)
            throw new ArgumentException("Cubemap upload byte count does not match the selected face region.", nameof(count));
        ValidateCompressedRegion(region, dimension);
        var converted = SDL3GpuTexture2D.ConvertPackedChannelOrder(bytes, Format);
        uploads.UploadTexture(texture, (uint)level, (uint)region.X, (uint)region.Y,
            (uint)region.Width, (uint)region.Height, converted ?? bytes,
            (uint)region.Width, (uint)region.Height, (uint)face);
        maxLevel = Math.Max(maxLevel, level);
    }

    public void SetData<T>(CubeMapFace face, T[] data) where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(data);
        SetData(face, 0, null, data, 0, data.Length);
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        texture.Dispose();
    }

    private void ValidateCompressedRegion(Rectangle region, int dimension)
    {
        if (!formatInfo.Compressed)
            return;
        if (region.X % formatInfo.BlockWidth != 0 || region.Y % formatInfo.BlockHeight != 0 ||
            (region.Width % formatInfo.BlockWidth != 0 && region.X + region.Width != dimension) ||
            (region.Height % formatInfo.BlockHeight != 0 && region.Y + region.Height != dimension))
            throw new ArgumentException("Compressed cubemap uploads must align to compression blocks except at the mip edge.", nameof(region));
    }

    private void EnsureActive() => ObjectDisposedException.ThrowIf(disposed, this);
}
