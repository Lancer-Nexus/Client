using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using LibreLancer.Graphics.Backends;
using LibreLancer.Platforms;

namespace LibreLancer.Graphics.Backends.SDL3Gpu;

/// <summary>Implements engine 2D texture storage over SDL_GPU with typed format and transfer validation.</summary>
internal sealed class SDL3GpuTexture2D : ITexture2D
{
    private readonly SDL3GpuBufferHost uploads;
    private readonly SDL3GpuTexture texture;
    private readonly FormatInfo formatInfo;
    private bool disposed;
    private int maxLevel;

    public int Width { get; }
    public int Height { get; }
    public SurfaceFormat Format { get; }
    public int EstimatedTextureMemory { get; }
    public int LevelCount => checked((int)texture.LevelCount);
    public bool IsDisposed => disposed;
    public bool Dxt1 => Format == SurfaceFormat.Dxt1;
    public SDL3GpuTexture Resource => !disposed ? texture : throw new ObjectDisposedException(nameof(SDL3GpuTexture2D));

    public SDL3GpuSamplerResource GetSamplerResource(uint originalBinding,
        SamplerState samplerState, SDL3GpuSamplerCache samplers, int anisotropyLevel)
    {
        EnsureActive();
        ArgumentNullException.ThrowIfNull(samplers);
        if ((texture.Usage & SDL3.SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_SAMPLER) == 0)
            throw new InvalidOperationException("SDL_GPU texture was not created for sampler usage.");
        if (samplers.Device != texture.Device)
            throw new ArgumentException("SDL_GPU texture and sampler cache must use the same device.", nameof(samplers));
        return new SDL3GpuSamplerResource(originalBinding, texture.Handle,
            samplers.Get(samplerState, maxLevel, anisotropyLevel));
    }

    public SDL3GpuTexture2D(IntPtr device, SDL3GpuWorkQueue workQueue,
        SDL3GpuBufferHost uploads, int width, int height, bool hasMipMaps, SurfaceFormat format,
        bool graphicsStorageReadOnly = false)
    {
        if (device == IntPtr.Zero)
            throw new ArgumentException("SDL_GPU device handle is null.", nameof(device));
        ArgumentNullException.ThrowIfNull(workQueue);
        ArgumentNullException.ThrowIfNull(uploads);
        if (workQueue.Device != device || uploads.Device != device)
            throw new ArgumentException("SDL_GPU texture, upload host and work queue must use the same device.");
        if (width <= 0 || height <= 0)
            throw new ArgumentOutOfRangeException(nameof(width));

        Width = width;
        Height = height;
        Format = format;
        this.uploads = uploads;
        formatInfo = GetFormatInfo(format, device);
        if (graphicsStorageReadOnly && (formatInfo.Depth || formatInfo.Compressed))
            throw new NotSupportedException($"SDL_GPU {format} textures cannot use graphics storage-read usage.");
        var levels = hasMipMaps ? CalculateMipLevels(width, height) : 1;
        var usage = graphicsStorageReadOnly
            ? SDL3.SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_GRAPHICS_STORAGE_READ
            : formatInfo.Depth
                ? SDL3.SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_SAMPLER |
                  SDL3.SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_DEPTH_STENCIL_TARGET
                : SDL3.SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_SAMPLER;
        if (!graphicsStorageReadOnly && !formatInfo.Depth && !formatInfo.Compressed && SDL3.SDL_GPUTextureSupportsFormat(device,
                formatInfo.GpuFormat, SDL3.SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_2D,
                usage | SDL3.SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_COLOR_TARGET))
            usage |= SDL3.SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_COLOR_TARGET;
        if (!SDL3.SDL_GPUTextureSupportsFormat(device, formatInfo.GpuFormat,
                SDL3.SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_2D, usage))
            throw new NotSupportedException($"SDL_GPU device does not support {format} textures with usage {usage}.");

        var handle = SDL3.SDL_CreateGPUTexture(device, new SDL3.SDL_GPUTextureCreateInfo
        {
            type = SDL3.SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_2D,
            format = formatInfo.GpuFormat,
            usage = usage,
            width = (uint)width,
            height = (uint)height,
            layer_count_or_depth = 1,
            num_levels = (uint)levels,
            sample_count = SDL3.SDL_GPUSampleCount.SDL_GPU_SAMPLECOUNT_1
        });
        if (handle == IntPtr.Zero)
            throw new InvalidOperationException($"Creating SDL_GPU {format} texture failed: {SDL3.SDL_GetError()}");
        try
        {
            texture = new SDL3GpuTexture(device, handle, workQueue, formatInfo.GpuFormat,
                usage, (uint)width, (uint)height, 1, (uint)levels);
        }
        catch
        {
            SDL3.SDL_ReleaseGPUTexture(device, handle);
            throw;
        }
        EstimatedTextureMemory = EstimateMemory(width, height, levels, formatInfo);
    }

    public void SetData<T>(int level, Rectangle? rect, T[] data, int start, int count) where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(data);
        EnsureActive();
        ValidateRange(level, rect, out var region);
        if (start < 0 || count < 0 || start > data.Length - count)
            throw new ArgumentOutOfRangeException(nameof(start));
        if (formatInfo.Depth)
            throw new NotSupportedException("SDL_GPU depth textures cannot be initialized through the sampled color upload path.");

        var bytes = MemoryMarshal.AsBytes(data.AsSpan(start, count));
        var required = RequiredBytes(region.Width, region.Height, formatInfo);
        var elementSize = Marshal.SizeOf<T>();
        if (count != required / elementSize)
            throw new ArgumentException($"Texture upload contains {count} elements; the requested region requires {required / elementSize}.", nameof(count));
        if (formatInfo.Compressed ? elementSize != 1 : elementSize != 1 && elementSize != formatInfo.BytesPerPixel)
            throw new ArgumentException($"Element size {elementSize} does not match the {Format} texture format.", nameof(data));
        if (bytes.Length != required)
            throw new ArgumentException($"Texture upload contains {bytes.Length} bytes; the {region.Width}x{region.Height} {Format} region requires {required}.", nameof(count));
        ValidateCompressedRegion(region, level);
        var converted = ConvertPackedChannelOrder(bytes, Format);
        var uploadData = converted ?? bytes;
        uploads.UploadTexture(texture, (uint)level, (uint)region.X, (uint)region.Y,
            (uint)region.Width, (uint)region.Height, uploadData,
            (uint)region.Width, (uint)region.Height);
        maxLevel = Math.Max(maxLevel, level);
    }

    public void SetData(int level, Rectangle rect, IntPtr data)
    {
        EnsureActive();
        if (data == IntPtr.Zero)
            throw new ArgumentException("Texture upload pointer is null.", nameof(data));
        ValidateRange(level, rect, out var region);
        if (formatInfo.Depth)
            throw new NotSupportedException("SDL_GPU depth textures cannot be initialized through the sampled color upload path.");
        var bytes = RequiredBytes(region.Width, region.Height, formatInfo);
        var copy = new byte[bytes];
        Marshal.Copy(data, copy, 0, bytes);
        ValidateCompressedRegion(region, level);
        var converted = ConvertPackedChannelOrder(copy, Format);
        var uploadData = converted ?? copy;
        uploads.UploadTexture(texture, (uint)level, (uint)region.X, (uint)region.Y,
            (uint)region.Width, (uint)region.Height, uploadData,
            (uint)region.Width, (uint)region.Height);
        maxLevel = Math.Max(maxLevel, level);
    }

    public void SetData<T>(T[] data) where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(data);
        SetData(0, null, data, 0, data.Length);
    }

    public Task<byte[]> GetDataAsync()
    {
        EnsureActive();
        return Task.Run(() =>
        {
            EnsureActive();
            var bytes = Readback(0, new Rectangle(0, 0, Width, Height));
            return ConvertPackedChannelOrder(bytes, Format) ?? bytes;
        });
    }

    // Sampler resources are selected separately by SDL3GpuDrawState. Keep mip uploads
    // visible here so future texture view binding can honor the uploaded range.
    internal int MaxUploadedLevel => maxLevel;

    public void GetData<T>(T[] data) where T : struct
    {
        ArgumentNullException.ThrowIfNull(data);
        GetData(0, null, data, 0, data.Length);
    }

    public void GetData<T>(int level, Rectangle? rect, T[] data, int start, int count) where T : struct
    {
        ArgumentNullException.ThrowIfNull(data);
        EnsureActive();
        ValidateRange(level, rect, out var region);
        if (formatInfo.Compressed || formatInfo.Depth)
            throw new NotSupportedException($"SDL_GPU readback for {Format} textures is not supported.");
        if (start < 0 || count < 0 || start > data.Length - count)
            throw new ArgumentOutOfRangeException(nameof(start));
        var bytesPerElement = Marshal.SizeOf<T>();
        var required = RequiredBytes(region.Width, region.Height, formatInfo);
        if ((bytesPerElement != 1 && bytesPerElement != formatInfo.BytesPerPixel) ||
            required % bytesPerElement != 0 || count < required / bytesPerElement)
            throw new ArgumentException("Texture readback destination is too small or has the wrong element size.", nameof(data));
        var bytes = Readback(level, region);
        bytes = ConvertPackedChannelOrder(bytes, Format) ?? bytes;
        var destination = MemoryMarshal.AsBytes(data.AsSpan(start, required / bytesPerElement));
        bytes.AsSpan().CopyTo(destination);
    }

    private unsafe byte[] Readback(int level, Rectangle region)
    {
        ValidateRange(level, region, out region);
        if (formatInfo.Compressed || formatInfo.Depth)
            throw new NotSupportedException($"SDL_GPU readback for {Format} textures is not supported.");
        // Ensure earlier batched uploads to this texture are submitted before the
        // download command buffer is queued on the device.
        uploads.SubmitUploads();
        var byteCount = RequiredBytes(region.Width, region.Height, formatInfo);
        var transfer = SDL3.SDL_CreateGPUTransferBuffer(texture.Device,
            new SDL3.SDL_GPUTransferBufferCreateInfo
            {
                usage = SDL3.SDL_GPUTransferBufferUsage.SDL_GPU_TRANSFERBUFFERUSAGE_DOWNLOAD,
                size = (uint)byteCount
            });
        if (transfer == IntPtr.Zero)
            throw Failure("Creating the SDL_GPU texture readback buffer failed");

        IntPtr fence = IntPtr.Zero;
        try
        {
            using var commandBuffer = SDL3GpuCommandBuffer.Acquire(texture.Device);
            var copyPass = SDL3.SDL_BeginGPUCopyPass(commandBuffer.Handle);
            if (copyPass == IntPtr.Zero)
                throw Failure("Beginning the SDL_GPU texture readback pass failed");
            try
            {
                SDL3.SDL_DownloadFromGPUTexture(copyPass,
                    new SDL3.SDL_GPUTextureRegion
                    {
                        texture = texture.Handle,
                        mip_level = (uint)level,
                        layer = 0,
                        x = (uint)region.X,
                        y = (uint)region.Y,
                        z = 0,
                        w = (uint)region.Width,
                        h = (uint)region.Height,
                        d = 1
                    },
                    new SDL3.SDL_GPUTextureTransferInfo
                    {
                        transfer_buffer = transfer,
                        offset = 0,
                        pixels_per_row = (uint)region.Width,
                        rows_per_layer = (uint)region.Height
                    });
            }
            finally
            {
                SDL3.SDL_EndGPUCopyPass(copyPass);
            }
            fence = commandBuffer.SubmitAndAcquireFence();
            Span<IntPtr> fences = stackalloc IntPtr[1];
            fences[0] = fence;
                if (!SDL3.SDL_WaitForGPUFences(texture.Device, true, fences, 1))
                throw Failure("Waiting for SDL_GPU texture readback failed");
            SDL3.SDL_ReleaseGPUFence(texture.Device, fence);
            fence = IntPtr.Zero;
            var mapped = SDL3.SDL_MapGPUTransferBuffer(texture.Device, transfer, false);
            if (mapped == IntPtr.Zero)
                throw Failure("Mapping the SDL_GPU texture readback buffer failed");
            var result = new byte[byteCount];
            Marshal.Copy(mapped, result, 0, byteCount);
                SDL3.SDL_UnmapGPUTransferBuffer(texture.Device, transfer);
            return result;
        }
        finally
        {
            if (fence != IntPtr.Zero)
            {
                if (!SDL3.SDL_WaitForGPUIdle(texture.Device))
                    throw Failure("Draining SDL_GPU texture readback work failed");
                SDL3.SDL_ReleaseGPUFence(texture.Device, fence);
            }
            SDL3.SDL_ReleaseGPUTransferBuffer(texture.Device, transfer);
        }
    }

    private void ValidateRange(int level, Rectangle? requested, out Rectangle region)
    {
        if ((uint)level >= (uint)LevelCount)
            throw new ArgumentOutOfRangeException(nameof(level));
        var width = Math.Max(1, Width >> level);
        var height = Math.Max(1, Height >> level);
        region = requested ?? new Rectangle(0, 0, width, height);
        if (region.X < 0 || region.Y < 0 || region.Width <= 0 || region.Height <= 0 ||
            region.X > width - region.Width || region.Y > height - region.Height)
            throw new ArgumentOutOfRangeException(nameof(requested), "Texture region is outside the selected mip level.");
    }

    private void ValidateCompressedRegion(Rectangle region, int level)
    {
        if (!formatInfo.Compressed)
            return;
        var mipWidth = Math.Max(1, Width >> level);
        var mipHeight = Math.Max(1, Height >> level);
        if (region.X % formatInfo.BlockWidth != 0 || region.Y % formatInfo.BlockHeight != 0 ||
            (region.Width % formatInfo.BlockWidth != 0 && region.X + region.Width != mipWidth) ||
            (region.Height % formatInfo.BlockHeight != 0 && region.Y + region.Height != mipHeight))
            throw new ArgumentException("Compressed texture uploads must align to compression blocks except at the mip edge.", nameof(region));
    }

    private void EnsureActive() => ObjectDisposedException.ThrowIf(disposed, this);

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        texture.Dispose();
    }

    internal static int CalculateMipLevels(int width, int height)
    {
        var levels = 1;
        for (var size = Math.Max(width, height); size > 1; size >>= 1)
            levels++;
        return levels;
    }

    private static int EstimateMemory(int width, int height, int levels, FormatInfo info)
    {
        long bytes = 0;
        for (var level = 0; level < levels; level++)
        {
            var w = Math.Max(1, width >> level);
            var h = Math.Max(1, height >> level);
            bytes += RequiredBytes(w, h, info);
        }
        return checked((int)bytes);
    }

    internal static int RequiredBytes(int width, int height, FormatInfo info) => info.Compressed
        ? checked(((width + info.BlockWidth - 1) / info.BlockWidth) *
                  ((height + info.BlockHeight - 1) / info.BlockHeight) * info.BytesPerBlock)
        : checked(width * height * info.BytesPerPixel);

    internal static byte[]? ConvertPackedChannelOrder(ReadOnlySpan<byte> data, SurfaceFormat format)
    {
        if (format is not (SurfaceFormat.Bgr565 or SurfaceFormat.Bgra5551 or SurfaceFormat.Bgra4444))
            return null;
        if ((data.Length & 1) != 0)
            throw new ArgumentException("Packed SDL_GPU texture data must contain whole 16-bit pixels.", nameof(data));
        var converted = new byte[data.Length];
        for (var offset = 0; offset < data.Length; offset += 2)
        {
            var value = (ushort)(data[offset] | data[offset + 1] << 8);
            ushort swapped = format switch
            {
                SurfaceFormat.Bgr565 => (ushort)(((value & 0x001F) << 11) | (value & 0x07E0) |
                                                 ((value >> 11) & 0x001F)),
                SurfaceFormat.Bgra5551 => (ushort)(((value & 0x003E) << 10) | (value & 0x07C0) |
                                                   ((value >> 10) & 0x003E) | (value & 0x0001)),
                SurfaceFormat.Bgra4444 => (ushort)(((value & 0x00F0) << 8) | (value & 0x0F00) |
                                                   ((value >> 8) & 0x00F0) | (value & 0x000F)),
                _ => value
            };
            converted[offset] = (byte)swapped;
            converted[offset + 1] = (byte)(swapped >> 8);
        }
        return converted;
    }

    internal readonly record struct FormatInfo(SDL3.SDL_GPUTextureFormat GpuFormat,
        int BytesPerPixel, int BlockWidth = 1, int BlockHeight = 1, int BytesPerBlock = 0,
        bool Compressed = false, bool Depth = false);

    internal static FormatInfo GetFormatInfo(SurfaceFormat format, IntPtr device) => format switch
    {
        SurfaceFormat.Bgra8 => new(SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_B8G8R8A8_UNORM, 4),
        SurfaceFormat.Bgr565 => new(SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_B5G6R5_UNORM, 2),
        SurfaceFormat.Bgra5551 => new(SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_B5G5R5A1_UNORM, 2),
        SurfaceFormat.Bgra4444 => new(SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_B4G4R4A4_UNORM, 2),
        SurfaceFormat.Dxt1 => new(SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_BC1_RGBA_UNORM, 0, 4, 4, 8, true),
        SurfaceFormat.Dxt3 => new(SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_BC2_RGBA_UNORM, 0, 4, 4, 16, true),
        SurfaceFormat.Dxt5 => new(SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_BC3_RGBA_UNORM, 0, 4, 4, 16, true),
        SurfaceFormat.Rgtc1 => new(SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_BC4_R_UNORM, 0, 4, 4, 8, true),
        SurfaceFormat.Rgtc2 => new(SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_BC5_RG_UNORM, 0, 4, 4, 16, true),
        SurfaceFormat.NormalizedByte2 => new(SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_R8G8_SNORM, 2),
        SurfaceFormat.NormalizedByte4 => new(SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_R8G8B8A8_SNORM, 4),
        SurfaceFormat.Rg32 => new(SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_R16G16_UINT, 4),
        SurfaceFormat.Rgba64 => new(SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_R16G16B16A16_UINT, 8),
        SurfaceFormat.R8 => new(SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_R8_UNORM, 1),
        SurfaceFormat.Depth => GetSampleableDepthFormat(device),
        SurfaceFormat.Single => new(SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_R32_FLOAT, 4),
        SurfaceFormat.Vector2 => new(SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_R32G32_FLOAT, 8),
        SurfaceFormat.Vector4 => new(SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_R32G32B32A32_FLOAT, 16),
        SurfaceFormat.HalfSingle => new(SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_R16_FLOAT, 2),
        SurfaceFormat.HalfVector2 => new(SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_R16G16_FLOAT, 4),
        SurfaceFormat.HalfVector4 or SurfaceFormat.HdrBlendable => new(SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_R16G16B16A16_FLOAT, 8),
        SurfaceFormat.Rgba1010102 => throw new NotSupportedException("SDL_GPU has no integer R10G10B10A2 texture format equivalent to the engine's Rgba1010102 contract."),
        var value => throw new ArgumentOutOfRangeException(nameof(format), value, "Unsupported SDL_GPU surface format.")
    };

    private static FormatInfo GetSampleableDepthFormat(IntPtr device)
    {
        var usage = SDL3.SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_SAMPLER |
                    SDL3.SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_DEPTH_STENCIL_TARGET;
        ReadOnlySpan<SDL3.SDL_GPUTextureFormat> candidates =
        [
            SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_D32_FLOAT,
            SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_D24_UNORM,
            SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_D16_UNORM
        ];
        foreach (var candidate in candidates)
        {
            if (SDL3.SDL_GPUTextureSupportsFormat(device, candidate,
                    SDL3.SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_2D, usage))
                return new FormatInfo(candidate,
                    candidate == SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_D16_UNORM ? 2 : 4,
                    Depth: true);
        }
        throw new NotSupportedException("SDL_GPU device does not support a sampleable depth texture format.");
    }

    private static InvalidOperationException Failure(string operation) =>
        new($"{operation}: {SDL3.SDL_GetError()}");
}
