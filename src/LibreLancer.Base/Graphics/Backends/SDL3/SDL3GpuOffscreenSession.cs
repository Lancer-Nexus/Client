using System;
using LibreLancer.Graphics;
using LibreLancer.Platforms;

namespace LibreLancer.Graphics.Backends.SDL3Gpu;

/// <summary>Records and submits draws into an owned offscreen SDL_GPU render target.</summary>
internal sealed class SDL3GpuOffscreenSession : IDisposable
{
    private readonly SDL3GpuBufferHost buffers;
    private readonly SDL3GpuGraphicsPipelineCache pipelines;
    private SDL3GpuFrame? frame;
    private SDL3GpuRenderPass? pass;
    private SDL3GpuPassDrawDispatcher? dispatcher;
    private readonly bool ownsFrame;
    private Action? onEnded;

    public SDL3GpuFrame Frame => frame ?? throw new ObjectDisposedException(nameof(SDL3GpuOffscreenSession));
    public SDL3GpuRenderPass Pass => pass ?? throw new ObjectDisposedException(nameof(SDL3GpuOffscreenSession));
    public SDL3GpuDrawState? DrawState { get; private set; }
    public ISDL3GpuRenderTarget Target { get; }
    public uint Width => Frame.Width;
    public uint Height => Frame.Height;

    public void DrawNoVertexBuffer(PrimitiveTypes primitiveType, int primitiveCount) =>
        (dispatcher ?? throw new ObjectDisposedException(nameof(SDL3GpuOffscreenSession)))
        .DrawNoVertexBuffer(primitiveType, primitiveCount);

    private SDL3GpuOffscreenSession(SDL3GpuBufferHost buffers,
        SDL3GpuGraphicsPipelineCache pipelines, SDL3GpuFrame frame,
        SDL3GpuRenderPass pass, SDL3GpuPassDrawDispatcher dispatcher,
        SDL3GpuDrawState drawState, ISDL3GpuRenderTarget target,
        bool ownsFrame, Action? onEnded)
    {
        this.buffers = buffers;
        this.pipelines = pipelines;
        this.frame = frame;
        this.pass = pass;
        this.dispatcher = dispatcher;
        DrawState = drawState;
        Target = target;
        this.ownsFrame = ownsFrame;
        this.onEnded = onEnded;
    }

    public static SDL3GpuOffscreenSession Begin(IntPtr device, ISDL3GpuRenderTarget target,
        SDL3GpuWorkQueue workQueue, SDL3GpuBufferHost buffers,
        SDL3GpuGraphicsPipelineCache pipelines, SDL3.SDL_FColor clearColor,
        float clearDepth = 1.0f, bool clearColorAttachment = true,
        bool clearDepthAttachment = true, bool clearStencilAttachment = true,
        SDL3GpuTextureSlots? textureSlots = null)
    {
        if (device == IntPtr.Zero)
            throw new ArgumentException("SDL_GPU device handle is null.", nameof(device));
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(workQueue);
        ArgumentNullException.ThrowIfNull(buffers);
        ArgumentNullException.ThrowIfNull(pipelines);
        if (!target.HasColor && !target.HasDepth)
            throw new NotSupportedException("SDL_GPU offscreen draw sessions require at least one color or depth attachment.");
        if (target.Device != device || workQueue.Device != device ||
            buffers.Device != device || pipelines.Device != device)
            throw new ArgumentException("SDL_GPU offscreen target, frame, buffers and pipeline cache must use the same device.");
        if (textureSlots != null && textureSlots.Device != device)
            throw new ArgumentException("SDL_GPU offscreen texture slots must use the same device.", nameof(textureSlots));

        buffers.SubmitUploads();
        var frame = SDL3GpuFrame.CreateOffscreen(device, (uint)target.Width,
            (uint)target.Height, workQueue);
        SDL3GpuRenderPass? pass = null;
        SDL3GpuPassDrawDispatcher? dispatcher = null;
        try
        {
            pass = target.BeginPass(device, frame.CommandBuffer, clearColor, clearDepth,
                clearColorAttachment, clearDepthAttachment, clearStencilAttachment);
            var drawState = new SDL3GpuDrawState(pass, frame, pipelines,
                target.GpuColorFormat, target, textureSlots)
            {
                BindResources = (shader, activePass) =>
                    buffers.BindStorageResources(shader, activePass, textureSlots)
            };
            dispatcher = new SDL3GpuPassDrawDispatcher(buffers, pass, frame)
            {
                DrawState = drawState
            };
            dispatcher.Attach();
            var session = new SDL3GpuOffscreenSession(buffers, pipelines, frame, pass,
                dispatcher, drawState, target, ownsFrame: true, onEnded: null);
            target.AttachSession(session);
            return session;
        }
        catch
        {
            dispatcher?.Dispose();
            pass?.Dispose();
            frame.Dispose();
            throw;
        }
    }

    internal static SDL3GpuOffscreenSession BeginOnFrame(SDL3GpuFrame frame,
        ISDL3GpuRenderTarget target, SDL3GpuBufferHost buffers,
        SDL3GpuGraphicsPipelineCache pipelines, SDL3.SDL_FColor clearColor,
        float clearDepth, bool clearColorAttachment, bool clearDepthAttachment,
        bool clearStencilAttachment, SDL3GpuTextureSlots? textureSlots, Action onEnded)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(buffers);
        ArgumentNullException.ThrowIfNull(pipelines);
        ArgumentNullException.ThrowIfNull(onEnded);
        if (!target.HasColor && !target.HasDepth)
            throw new NotSupportedException("SDL_GPU offscreen draw sessions require at least one color or depth attachment.");
        if (target.Device != frame.Device || buffers.Device != frame.Device ||
            pipelines.Device != frame.Device || textureSlots != null && textureSlots.Device != frame.Device)
            throw new ArgumentException("SDL_GPU offscreen target and frame resources must use the same device.");

        buffers.SubmitUploads();
        SDL3GpuRenderPass? pass = null;
        SDL3GpuPassDrawDispatcher? dispatcher = null;
        try
        {
            pass = target.BeginPass(frame.Device, frame.CommandBuffer, clearColor,
                clearDepth, clearColorAttachment, clearDepthAttachment, clearStencilAttachment);
            var drawState = new SDL3GpuDrawState(pass, frame, pipelines,
                target.GpuColorFormat, target, textureSlots)
            {
                BindResources = (shader, activePass) =>
                    buffers.BindStorageResources(shader, activePass, textureSlots)
            };
            dispatcher = new SDL3GpuPassDrawDispatcher(buffers, pass, frame)
            {
                DrawState = drawState
            };
            dispatcher.Attach();
            var session = new SDL3GpuOffscreenSession(buffers, pipelines, frame, pass,
                dispatcher, drawState, target, ownsFrame: false, onEnded);
            target.AttachSession(session);
            return session;
        }
        catch
        {
            dispatcher?.Dispose();
            pass?.Dispose();
            throw;
        }
    }

    public void Submit()
    {
        var activeFrame = frame ?? throw new ObjectDisposedException(nameof(SDL3GpuOffscreenSession));
        Target.DetachSession(this);
        ClosePass();
        buffers.SubmitUploads();
        if (ownsFrame)
            activeFrame.Submit();
        frame = null;
        NotifyEnded();
    }

    public void Dispose()
    {
        Target.DetachSession(this);
        ClosePass();
        var activeFrame = frame;
        frame = null;
        if (ownsFrame)
        {
            buffers.SubmitUploads();
            activeFrame?.Dispose();
        }
        NotifyEnded();
    }

    private void NotifyEnded()
    {
        var callback = onEnded;
        onEnded = null;
        callback?.Invoke();
    }

    private void ClosePass()
    {
        var activeDispatcher = dispatcher;
        dispatcher = null;
        activeDispatcher?.Dispose();
        var activePass = pass;
        pass = null;
        activePass?.Dispose();
    }

    internal void BlitToTarget(ISDL3GpuRenderTarget source,
        SDL3GpuRenderTarget2D destination, Point offset)
    {
        var activeFrame = frame ?? throw new ObjectDisposedException(nameof(SDL3GpuOffscreenSession));
        Target.EnsureActive();
        destination.EnsureActive();
        if (!ReferenceEquals(source, Target))
            throw new InvalidOperationException("An SDL_GPU offscreen session can blit only its active source target.");
        if (ReferenceEquals(source, destination))
            throw new ArgumentException("SDL_GPU cannot blit a render target onto itself.", nameof(destination));
        if (destination.HasActiveSession)
            throw new InvalidOperationException("SDL_GPU cannot blit into a target owned by another active offscreen session.");
        if (!source.HasColor || !destination.HasColor)
            throw new NotSupportedException("SDL_GPU target blits currently support color-only source and destination targets.");
        if (source.Device != destination.ColorTextureDevice)
            throw new ArgumentException("SDL_GPU blit targets must use the same device.", nameof(destination));
        if ((source.BlitColorResource.Usage & SDL3.SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_SAMPLER) == 0 ||
            (destination.ColorTextureResource.Usage & SDL3.SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_COLOR_TARGET) == 0)
            throw new NotSupportedException("SDL_GPU source and destination textures do not have blit-compatible usage.");

        var sourceX = Math.Max(0L, -(long)offset.X);
        var sourceY = Math.Max(0L, -(long)offset.Y);
        var destinationX = Math.Max(0L, offset.X);
        var destinationY = Math.Max(0L, offset.Y);
        var width = Math.Min((long)source.Width - sourceX, (long)destination.Width - destinationX);
        var height = Math.Min((long)source.Height - sourceY, (long)destination.Height - destinationY);
        if (width <= 0 || height <= 0)
            return;

        ClosePass();
        SDL3.SDL_BlitGPUTexture(activeFrame.CommandBuffer, new SDL3.SDL_GPUBlitInfo
        {
            source = new SDL3.SDL_GPUBlitRegion
            {
                texture = source.BlitColorResource.Handle,
                mip_level = 0,
                layer_or_depth_plane = 0,
                x = checked((uint)sourceX),
                y = checked((uint)sourceY),
                w = checked((uint)width),
                h = checked((uint)height)
            },
            destination = new SDL3.SDL_GPUBlitRegion
            {
                texture = destination.ColorTextureResource.Handle,
                mip_level = 0,
                layer_or_depth_plane = 0,
                x = checked((uint)destinationX),
                y = checked((uint)destinationY),
                w = checked((uint)width),
                h = checked((uint)height)
            },
            load_op = SDL3.SDL_GPULoadOp.SDL_GPU_LOADOP_LOAD,
            flip_mode = SDL3.SDL_FlipMode.SDL_FLIP_NONE,
            filter = SDL3.SDL_GPUFilter.SDL_GPU_FILTER_NEAREST
        });

        pass = Target.BeginPass(source.Device, activeFrame.CommandBuffer,
            default, clearColorAttachment: false, clearDepthAttachment: false,
            clearStencilAttachment: false);
        DrawState = DrawState?.RebindPass(pass) ?? new SDL3GpuDrawState(pass,
            activeFrame, pipelines, Target.GpuColorFormat, Target);
        dispatcher = new SDL3GpuPassDrawDispatcher(buffers, pass, activeFrame)
        {
            DrawState = DrawState
        };
        dispatcher.Attach();
    }

}
