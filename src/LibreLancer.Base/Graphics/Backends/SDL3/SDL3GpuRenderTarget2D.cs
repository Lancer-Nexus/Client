using System;
using LibreLancer.Graphics;
using LibreLancer.Graphics.Backends;
using LibreLancer.Platforms;

namespace LibreLancer.Graphics.Backends.SDL3Gpu;

/// <summary>Combines an SDL_GPU color texture and optional depth/stencil attachment.</summary>
internal sealed class SDL3GpuRenderTarget2D : IRenderTarget2D, ISDL3GpuRenderTarget
{
    private readonly SDL3GpuTexture2D colorTexture;
    private readonly SDL3GpuDepthBuffer? depthBuffer;
    private readonly bool depthOnly;
    private SDL3GpuOffscreenSession? activeSession;
    private bool disposed;

    public int Width { get; }
    public int Height { get; }
    public bool HasColor => !depthOnly;
    public SurfaceFormat? ColorFormat => HasColor ? colorTexture.Format : null;
    public bool HasDepth => depthOnly || depthBuffer != null;
    public bool HasStencil => depthBuffer?.HasStencil ?? false;
    public IntPtr ColorTextureDevice => colorTexture.Resource.Device;
    public IntPtr Device => ColorTextureDevice;
    public int SampleCount => 1;
    public SDL3.SDL_GPUTextureFormat GpuColorFormat => HasColor
        ? colorTexture.Resource.Format
        : SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_INVALID;
    public SDL3.SDL_GPUTextureFormat GpuDepthFormat => depthOnly
        ? colorTexture.Resource.Format
        : depthBuffer?.Resource.Format ?? SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_INVALID;
    internal SDL3GpuTexture ColorTextureResource => colorTexture.Resource;
    public SDL3GpuTexture BlitColorResource => colorTexture.Resource;
    public bool HasActiveSession => activeSession != null;

    public SDL3GpuRenderTarget2D(SDL3GpuTexture2D colorTexture, IDepthBuffer? depthBuffer)
    {
        this.colorTexture = colorTexture ?? throw new ArgumentNullException(nameof(colorTexture));
        if (colorTexture.Format == SurfaceFormat.Depth)
        {
            if (depthBuffer != null)
                throw new ArgumentException("A depth-texture render target cannot also have a separate depth buffer.", nameof(depthBuffer));
            depthOnly = true;
        }
        else
        {
            if ((colorTexture.Resource.Usage & SDL3.SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_COLOR_TARGET) == 0)
                throw new NotSupportedException("SDL_GPU color texture was not created with color-target usage.");
            if (depthBuffer != null && depthBuffer is not SDL3GpuDepthBuffer)
                throw new ArgumentException("SDL_GPU render targets require an SDL_GPU depth buffer.", nameof(depthBuffer));
            this.depthBuffer = (SDL3GpuDepthBuffer?)depthBuffer;
        }

        Width = colorTexture.Width;
        Height = colorTexture.Height;
        if (this.depthBuffer != null &&
            (this.depthBuffer.Width != (uint)Width || this.depthBuffer.Height != (uint)Height))
            throw new ArgumentException("SDL_GPU color and depth attachments must have matching dimensions.", nameof(depthBuffer));
        if (this.depthBuffer != null && this.depthBuffer.Resource.Device != colorTexture.Resource.Device)
            throw new ArgumentException("SDL_GPU color and depth attachments must use the same device.", nameof(depthBuffer));
    }

    public unsafe SDL3GpuRenderPass BeginPass(IntPtr device, IntPtr commandBuffer, SDL3.SDL_FColor clearColor,
        float clearDepth = 1.0f, bool clearColorAttachment = true,
        bool clearDepthAttachment = true, bool clearStencilAttachment = true)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (device == IntPtr.Zero || device != ColorTextureDevice)
            throw new ArgumentException("SDL_GPU render target and pass must use the same device.", nameof(device));
        if (!float.IsFinite(clearColor.r) || !float.IsFinite(clearColor.g) ||
            !float.IsFinite(clearColor.b) || !float.IsFinite(clearColor.a))
            throw new ArgumentOutOfRangeException(nameof(clearColor));
        if (!float.IsFinite(clearDepth) || clearDepth < 0 || clearDepth > 1)
            throw new ArgumentOutOfRangeException(nameof(clearDepth));

        Span<SDL3.SDL_GPUColorTargetInfo> colorTargets = stackalloc SDL3.SDL_GPUColorTargetInfo[1];
        uint colorCount = 0;
        if (HasColor)
        {
            colorTargets[0] = new SDL3.SDL_GPUColorTargetInfo
            {
                texture = colorTexture.Resource.Handle,
                mip_level = 0,
                layer_or_depth_plane = 0,
                clear_color = clearColor,
                load_op = clearColorAttachment
                    ? SDL3.SDL_GPULoadOp.SDL_GPU_LOADOP_CLEAR
                    : SDL3.SDL_GPULoadOp.SDL_GPU_LOADOP_LOAD,
                store_op = SDL3.SDL_GPUStoreOp.SDL_GPU_STOREOP_STORE
            };
            colorCount = 1;
        }

        var depthHandle = depthOnly
            ? colorTexture.Resource.Handle
            : depthBuffer?.Resource.Handle ?? IntPtr.Zero;
        SDL3.SDL_GPUDepthStencilTargetInfo depthInfo = default;
        IntPtr depthInfoPointer = IntPtr.Zero;
        if (depthHandle != IntPtr.Zero)
        {
            depthInfo = new SDL3.SDL_GPUDepthStencilTargetInfo
            {
                texture = depthHandle,
                clear_depth = clearDepth,
                load_op = clearDepthAttachment
                    ? SDL3.SDL_GPULoadOp.SDL_GPU_LOADOP_CLEAR
                    : SDL3.SDL_GPULoadOp.SDL_GPU_LOADOP_LOAD,
                store_op = SDL3.SDL_GPUStoreOp.SDL_GPU_STOREOP_STORE,
                stencil_load_op = HasStencil
                    ? clearStencilAttachment
                        ? SDL3.SDL_GPULoadOp.SDL_GPU_LOADOP_CLEAR
                        : SDL3.SDL_GPULoadOp.SDL_GPU_LOADOP_LOAD
                    : SDL3.SDL_GPULoadOp.SDL_GPU_LOADOP_DONT_CARE,
                stencil_store_op = HasStencil
                    ? SDL3.SDL_GPUStoreOp.SDL_GPU_STOREOP_STORE
                    : SDL3.SDL_GPUStoreOp.SDL_GPU_STOREOP_DONT_CARE,
                clear_stencil = 0
            };
            depthInfoPointer = (IntPtr)(&depthInfo);
        }

        var pass = SDL3GpuRenderPass.Begin(commandBuffer, colorTargets, colorCount, depthInfoPointer);
        try
        {
            pass.SetViewport(new SDL3.SDL_GPUViewport
            {
                x = 0,
                y = 0,
                w = Width,
                h = Height,
                min_depth = 0,
                max_depth = 1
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

    public void BlitToScreen() => throw new NotSupportedException("SDL_GPU offscreen targets require an active swapchain frame for presentation.");
    public void BlitToScreen(Point offset) => throw new NotSupportedException("SDL_GPU offscreen targets require an active swapchain frame for presentation.");
    public void BlitToBuffer(RenderTarget2D other, Point offset)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        ArgumentNullException.ThrowIfNull(other);
        var destination = other.Backing as SDL3GpuRenderTarget2D
                         ?? throw new ArgumentException("Destination render target does not belong to SDL_GPU.", nameof(other));
        var session = activeSession
                      ?? throw new InvalidOperationException("SDL_GPU target blits must be recorded inside the active offscreen session.");
        session.BlitToTarget(this, destination, offset);
    }

    public void AttachSession(SDL3GpuOffscreenSession session)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        ArgumentNullException.ThrowIfNull(session);
        if (activeSession != null)
            throw new InvalidOperationException("SDL_GPU render target already has an active offscreen session.");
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
            throw new InvalidOperationException("Cannot dispose an SDL_GPU render target while its offscreen session is active.");
        disposed = true;
    }
}
