using System;
using LibreLancer.Graphics;
using LibreLancer.Graphics.Backends;
using LibreLancer.Platforms;

namespace LibreLancer.Graphics.Backends.SDL3Gpu;

/// <summary>Owns multisampled SDL_GPU color/depth attachments and a single-sample resolve texture.</summary>
internal sealed class SDL3GpuMultisampleTarget : IMultisampleTarget, ISDL3GpuRenderTarget
{
    private readonly SDL3GpuTexture colorAttachment;
    private readonly SDL3GpuTexture depthAttachment;
    private readonly SDL3GpuTexture2D resolveTexture;
    private SDL3GpuOffscreenSession? activeSession;
    private bool disposed;

    public int Width { get; }
    public int Height { get; }
    public int Samples { get; }
    public int SampleCount => Samples;
    public MultisampleColorFormat RequestedColorFormat { get; }
    public int RequestedDepthBits => 24;
    public long EstimatedMemoryBytes => checked((long)Width * Height * Samples *
        (RequestedColorFormat == MultisampleColorFormat.Rgba16Float ? 12 : 8) +
        resolveTexture.EstimatedTextureMemory);
    public bool HasColor => true;
    public SurfaceFormat? ColorFormat => RequestedColorFormat switch
    {
        MultisampleColorFormat.Rgba16Float => SurfaceFormat.HdrBlendable,
        MultisampleColorFormat.Rgba8 => SurfaceFormat.Bgra8,
        _ => null
    };
    public bool HasDepth => true;
    public bool HasStencil => false;
    public IntPtr Device => colorAttachment.Device;
    public SDL3.SDL_GPUTextureFormat GpuColorFormat => colorAttachment.Format;
    public SDL3.SDL_GPUTextureFormat GpuDepthFormat => depthAttachment.Format;
    public SDL3GpuTexture BlitColorResource => resolveTexture.Resource;
    public bool HasActiveSession => activeSession != null;
    internal SDL3GpuTexture ColorAttachment => colorAttachment;
    internal SDL3GpuTexture DepthAttachment => depthAttachment;
    internal SDL3GpuTexture2D ResolveTexture => resolveTexture;

    public SDL3GpuMultisampleTarget(IntPtr device, SDL3GpuWorkQueue workQueue,
        SDL3GpuBufferHost uploads, int width, int height, int samples,
        SurfaceFormat colorFormat = SurfaceFormat.Bgra8)
    {
        if (device == IntPtr.Zero)
            throw new ArgumentException("SDL_GPU device handle is null.", nameof(device));
        ArgumentNullException.ThrowIfNull(workQueue);
        ArgumentNullException.ThrowIfNull(uploads);
        if (workQueue.Device != device || uploads.Device != device)
            throw new ArgumentException("SDL_GPU multisample targets, uploads and retirement queue must use the same device.");
        if (width <= 0 || height <= 0)
            throw new ArgumentOutOfRangeException(nameof(width));

        var sampleCount = ToSampleCount(samples);
        var hdr = colorFormat is SurfaceFormat.HdrBlendable or SurfaceFormat.HalfVector4;
        if (!hdr && colorFormat != SurfaceFormat.Bgra8)
            throw new NotSupportedException($"SDL_GPU multisample targets do not support {colorFormat} color attachments.");
        var engineFormat = hdr ? SurfaceFormat.HdrBlendable : SurfaceFormat.Bgra8;
        var gpuFormat = SDL3GpuTexture2D.GetFormatInfo(engineFormat, device).GpuFormat;
        var colorUsage = SDL3.SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_COLOR_TARGET;
        if (!SDL3.SDL_GPUTextureSupportsFormat(device, gpuFormat,
                SDL3.SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_2D, colorUsage) ||
            !SDL3.SDL_GPUTextureSupportsSampleCount(device, gpuFormat, sampleCount))
            throw new NotSupportedException($"SDL_GPU device does not support {samples}x {engineFormat} multisampling.");

        var depthFormat = SelectDepthFormat(device, sampleCount);
        var depthUsage = SDL3.SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_DEPTH_STENCIL_TARGET;
        IntPtr colorHandle = IntPtr.Zero;
        IntPtr depthHandle = IntPtr.Zero;
        SDL3GpuTexture? ownedColor = null;
        SDL3GpuTexture? ownedDepth = null;
        SDL3GpuTexture2D? resolve = null;
        try
        {
            colorHandle = SDL3.SDL_CreateGPUTexture(device, new SDL3.SDL_GPUTextureCreateInfo
            {
                type = SDL3.SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_2D,
                format = gpuFormat,
                usage = colorUsage,
                width = (uint)width,
                height = (uint)height,
                layer_count_or_depth = 1,
                num_levels = 1,
                sample_count = sampleCount
            });
            if (colorHandle == IntPtr.Zero)
                throw new InvalidOperationException($"Creating SDL_GPU multisample color texture failed: {SDL3.SDL_GetError()}");

            depthHandle = SDL3.SDL_CreateGPUTexture(device, new SDL3.SDL_GPUTextureCreateInfo
            {
                type = SDL3.SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_2D,
                format = depthFormat,
                usage = depthUsage,
                width = (uint)width,
                height = (uint)height,
                layer_count_or_depth = 1,
                num_levels = 1,
                sample_count = sampleCount
            });
            if (depthHandle == IntPtr.Zero)
                throw new InvalidOperationException($"Creating SDL_GPU multisample depth texture failed: {SDL3.SDL_GetError()}");

            resolve = SDL3GpuTextureFactory.Create2D(device, workQueue, uploads, width, height,
                mipMaps: false, engineFormat);
            if ((resolve.Resource.Usage & SDL3.SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_COLOR_TARGET) == 0)
                throw new NotSupportedException("SDL_GPU resolve texture lacks color-target usage.");
            ownedColor = new SDL3GpuTexture(device, colorHandle, workQueue, gpuFormat,
                colorUsage, (uint)width, (uint)height, 1, 1);
            colorHandle = IntPtr.Zero;
            ownedDepth = new SDL3GpuTexture(device, depthHandle, workQueue, depthFormat,
                depthUsage, (uint)width, (uint)height, 1, 1);
            depthHandle = IntPtr.Zero;

            Width = width;
            Height = height;
            Samples = samples;
            RequestedColorFormat = hdr ? MultisampleColorFormat.Rgba16Float : MultisampleColorFormat.Rgba8;
            colorAttachment = ownedColor;
            depthAttachment = ownedDepth;
            resolveTexture = resolve;
        }
        catch
        {
            if (depthHandle != IntPtr.Zero)
                SDL3.SDL_ReleaseGPUTexture(device, depthHandle);
            if (colorHandle != IntPtr.Zero)
                SDL3.SDL_ReleaseGPUTexture(device, colorHandle);
            ownedDepth?.Dispose();
            ownedColor?.Dispose();
            resolve?.Dispose();
            throw;
        }
    }

    public unsafe SDL3GpuRenderPass BeginPass(IntPtr device, IntPtr commandBuffer,
        SDL3.SDL_FColor clearColor, float clearDepth = 1.0f,
        bool clearColorAttachment = true, bool clearDepthAttachment = true,
        bool clearStencilAttachment = true)
    {
        EnsureActive();
        if (device != Device || commandBuffer == IntPtr.Zero)
            throw new ArgumentException("SDL_GPU multisample target and render pass must use the same device and a valid command buffer.");
        if (!float.IsFinite(clearColor.r) || !float.IsFinite(clearColor.g) ||
            !float.IsFinite(clearColor.b) || !float.IsFinite(clearColor.a))
            throw new ArgumentOutOfRangeException(nameof(clearColor));
        if (!float.IsFinite(clearDepth) || clearDepth < 0 || clearDepth > 1)
            throw new ArgumentOutOfRangeException(nameof(clearDepth));

        Span<SDL3.SDL_GPUColorTargetInfo> colors = stackalloc SDL3.SDL_GPUColorTargetInfo[1];
        colors[0] = new SDL3.SDL_GPUColorTargetInfo
        {
            texture = colorAttachment.Handle,
            clear_color = clearColor,
            load_op = clearColorAttachment
                ? SDL3.SDL_GPULoadOp.SDL_GPU_LOADOP_CLEAR
                : SDL3.SDL_GPULoadOp.SDL_GPU_LOADOP_LOAD,
            store_op = SDL3.SDL_GPUStoreOp.SDL_GPU_STOREOP_RESOLVE_AND_STORE,
            resolve_texture = resolveTexture.Resource.Handle
        };
        var depthInfo = new SDL3.SDL_GPUDepthStencilTargetInfo
        {
            texture = depthAttachment.Handle,
            clear_depth = clearDepth,
            load_op = clearDepthAttachment
                ? SDL3.SDL_GPULoadOp.SDL_GPU_LOADOP_CLEAR
                : SDL3.SDL_GPULoadOp.SDL_GPU_LOADOP_LOAD,
            store_op = SDL3.SDL_GPUStoreOp.SDL_GPU_STOREOP_STORE,
            stencil_load_op = SDL3.SDL_GPULoadOp.SDL_GPU_LOADOP_DONT_CARE,
            stencil_store_op = SDL3.SDL_GPUStoreOp.SDL_GPU_STOREOP_DONT_CARE
        };
        var pass = SDL3GpuRenderPass.Begin(commandBuffer, colors, 1, (IntPtr)(&depthInfo));
        try
        {
            pass.SetViewport(new SDL3.SDL_GPUViewport
            {
                x = 0, y = 0, w = Width, h = Height, min_depth = 0, max_depth = 1
            });
            pass.SetScissor(new Rectangle(0, 0, Width, Height));
            return pass;
        }
        catch
        {
            pass.Dispose();
            throw;
        }
    }

    public void BlitToScreen(Point offset) =>
        throw new NotSupportedException("SDL_GPU multisample presentation requires an active swapchain frame session.");

    public void BlitToRenderTarget(IRenderTarget2D rTarget)
    {
        var destination = rTarget as SDL3GpuRenderTarget2D
                         ?? throw new ArgumentException("Destination render target does not belong to SDL_GPU.", nameof(rTarget));
        var session = activeSession
                      ?? throw new InvalidOperationException("SDL_GPU multisample resolve must be recorded inside an active offscreen session.");
        session.BlitToTarget(this, destination, Point.Zero);
    }

    public void AttachSession(SDL3GpuOffscreenSession session)
    {
        EnsureActive();
        ArgumentNullException.ThrowIfNull(session);
        if (activeSession != null)
            throw new InvalidOperationException("SDL_GPU multisample target already has an active offscreen session.");
        activeSession = session;
    }

    public void DetachSession(SDL3GpuOffscreenSession session)
    {
        if (ReferenceEquals(activeSession, session))
            activeSession = null;
    }

    public void EnsureActive() => ObjectDisposedException.ThrowIf(disposed, this);

    public void Dispose()
    {
        if (activeSession != null)
            throw new InvalidOperationException("Cannot dispose an SDL_GPU multisample target while its session is active.");
        if (disposed)
            return;
        disposed = true;
        resolveTexture.Dispose();
        depthAttachment.Dispose();
        colorAttachment.Dispose();
    }

    internal static SDL3.SDL_GPUSampleCount ToSampleCount(int samples) => samples switch
    {
        1 => SDL3.SDL_GPUSampleCount.SDL_GPU_SAMPLECOUNT_1,
        2 => SDL3.SDL_GPUSampleCount.SDL_GPU_SAMPLECOUNT_2,
        4 => SDL3.SDL_GPUSampleCount.SDL_GPU_SAMPLECOUNT_4,
        8 => SDL3.SDL_GPUSampleCount.SDL_GPU_SAMPLECOUNT_8,
        _ => throw new ArgumentOutOfRangeException(nameof(samples), samples,
            "SDL_GPU multisampling supports 1, 2, 4 or 8 samples.")
    };

    private static SDL3.SDL_GPUTextureFormat SelectDepthFormat(IntPtr device,
        SDL3.SDL_GPUSampleCount sampleCount)
    {
        ReadOnlySpan<SDL3.SDL_GPUTextureFormat> formats =
        [
            SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_D32_FLOAT,
            SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_D24_UNORM,
            SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_D16_UNORM
        ];
        var usage = SDL3.SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_DEPTH_STENCIL_TARGET;
        foreach (var format in formats)
        {
            if (SDL3.SDL_GPUTextureSupportsFormat(device, format,
                    SDL3.SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_2D, usage) &&
                SDL3.SDL_GPUTextureSupportsSampleCount(device, format, sampleCount))
                return format;
        }
        throw new NotSupportedException("SDL_GPU device does not support a multisample depth attachment format.");
    }
}
