using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using LibreLancer.Graphics;
using LibreLancer.Graphics.Backends;
using LibreLancer.Graphics.Vertices;
using LibreLancer.Platforms;

namespace LibreLancer.Graphics.Backends.SDL3Gpu;

/// <summary>Runs the engine render-context contract over an SDL_GPU swapchain frame.</summary>
internal sealed class SDL3GpuRenderContext : IRenderContext
{
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct CameraMatrices
    {
        public Matrix4x4 View;
        public Matrix4x4 Projection;
        public Matrix4x4 ViewProjection;
        public Vector3 CameraPosition;
        private float padding;
    }

    private readonly SDL3GpuDeviceOwner deviceOwner;
    private readonly SDL3GpuWorkQueue workQueue;
    private readonly SDL3GpuBufferHost buffers;
    private readonly SDL3GpuSamplerCache samplers;
    private readonly SDL3GpuGraphicsPipelineCache pipelines;
    private readonly SDL3GpuTextureSlots textureSlots;
    private readonly SDL3GpuSwapchainDepthCache depthCache;
    private readonly SDL3GpuPresentationTargetCache presentationTargets;
    private readonly SDL3GpuClearPass clearPass;
    private SDL3GpuWindowBinding? windowBinding;
    private SDL3GpuFrameSession? frame;
    private readonly Stack<string> traceMarkers = new();
    private IntPtr window;
    private GraphicsState state;
    private CameraMatrices camera;
    private ulong cameraTag;
    private ulong nextCameraTag;
    private int anisotropy = 1;
    private readonly bool supportsS3tc;
    private readonly bool supportsRgtc;
    private bool disposed;

    public AntialiasMode MaxAntialias => AntialiasMode.SMAAUltra;
    public bool ReadbackIsBottomUp => false;
    // The selected SDL_GPU driver is Vulkan, whose required minimum sampler
    // anisotropy limit is 16. SDL_GPU enables samplerAnisotropy by default.
    public int MaxAnisotropy => 16;
    public int AnisotropyLevel
    {
        get => anisotropy;
        set
        {
            anisotropy = Math.Clamp(value, 1, MaxAnisotropy);
            textureSlots.AnisotropyLevel = anisotropy;
        }
    }
    public bool SupportsWireframe => false;
    public bool SupportsGpuTimerQueries => false;
    public bool RenderDocMaterialMarkersEnabled => false;

    private SDL3GpuRenderContext(SDL3GpuDeviceOwner deviceOwner, SDL3GpuWorkQueue workQueue,
        SDL3GpuBufferHost buffers, SDL3GpuSamplerCache samplers,
        SDL3GpuGraphicsPipelineCache pipelines, SDL3GpuTextureSlots textureSlots,
        SDL3GpuSwapchainDepthCache depthCache, SDL3GpuPresentationTargetCache presentationTargets,
        SDL3GpuClearPass clearPass,
        SDL3GpuWindowBinding windowBinding, IntPtr window)
    {
        this.deviceOwner = deviceOwner;
        this.workQueue = workQueue;
        this.buffers = buffers;
        this.samplers = samplers;
        this.pipelines = pipelines;
        this.textureSlots = textureSlots;
        this.depthCache = depthCache;
        this.presentationTargets = presentationTargets;
        this.clearPass = clearPass;
        this.windowBinding = windowBinding;
        this.window = window;
        supportsS3tc = SupportsSampledFormats(deviceOwner.Handle,
            SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_BC1_RGBA_UNORM,
            SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_BC2_RGBA_UNORM,
            SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_BC3_RGBA_UNORM);
        supportsRgtc = SupportsSampledFormats(deviceOwner.Handle,
            SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_BC4_R_UNORM,
            SDL3.SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_BC5_RG_UNORM);
    }

    public static SDL3GpuRenderContext Create(IntPtr window, bool debugMode = false, string? driver = null)
    {
        if (!SDL3.Supported)
            throw new PlatformNotSupportedException("SDL_GPU render contexts require SDL3.");
        if (window == IntPtr.Zero)
            throw new ArgumentException("SDL window handle is null.", nameof(window));

        SDL3GpuDeviceOwner? device = null;
        SDL3GpuWorkQueue? workQueue = null;
        SDL3GpuBufferHost? buffers = null;
        SDL3GpuSamplerCache? samplers = null;
        SDL3GpuGraphicsPipelineCache? pipelines = null;
        SDL3GpuSwapchainDepthCache? depthCache = null;
        SDL3GpuPresentationTargetCache? presentationTargets = null;
        SDL3GpuClearPass? clearPass = null;
        SDL3GpuWindowBinding? binding = null;
        try
        {
            device = SDL3GpuDeviceOwner.Create(SDL3.SDL_GPUShaderFormat.SDL_GPU_SHADERFORMAT_SPIRV,
                debugMode, driver);
            workQueue = new SDL3GpuWorkQueue(device.Handle);
            buffers = new SDL3GpuBufferHost(device.Handle, workQueue);
            samplers = new SDL3GpuSamplerCache(device.Handle, workQueue, maxAnisotropy: 16);
            pipelines = new SDL3GpuGraphicsPipelineCache(device.Handle, workQueue);
            var slots = new SDL3GpuTextureSlots(samplers);
            depthCache = new SDL3GpuSwapchainDepthCache(device.Handle, workQueue);
            presentationTargets = new SDL3GpuPresentationTargetCache(device.Handle, workQueue, buffers);
            clearPass = new SDL3GpuClearPass(device.Handle, workQueue);
            binding = new SDL3GpuWindowBinding(device.Handle, window,
                SDL3.SDL_GPUSwapchainComposition.SDL_GPU_SWAPCHAINCOMPOSITION_SDR,
                SDL3.SDL_GPUPresentMode.SDL_GPU_PRESENTMODE_VSYNC);
            return new SDL3GpuRenderContext(device, workQueue, buffers, samplers,
                pipelines, slots, depthCache, presentationTargets, clearPass, binding, window);
        }
        catch
        {
            binding?.Dispose();
            clearPass?.Dispose();
            presentationTargets?.Dispose();
            depthCache?.Dispose();
            pipelines?.Dispose();
            samplers?.Dispose();
            buffers?.Dispose();
            workQueue?.Dispose();
            device?.Dispose();
            throw;
        }
    }

    public void Init(ref GraphicsState requested)
    {
        ThrowIfDisposed();
        state = requested;
        state.BlendEnabled = true;
        state.ClearColor = Color4.Black;
        state.DepthEnabled = true;
        state.CullEnabled = true;
        state.CullFaces = CullFaces.Back;
        state.BlendMode = BlendMode.Normal;
        state.ScissorEnabled = false;
        state.DepthFunction = (int)DepthFunction.LessEqual;
        state.DepthRange = new Vector2(0, 1);
        state.ColorWrite = true;
        state.DepthWrite = true;
        state.StencilEnabled = false;
        state.Stencil = StencilTest.Default;
        requested = state;
        FLLog.Info("Graphics", $"SDL_GPU renderer: {deviceOwner.Driver}");
    }

    public void ApplyState(ref GraphicsState requested)
    {
        ThrowIfDisposed();
        state = requested;
        if (state.Shader is { } shader)
            ApplyCamera(shader);
        EnsureFrame()?.ApplyState(in state);
    }

    public void ApplyViewport(ref GraphicsState requested) => state = requested;
    public void ApplyScissor(ref GraphicsState requested) => state = requested;

    public void ApplyRenderTarget(ref GraphicsState requested)
    {
        state = requested;
        EnsureFrame()?.ApplyState(in state);
    }

    public void ApplyShader(IShader shader)
    {
        ArgumentNullException.ThrowIfNull(shader);
        if (shader is not SDL3GpuShader gpuShader)
            throw new ArgumentException("SDL_GPU render contexts require SDL_GPU shaders.", nameof(shader));
        state.Shader = gpuShader;
        ApplyCamera(gpuShader);
    }

    public void Set2DState(bool cull, bool depth)
    {
        state.CullEnabled = cull;
        state.DepthEnabled = depth;
        EnsureFrame()?.ApplyState(in state);
    }

    public void SetBlendMode(ushort mode)
    {
        BlendMode.Validate(mode);
        state.BlendMode = mode;
        state.BlendEnabled = mode != BlendMode.Opaque;
        EnsureFrame()?.ApplyState(in state);
    }

    public void ClearAll() => EnsureFrame()?.ClearAll();
    public void ClearColorOnly() => EnsureFrame()?.ClearColorOnly();
    public void ClearDepth() => EnsureFrame()?.ClearDepth();
    public void ClearDepth(float depth) => EnsureFrame()?.ClearDepth(depth);
    public void MemoryBarrier() { }

    public IShader CreateShader(ReadOnlySpan<byte> program) =>
        new SDL3GpuShader(Device, SDL3GpuShaderProgramReader.Parse(program), workQueue);

    public IElementBuffer CreateElementBuffer(int count, bool isDynamic = false) =>
        new SDL3GpuElementBuffer(buffers, count, isDynamic);

    public IVertexBuffer CreateVertexBuffer(Type type, int length, bool isStream = false) =>
        new SDL3GpuVertexBuffer(buffers, type, length, isStream);

    public IVertexBuffer CreateVertexBuffer(IVertexType type, int length, bool isStream = false) =>
        new SDL3GpuVertexBuffer(buffers, type, length, isStream);

    public ITexture2D CreateTexture2D(int width, int height, bool hasMipMaps, SurfaceFormat format) =>
        SDL3GpuTextureFactory.Create2D(Device, workQueue, buffers, width, height, hasMipMaps, format);

    public ITexture2D CreateGraphicsStorageReadTexture2D(int width, int height,
        bool hasMipMaps, SurfaceFormat format) =>
        SDL3GpuTextureFactory.Create2D(Device, workQueue, buffers, width, height, hasMipMaps,
            format, SDL3GpuTextureAccess.GraphicsStorageRead);

    public ITextureCube CreateTextureCube(int size, bool mipMap, SurfaceFormat format) =>
        SDL3GpuTextureFactory.CreateCube(Device, workQueue, buffers, size, mipMap, format);

    public ITextureCube CreateGraphicsStorageReadTextureCube(int size, bool mipMap, SurfaceFormat format) =>
        SDL3GpuTextureFactory.CreateCube(Device, workQueue, buffers, size, mipMap, format,
            SDL3GpuTextureAccess.GraphicsStorageRead);

    public IDepthBuffer CreateDepthBuffer(int width, int height, bool stencil) =>
        new SDL3GpuDepthBuffer(Device, workQueue, width, height, stencil);

    public IRenderTarget2D CreateRenderTarget2D(ITexture2D texture, IDepthBuffer? buffer) =>
        new SDL3GpuRenderTarget2D(texture as SDL3GpuTexture2D
            ?? throw new ArgumentException("SDL_GPU render targets require SDL_GPU 2D textures.", nameof(texture)), buffer);

    public IMultisampleTarget CreateMultisampleTarget(int width, int height, int samples,
        SurfaceFormat colorFormat = SurfaceFormat.Bgra8) =>
        new SDL3GpuMultisampleTarget(Device, workQueue, buffers, width, height, samples, colorFormat);

    public IStorageBuffer CreateStorageBuffer(int size, int stride) =>
        (IStorageBuffer)buffers.CreateStorageBuffer(size, stride);

    public IGpuTimerQuery? CreateGpuTimerQuery() => null;

    public void SetCamera(ICamera camera)
    {
        ArgumentNullException.ThrowIfNull(camera);
        nextCameraTag = (nextCameraTag + 1) & 0x3FFFFFFFFFFFFFFFUL;
        cameraTag = (nextCameraTag << 1) | 1;
        this.camera.View = camera.View;
        this.camera.Projection = camera.Projection;
        this.camera.ViewProjection = camera.ViewProjection;
        this.camera.CameraPosition = camera.Position;
    }

    public void SetIdentityCamera()
    {
        if (cameraTag == ulong.MaxValue)
            return;
        cameraTag = ulong.MaxValue;
        // Identity camera passes NDC depth through. SDL_GPU clips to z in [0,1] (enable_depth_clip),
        // while the GL path clips to [-1,1]; remap z from [-1,1] to [0,1] so unprojected UI models
        // with negative depth are not discarded on this backend.
        var depthRemap = new Matrix4x4(
            1, 0, 0, 0,
            0, 1, 0, 0,
            0, 0, 0.5f, 0,
            0, 0, 0.5f, 1);
        camera.View = Matrix4x4.Identity;
        camera.Projection = depthRemap;
        camera.ViewProjection = depthRemap;
        camera.CameraPosition = Vector3.Zero;
    }

    public bool HasFeature(GraphicsFeature feature) => feature switch
    {
        GraphicsFeature.ZeroToOneClipDepth => false,
        GraphicsFeature.LargeStorageBuffers => true,
        GraphicsFeature.GLES => false,
        GraphicsFeature.S3TC => supportsS3tc,
        GraphicsFeature.RGTC => supportsRgtc,
        GraphicsFeature.Anisotropy => true,
        GraphicsFeature.DebugInfo => false,
        _ => false
    };

    private static bool SupportsSampledFormats(IntPtr device, params SDL3.SDL_GPUTextureFormat[] formats)
    {
        foreach (var format in formats)
        {
            if (!SDL3.SDL_GPUTextureSupportsFormat(device, format,
                    SDL3.SDL_GPUTextureType.SDL_GPU_TEXTURETYPE_2D,
                    SDL3.SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_SAMPLER))
                return false;
        }
        return true;
    }

    public string GetRenderer() => deviceOwner.Driver;

    public void MakeCurrent(IntPtr sdlWindow)
    {
        ThrowIfDisposed();
        if (sdlWindow == IntPtr.Zero)
            throw new ArgumentException("SDL window handle is null.", nameof(sdlWindow));
        if (window == sdlWindow)
            return;
        SubmitFrame();
        var replacement = new SDL3GpuWindowBinding(Device, sdlWindow,
            SDL3.SDL_GPUSwapchainComposition.SDL_GPU_SWAPCHAINCOMPOSITION_SDR,
            SDL3.SDL_GPUPresentMode.SDL_GPU_PRESENTMODE_VSYNC);
        var previous = windowBinding;
        windowBinding = replacement;
        window = sdlWindow;
        previous?.Dispose();
    }

    public void SwapWindow(IntPtr sdlWindow, bool vsync, bool fullscreen)
    {
        if (sdlWindow != window)
            MakeCurrent(sdlWindow);
        var binding = windowBinding ?? throw new InvalidOperationException("SDL_GPU window is not claimed.");
        binding.SetPresentMode(vsync
            ? SDL3.SDL_GPUPresentMode.SDL_GPU_PRESENTMODE_VSYNC
            : SDL3.SDL_GPUPresentMode.SDL_GPU_PRESENTMODE_IMMEDIATE);
        SubmitFrame();
        workQueue.QueryFences();
    }

    public void ReadBackbuffer(Span<Bgra8> pixels, int width, int height)
    {
        ThrowIfDisposed();
        var active = EnsureFrame();
        if (active == null)
            throw new InvalidOperationException("SDL_GPU cannot read back a swapchain image while the window is not drawable.");
        frame = null;
        try
        {
            active.Submit();
        }
        finally
        {
            active.Dispose();
        }
        presentationTargets.Readback(pixels, width, height);
    }

    public Point GetDrawableSize(IntPtr sdlWindow)
    {
        SDL3.SDL_GetWindowSizeInPixels(sdlWindow, out var width, out var height);
        return new Point(width, height);
    }

    public void QueryFences() => workQueue.QueryFences();

    public void AfterGpuWork(Action release)
    {
        ArgumentNullException.ThrowIfNull(release);
        if (frame != null)
            frame.Frame.RetireAfterSubmit(release);
        else
            workQueue.AfterGpuWork(release);
    }

    public void CompleteGpuWork()
    {
        SubmitFrame();
        workQueue.CompleteGpuWork();
    }

    public void SetTextureSlot(int slot, Texture? texture) => textureSlots.SetTextureSlot(slot, texture);
    public void SetSamplerState(int slot, SamplerState state) => textureSlots.SetSamplerState(slot, state);

    public void DrawNoVertexBuffer(PrimitiveTypes type, int primitiveCount) =>
        EnsureFrame()?.DrawNoVertexBuffer(type, primitiveCount);

    public void PushRenderDocMaterialMarker(string label)
    {
        if (!SDL3GpuFrame.TraceDrawsEnabled)
            return;
        traceMarkers.Push(label);
        frame?.Frame.SetTraceMarker(label);
    }

    public void PopRenderDocMaterialMarker()
    {
        if (!SDL3GpuFrame.TraceDrawsEnabled || traceMarkers.Count == 0)
            return;
        traceMarkers.Pop();
        frame?.Frame.SetTraceMarker(traceMarkers.Count == 0 ? null : traceMarkers.Peek());
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        List<Exception>? errors = null;
        TryDispose(SubmitFrame, ref errors);
        TryDispose(() => windowBinding?.Dispose(), ref errors);
        windowBinding = null;
        TryDispose(clearPass.Dispose, ref errors);
        TryDispose(presentationTargets.Dispose, ref errors);
        TryDispose(depthCache.Dispose, ref errors);
        TryDispose(pipelines.Dispose, ref errors);
        TryDispose(samplers.Dispose, ref errors);
        TryDispose(buffers.Dispose, ref errors);
        TryDispose(workQueue.Dispose, ref errors);
        TryDispose(deviceOwner.Dispose, ref errors);
        if (errors != null)
            throw new AggregateException("SDL_GPU render-context shutdown failed.", errors);
    }

    private IntPtr Device => deviceOwner.Handle;

    private SDL3GpuFrameSession? EnsureFrame()
    {
        ThrowIfDisposed();
        if (frame != null)
            return frame;
        var binding = windowBinding ?? throw new InvalidOperationException("SDL_GPU render context has no current window.");
        frame = SDL3GpuFrameSession.TryBegin(Device, binding, workQueue, buffers,
            new SDL3.SDL_FColor
            {
                r = state.ClearColor.R,
                g = state.ClearColor.G,
                b = state.ClearColor.B,
                a = state.ClearColor.A
            }, pipelines, textureSlots, depthCache, clearPass, presentationTargets);
        if (frame != null && traceMarkers.Count > 0)
            frame.Frame.SetTraceMarker(traceMarkers.Peek());
        return frame;
    }

    private void SubmitFrame()
    {
        var active = frame;
        frame = null;
        if (active == null)
            return;
        try { active.Submit(); }
        finally { active.Dispose(); }
    }

    private void ApplyCamera(IShader shader)
    {
        if (shader.HasUniformBlock(1) && shader.UniformBlockTag(1) != cameraTag)
        {
            shader.UniformBlockTag(1) = cameraTag;
            shader.SetUniformBlock(1, ref camera);
        }
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(disposed, this);

    private static void TryDispose(Action dispose, ref List<Exception>? errors)
    {
        try { dispose(); }
        catch (Exception exception) { (errors ??= new()).Add(exception); }
    }
}
