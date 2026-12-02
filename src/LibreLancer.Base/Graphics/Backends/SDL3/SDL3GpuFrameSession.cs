using System;
using LibreLancer.Graphics.Backends;
using LibreLancer.Platforms;

namespace LibreLancer.Graphics.Backends.SDL3Gpu;

/// <summary>Owns one swapchain render pass and its SDL_GPU frame submission lifecycle.</summary>
internal sealed class SDL3GpuFrameSession : IDisposable
{
    private readonly SDL3GpuBufferHost buffers;
    private SDL3GpuFrame? frame;
    private SDL3GpuDepthBuffer? swapchainDepth;
    private readonly bool ownsSwapchainDepth;
    private SDL3GpuRenderPass? pass;
    private SDL3GpuPassDrawDispatcher? dispatcher;
    private SDL3GpuOffscreenSession? offscreenSession;
    private ISDL3GpuRenderTarget? activeTarget;
    private readonly SDL3GpuRenderTarget2D? presentationTarget;
    private readonly SDL3GpuGraphicsPipelineCache? pipelines;
    private readonly SDL3GpuClearPass? clearPass;
    private bool disposing;

    public SDL3GpuFrame Frame => frame ?? throw new ObjectDisposedException(nameof(SDL3GpuFrameSession));
    public SDL3GpuRenderPass Pass => pass ?? throw new ObjectDisposedException(nameof(SDL3GpuFrameSession));
    public SDL3.SDL_GPUTextureFormat ColorFormat { get; }
    public SDL3GpuDrawState? DrawState { get; private set; }
    public uint Width => Frame.Width;
    public uint Height => Frame.Height;

    private SDL3GpuFrameSession(SDL3GpuBufferHost buffers, SDL3GpuFrame frame,
        SDL3GpuRenderPass pass, SDL3GpuPassDrawDispatcher dispatcher,
        SDL3.SDL_GPUTextureFormat colorFormat, SDL3GpuDrawState? drawState,
        SDL3GpuGraphicsPipelineCache? pipelines, SDL3GpuDepthBuffer? swapchainDepth,
        SDL3GpuRenderTarget2D? presentationTarget,
        bool ownsSwapchainDepth, SDL3GpuClearPass? clearPass)
    {
        this.buffers = buffers;
        this.frame = frame;
        this.pass = pass;
        this.dispatcher = dispatcher;
        ColorFormat = colorFormat;
        DrawState = drawState;
        this.pipelines = pipelines;
        this.swapchainDepth = swapchainDepth;
        this.presentationTarget = presentationTarget;
        this.ownsSwapchainDepth = ownsSwapchainDepth;
        this.clearPass = clearPass;
    }

    /// <summary>Begins a clear/store swapchain pass, returning null for a minimized window.</summary>
    public static unsafe SDL3GpuFrameSession? TryBegin(IntPtr device, SDL3GpuWindowBinding window,
        SDL3GpuWorkQueue workQueue, SDL3GpuBufferHost buffers, SDL3.SDL_FColor clearColor,
        SDL3GpuGraphicsPipelineCache? pipelines = null, SDL3GpuTextureSlots? textureSlots = null,
        SDL3GpuSwapchainDepthCache? depthCache = null, SDL3GpuClearPass? clearPass = null,
        SDL3GpuPresentationTargetCache? presentationCache = null)
    {
        if (device == IntPtr.Zero)
            throw new ArgumentException("SDL_GPU device handle is null.", nameof(device));
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(workQueue);
        ArgumentNullException.ThrowIfNull(buffers);
        if (window.Device != device || workQueue.Device != device || buffers.Device != device ||
            pipelines != null && pipelines.Device != device ||
            textureSlots != null && textureSlots.Device != device ||
            depthCache != null && depthCache.Device != device ||
            presentationCache != null && presentationCache.Device != device ||
            clearPass != null && clearPass.Device != device)
            throw new ArgumentException("SDL_GPU window, frame, buffer host, pipeline cache and work queue must use the same device.");
        if (!float.IsFinite(clearColor.r) || !float.IsFinite(clearColor.g) ||
            !float.IsFinite(clearColor.b) || !float.IsFinite(clearColor.a))
            throw new ArgumentOutOfRangeException(nameof(clearColor), "SDL_GPU clear color components must be finite.");

        buffers.SubmitUploads();
        var frame = SDL3GpuFrame.TryAcquire(device, window, workQueue);
        if (frame == null)
            return null;

        SDL3GpuRenderPass? pass = null;
        SDL3GpuPassDrawDispatcher? dispatcher = null;
        SDL3GpuDrawState? drawState = null;
        SDL3GpuDepthBuffer? swapchainDepth = null;
        SDL3GpuRenderTarget2D? presentationTarget = null;
        var ownsSwapchainDepth = depthCache == null && presentationCache == null;
        try
        {
            if (presentationCache != null)
            {
                presentationTarget = presentationCache.Get(checked((int)frame.Width), checked((int)frame.Height));
                pass = presentationTarget.BeginPass(device, frame.CommandBuffer, clearColor);
            }
            else
            {
                swapchainDepth = depthCache?.Get(checked((int)frame.Width), checked((int)frame.Height))
                                 ?? new SDL3GpuDepthBuffer(device, workQueue,
                                     checked((int)frame.Width), checked((int)frame.Height));
                Span<SDL3.SDL_GPUColorTargetInfo> targets = stackalloc SDL3.SDL_GPUColorTargetInfo[1];
                targets[0] = new SDL3.SDL_GPUColorTargetInfo
                {
                    texture = frame.SwapchainTexture,
                    clear_color = clearColor,
                    load_op = SDL3.SDL_GPULoadOp.SDL_GPU_LOADOP_CLEAR,
                    store_op = SDL3.SDL_GPUStoreOp.SDL_GPU_STOREOP_STORE
                };
                var depthInfo = new SDL3.SDL_GPUDepthStencilTargetInfo
                {
                    texture = swapchainDepth.Resource.Handle,
                    clear_depth = 1.0f,
                    load_op = SDL3.SDL_GPULoadOp.SDL_GPU_LOADOP_CLEAR,
                    store_op = SDL3.SDL_GPUStoreOp.SDL_GPU_STOREOP_STORE,
                    stencil_load_op = SDL3.SDL_GPULoadOp.SDL_GPU_LOADOP_DONT_CARE,
                    stencil_store_op = SDL3.SDL_GPUStoreOp.SDL_GPU_STOREOP_DONT_CARE
                };
                pass = SDL3GpuRenderPass.Begin(frame.CommandBuffer, targets, 1, (IntPtr)(&depthInfo));
                pass.SetViewport(new SDL3.SDL_GPUViewport
                {
                    x = 0,
                    y = 0,
                    w = frame.Width,
                    h = frame.Height,
                    min_depth = 0,
                    max_depth = 1
                });
                pass.SetScissor(new Rectangle(0, 0,
                    checked((int)frame.Width), checked((int)frame.Height)));
            }
            dispatcher = new SDL3GpuPassDrawDispatcher(buffers, pass, frame);
            if (pipelines != null)
            {
                drawState = new SDL3GpuDrawState(pass, frame, pipelines,
                    presentationTarget?.GpuColorFormat ?? window.SwapchainFormat,
                    textureSlots: textureSlots,
                    defaultDepthFormat: presentationTarget?.GpuDepthFormat ?? swapchainDepth!.Resource.Format)
                {
                    BindResources = (shader, activePass) =>
                        buffers.BindStorageResources(shader, activePass, textureSlots)
                };
                dispatcher.DrawState = drawState;
            }
            dispatcher.Attach();
            return new SDL3GpuFrameSession(buffers, frame, pass, dispatcher,
                presentationTarget?.GpuColorFormat ?? window.SwapchainFormat, drawState, pipelines,
                swapchainDepth, presentationTarget, ownsSwapchainDepth, clearPass);
        }
        catch
        {
            dispatcher?.Dispose();
            pass?.Dispose();
            frame.Dispose();
            if (ownsSwapchainDepth)
                swapchainDepth?.Dispose();
            throw;
        }
    }

    /// <summary>Records an offscreen pass on this frame's command buffer, preserving queue order with screen draws.</summary>
    public SDL3GpuOffscreenSession BeginOffscreen(ISDL3GpuRenderTarget target,
        SDL3.SDL_FColor clearColor, float clearDepth = 1.0f,
        bool clearColorAttachment = true, bool clearDepthAttachment = true,
        bool clearStencilAttachment = true)
    {
        ArgumentNullException.ThrowIfNull(target);
        var activeFrame = frame ?? throw new ObjectDisposedException(nameof(SDL3GpuFrameSession));
        if (pass == null || offscreenSession != null)
            throw new InvalidOperationException("SDL_GPU swapchain frame must have one active screen pass before entering an offscreen target.");
        var activePipelines = pipelines
                              ?? throw new InvalidOperationException("SDL_GPU offscreen draws require the frame's graphics-pipeline cache.");

        ClosePass();
        try
        {
            var session = SDL3GpuOffscreenSession.BeginOnFrame(activeFrame, target,
                buffers, activePipelines, clearColor, clearDepth,
                clearColorAttachment, clearDepthAttachment, clearStencilAttachment,
                DrawState?.TextureSlots, ResumeFromOffscreen);
            offscreenSession = session;
            activeTarget = target;
            return session;
        }
        catch
        {
            ResumeScreenPass(activeFrame);
            throw;
        }
    }

    private void ResumeFromOffscreen()
    {
        offscreenSession = null;
        activeTarget = null;
        if (!disposing && frame is { } activeFrame)
            ResumeScreenPass(activeFrame);
    }

    /// <summary>Applies the engine state and switches render passes when its target changes.</summary>
    public void ApplyState(in GraphicsState requested)
    {
        if (frame == null)
            throw new ObjectDisposedException(nameof(SDL3GpuFrameSession));

        var requestedTarget = requested.RenderTarget switch
        {
            null => null,
            ISDL3GpuRenderTarget target => target,
            _ => throw new NotSupportedException("SDL_GPU frames can render only to SDL_GPU render targets.")
        };

        if (!ReferenceEquals(requestedTarget, activeTarget))
        {
            if (offscreenSession != null)
                offscreenSession.Submit();
            if (requestedTarget != null)
                BeginOffscreen(requestedTarget, ToClearColor(requested.ClearColor),
                    clearColorAttachment: false, clearDepthAttachment: false,
                    clearStencilAttachment: false);
            else
                activeTarget = null;
        }

        var drawState = offscreenSession?.DrawState ?? DrawState;
        drawState?.ApplyState(in requested);
    }

    public void DrawNoVertexBuffer(PrimitiveTypes primitiveType, int primitiveCount)
    {
        if (frame == null)
            throw new ObjectDisposedException(nameof(SDL3GpuFrameSession));
        if (offscreenSession != null)
            offscreenSession.DrawNoVertexBuffer(primitiveType, primitiveCount);
        else
            (dispatcher ?? throw new InvalidOperationException("SDL_GPU frame has no active draw pass."))
            .DrawNoVertexBuffer(primitiveType, primitiveCount);
    }

    private static SDL3.SDL_FColor ToClearColor(Color4 color) => new()
    {
        r = color.R,
        g = color.G,
        b = color.B,
        a = color.A
    };

    public void ClearAll() => ClearAttachments(clearColor: true, clearDepth: true,
        clearStencil: activeTarget?.HasStencil ?? false);

    public void ClearColorOnly() => ClearAttachments(clearColor: true,
        clearDepth: false, clearStencil: false);

    public void ClearDepth() => ClearAttachments(clearColor: false,
        clearDepth: true, clearStencil: activeTarget?.HasStencil ?? false);

    public void ClearDepth(float depth) => ClearAttachments(clearColor: false,
        clearDepth: true, clearStencil: activeTarget?.HasStencil ?? false, depthValue: depth);

    private void ClearAttachments(bool clearColor, bool clearDepth, bool clearStencil, float depthValue = 1f)
    {
        var activeFrame = frame ?? throw new ObjectDisposedException(nameof(SDL3GpuFrameSession));
        var helper = clearPass
                     ?? throw new InvalidOperationException("SDL_GPU frame has no fullscreen clear shader.");
        var drawState = offscreenSession?.DrawState ?? DrawState
                        ?? throw new InvalidOperationException("SDL_GPU frame has no active draw state for clearing.");
        var activePass = offscreenSession?.Pass ?? Pass;
        var requested = drawState.CurrentState;
        helper.Clear(drawState, activePass, in requested,
            activeTarget?.Width ?? checked((int)activeFrame.Width),
            activeTarget?.Height ?? checked((int)activeFrame.Height),
            clearColor && (activeTarget?.HasColor ?? true),
            clearDepth && (activeTarget?.HasDepth ?? true), clearStencil, depthValue);
    }

    /// <summary>Blits a completed color target to the acquired swapchain image and resumes drawing.</summary>
    public void BlitToScreen(ISDL3GpuRenderTarget source, Point offset)
    {
        ArgumentNullException.ThrowIfNull(source);
        var activeFrame = frame ?? throw new ObjectDisposedException(nameof(SDL3GpuFrameSession));
        if (pass == null)
            throw new InvalidOperationException("SDL_GPU swapchain frame has no active pass to suspend for a blit.");
        source.EnsureActive();
        if (!source.HasColor)
            throw new NotSupportedException("SDL_GPU swapchain presentation requires a color source target.");
        if (source.HasActiveSession)
            throw new InvalidOperationException("SDL_GPU cannot blit a target while another offscreen session is writing it.");
        if (source.Device != activeFrame.Device)
            throw new ArgumentException("SDL_GPU source target and swapchain frame must use the same device.", nameof(source));
        if ((source.BlitColorResource.Usage & SDL3.SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_SAMPLER) == 0)
            throw new NotSupportedException("SDL_GPU source target does not support blit sampling.");

        var sourceX = Math.Max(0L, -(long)offset.X);
        var sourceY = Math.Max(0L, -(long)offset.Y);
        var destinationX = Math.Max(0L, offset.X);
        var destinationY = Math.Max(0L, offset.Y);
        var width = Math.Min((long)source.Width - sourceX, (long)activeFrame.Width - destinationX);
        var height = Math.Min((long)source.Height - sourceY, (long)activeFrame.Height - destinationY);
        if (width <= 0 || height <= 0)
            return;

        ClosePass();
        var destinationTexture = presentationTarget?.BlitColorResource.Handle ?? activeFrame.SwapchainTexture;
        if (source.BlitColorResource.Handle == destinationTexture)
            throw new InvalidOperationException("SDL_GPU cannot blit the presentation target onto itself.");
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
                texture = destinationTexture,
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
        ResumeScreenPass(activeFrame);
    }

    private unsafe void ResumeScreenPass(SDL3GpuFrame activeFrame)
    {
        SDL3GpuRenderPass? resumedPass = null;
        SDL3GpuPassDrawDispatcher? resumedDispatcher = null;
        var resumedDrawState = DrawState;
        try
        {
            if (presentationTarget != null)
            {
                resumedPass = presentationTarget.BeginPass(activeFrame.Device,
                    activeFrame.CommandBuffer, default, clearColorAttachment: false,
                    clearDepthAttachment: false, clearStencilAttachment: false);
            }
            else
            {
                var depthBuffer = swapchainDepth
                                  ?? throw new ObjectDisposedException(nameof(SDL3GpuFrameSession), "Swapchain depth attachment is unavailable.");
                Span<SDL3.SDL_GPUColorTargetInfo> targets = stackalloc SDL3.SDL_GPUColorTargetInfo[1];
                targets[0] = new SDL3.SDL_GPUColorTargetInfo
                {
                    texture = activeFrame.SwapchainTexture,
                    load_op = SDL3.SDL_GPULoadOp.SDL_GPU_LOADOP_LOAD,
                    store_op = SDL3.SDL_GPUStoreOp.SDL_GPU_STOREOP_STORE
                };
                var depthInfo = new SDL3.SDL_GPUDepthStencilTargetInfo
                {
                    texture = depthBuffer.Resource.Handle,
                    load_op = SDL3.SDL_GPULoadOp.SDL_GPU_LOADOP_LOAD,
                    store_op = SDL3.SDL_GPUStoreOp.SDL_GPU_STOREOP_STORE,
                    stencil_load_op = SDL3.SDL_GPULoadOp.SDL_GPU_LOADOP_DONT_CARE,
                    stencil_store_op = SDL3.SDL_GPUStoreOp.SDL_GPU_STOREOP_DONT_CARE
                };
                resumedPass = SDL3GpuRenderPass.Begin(activeFrame.CommandBuffer, targets, 1, (IntPtr)(&depthInfo));
                resumedPass.SetViewport(new SDL3.SDL_GPUViewport
                {
                    x = 0,
                    y = 0,
                    w = activeFrame.Width,
                    h = activeFrame.Height,
                    min_depth = 0,
                    max_depth = 1
                });
                resumedPass.SetScissor(new Rectangle(0, 0,
                    checked((int)activeFrame.Width), checked((int)activeFrame.Height)));
            }
            resumedDispatcher = new SDL3GpuPassDrawDispatcher(buffers, resumedPass, activeFrame);
            if (resumedDrawState != null)
            {
                resumedDrawState = resumedDrawState.RebindPass(resumedPass);
                resumedDispatcher.DrawState = resumedDrawState;
            }
            resumedDispatcher.Attach();
            pass = resumedPass;
            dispatcher = resumedDispatcher;
            DrawState = resumedDrawState;
        }
        catch
        {
            resumedDispatcher?.Dispose();
            resumedPass?.Dispose();
            throw;
        }
    }

    /// <summary>Closes the active pass, flushes outstanding copies and submits the swapchain frame.</summary>
    public void Submit()
    {
        var activeFrame = frame ?? throw new ObjectDisposedException(nameof(SDL3GpuFrameSession));
        if (offscreenSession != null)
            throw new InvalidOperationException("End the active SDL_GPU offscreen pass before submitting its frame.");
        ClosePass();
        buffers.SubmitUploads();
        activeFrame.LogDrawTrace();
        if (presentationTarget != null)
        {
            SDL3.SDL_BlitGPUTexture(activeFrame.CommandBuffer, new SDL3.SDL_GPUBlitInfo
            {
                source = new SDL3.SDL_GPUBlitRegion
                {
                    texture = presentationTarget.BlitColorResource.Handle,
                    mip_level = 0,
                    layer_or_depth_plane = 0,
                    x = 0,
                    y = 0,
                    w = activeFrame.Width,
                    h = activeFrame.Height
                },
                destination = new SDL3.SDL_GPUBlitRegion
                {
                    texture = activeFrame.SwapchainTexture,
                    mip_level = 0,
                    layer_or_depth_plane = 0,
                    x = 0,
                    y = 0,
                    w = activeFrame.Width,
                    h = activeFrame.Height
                },
                load_op = SDL3.SDL_GPULoadOp.SDL_GPU_LOADOP_DONT_CARE,
                flip_mode = SDL3.SDL_FlipMode.SDL_FLIP_NONE,
                filter = SDL3.SDL_GPUFilter.SDL_GPU_FILTER_NEAREST
            });
        }
        activeFrame.Submit();
        frame = null;
    }

    public void Dispose()
    {
        disposing = true;
        offscreenSession?.Dispose();
        offscreenSession = null;
        ClosePass();
        var activeFrame = frame;
        frame = null;
        Exception? error = null;
        try { buffers.SubmitUploads(); }
        catch (Exception ex) { error = ex; }
        try { activeFrame?.Dispose(); }
        catch (Exception ex) { error = error == null ? ex : new AggregateException(error, ex); }
        var depthBuffer = swapchainDepth;
        swapchainDepth = null;
        if (ownsSwapchainDepth)
        {
            try { depthBuffer?.Dispose(); }
            catch (Exception ex) { error = error == null ? ex : new AggregateException(error, ex); }
        }
        if (error != null)
            throw error;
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
}
