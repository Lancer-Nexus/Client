// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using LibreLancer.Graphics.Backends;
using LibreLancer.Graphics.Backends.OpenGL;
using LibreLancer.Graphics.Vertices;

namespace LibreLancer.Graphics;

public enum DepthFunction
{
    Less,
    LessEqual
}

//OpenGL Render States
public class RenderContext : IDisposable
{
    private readonly int shaderThread = Environment.CurrentManagedThreadId;
    private readonly HashSet<Shader> ownedShaders = new();
    private bool shaderScopeClosed;
    private readonly GpuFrameRetirement gpuRetirement;
    private readonly RenderResourceScope ownedResources = new();
    private bool disposed;
    private const int RenderColorSpaceUniformBlock = 6;
    private const ulong RenderColorSpaceTagBase = 0x100;
    public int PendingGpuReleaseCount => gpuRetirement.PendingCount;
    public void RetireAfterFrame(Action release) => gpuRetirement.Defer(release);
    /// <summary>Waits for submitted GPU work before synchronously replacing render resources.</summary>
    public void CompletePendingGpuWork() => gpuRetirement.CompletePending();
    public int OwnedShaderCount => ownedShaders.Count;

    internal void CheckShaderThread()
    {
        if (Environment.CurrentManagedThreadId != shaderThread)
            throw new InvalidOperationException("Shader lifetime operations require the render thread");
    }
    internal void CheckShaderCreation()
    {
        CheckShaderThread();
        ObjectDisposedException.ThrowIf(shaderScopeClosed, this);
    }
    internal void RegisterShader(Shader shader) => ownedShaders.Add(shader);
    internal void UnregisterShader(Shader shader)
    {
        if (ReferenceEquals(requestedShader, shader)) Shader = null;
        ownedShaders.Remove(shader);
    }
    /// <summary>Call on the render thread before destroying the native context.</summary>
    public void DisposeShaders()
    {
        CheckShaderThread();
        if (shaderScopeClosed) return;
        List<Exception>? errors = null;
        try
        {
            gpuRetirement.Close();
        }
        catch (Exception ex)
        {
            (errors ??= new()).Add(ex);
        }

        if (gpuRetirement.IsClosed)
        {
            shaderScopeClosed = true;
            foreach (var shader in new List<Shader>(ownedShaders))
            {
                try { shader.Dispose(); }
                catch (Exception ex) { (errors ??= new()).Add(ex); }
            }
        }

        if (errors != null)
            throw new AggregateException("RenderContext shader shutdown failed", errors);
    }

    public void Dispose()
    {
        CheckShaderThread();
        if (disposed)
            return;

        List<Exception>? errors = null;
        try { DisposeShaders(); }
        catch (Exception ex) { (errors ??= new()).Add(ex); }

        // Do not release resources still referenced by in-flight GPU work.
        if (!gpuRetirement.IsClosed)
        {
            if (errors != null)
                throw new AggregateException("RenderContext GPU work did not retire; owned resources remain pending", errors);
            throw new InvalidOperationException("RenderContext GPU work did not retire; owned resources remain pending");
        }

        disposed = true;
        try { ownedResources.Dispose(); }
        catch (Exception ex) { (errors ??= new()).Add(ex); }
        try { impl.Dispose(); }
        catch (Exception ex) { (errors ??= new()).Add(ex); }
        if (ReferenceEquals(Instance, this))
            Instance = null!;

        if (errors != null)
            throw new AggregateException("RenderContext resource shutdown failed", errors);
    }

    public long FrameNumber => frameNumber;
    private long frameNumber = 0;
    private Shader tintShader;
    internal Texture2D SMAAAreaTex;
    internal Texture2D SMAASearchTex;
    internal ShaderBundle SMAAEdgeDetection;
    internal ShaderBundle SMAABlendingWeightCalculation;
    internal ShaderBundle SMAANeighborhoodBlending;
    internal Shader TonemapShader;
    internal Shader BloomExtractShader;
    internal Shader BloomBlurShader;
    internal Shader SsaoShader;
    internal VertexBuffer FullScreenTriangle;

    internal static RenderContext Instance = null!;

    public Color4 ClearColor
    {
        get => requested.ClearColor;
        set => requested.ClearColor = value;
    }

    public bool SupportsWireframe => impl.SupportsWireframe;
    public bool SupportsGpuTimerQueries => impl.SupportsGpuTimerQueries;
    public IGpuTimerQuery? CreateGpuTimerQuery() => impl.CreateGpuTimerQuery();
    public bool GpuTimingEnabled { get; set; }

    private Point _drawableSize;
    public Point DrawableSize => _drawableSize;

    internal void SetDrawableSize(Point sz) => _drawableSize = sz;

    public bool Wireframe
    {
        get => requested.Wireframe;
        set => requested.Wireframe = value;
    }

    public bool DepthEnabled
    {
        get => requested.DepthEnabled;
        set => requested.DepthEnabled = value;
    }

    private TextureFiltering _preferred = TextureFiltering.Trilinear;
    public TextureFiltering PreferredFilterLevel
    {
        get { return _preferred;  }
        set {
            if (value == TextureFiltering.Anisotropic && MaxAnisotropy == 0)
                _preferred = TextureFiltering.Trilinear;
            else
                _preferred = value;
        }
    }

    public int MaxAnisotropy => impl.MaxAnisotropy;
    public AntialiasMode MaxAntialias => impl.MaxAntialias;

    public int AnisotropyLevel
    {
        get => impl.AnisotropyLevel;
        set => impl.AnisotropyLevel = value;
    }

    public int[]? GetAnisotropyLevels()
    {
        if (MaxAnisotropy == 0)
        {
            return null;
        }

        var levels = new List<int>();
        int i = 2;
        while(i <= MaxAnisotropy)
        {
            levels.Add(i);
            i *= 2;
        }
        return levels.ToArray();
    }

    public bool DepthWrite
    {
        get => requested.DepthWrite;
        set => requested.DepthWrite = value;
    }
    public ushort BlendMode
    {
        get => requested.BlendMode;
        set => requested.BlendMode = value;
    }

    public DepthFunction DepthFunction
    {
        get => (DepthFunction) requested.DepthFunction;
        set => requested.DepthFunction = (int) value;
    }

    public Vector2 DepthRange
    {
        get => requested.DepthRange;
        set => requested.DepthRange = value;
    }

    public bool ColorWrite
    {
        get => requested.ColorWrite;
        set => requested.ColorWrite = value;
    }
    public bool Cull
    {
        get => requested.CullEnabled;
        set => requested.CullEnabled = value;
    }

    public bool ScissorEnabled
    {
        get => requested.ScissorEnabled;
        private set => requested.ScissorEnabled = value;
    }

    public Rectangle ScissorRectangle
    {
        get => requested.ScissorRect;
        private set => requested.ScissorRect = value;
    }

    private RenderTarget? requestedRenderTarget;
    public RenderTarget? RenderTarget
    {
        get => requestedRenderTarget;
        set
        {
            requestedRenderTarget = value;
            requested.RenderTarget = requestedRenderTarget?.Target;
            UpdateRenderColorSpace(requestedShader);
        }
    }

    public bool HdrOutputActive => requestedRenderTarget is AntialiasTarget { HdrOutputEnabled: true };

    private void UpdateRenderColorSpace(Shader? shader)
    {
        if (shader == null || !shader.HasUniformBlock(RenderColorSpaceUniformBlock))
            return;

        var hdrOutput = HdrOutputActive;
        var tag = RenderColorSpaceTagBase | (hdrOutput ? 1UL : 0UL);
        if (shader.UniformBlockTag(RenderColorSpaceUniformBlock) == tag)
            return;

        var parameters = new Vector4(hdrOutput ? 1f : 0f, 0f, 0f, 0f);
        shader.SetUniformBlock(RenderColorSpaceUniformBlock, ref parameters);
        shader.UniformBlockTag(RenderColorSpaceUniformBlock) = tag;
    }

    private Shader? requestedShader;
    public Shader? Shader
    {
        get => requestedShader;
        set
        {
            value?.ThrowIfDisposed();
            requestedShader = value;
            requested.Shader = value?.Backing;
            UpdateRenderColorSpace(value);
        }
    }

    public CullFaces CullFace
    {
        get => requested.CullFaces;
        set => requested.CullFaces = value;
    }

    public bool StencilEnabled
    {
        get => requested.StencilEnabled;
        set => requested.StencilEnabled = value;
    }

    public StencilTest Stencil
    {
        get => requested.Stencil;
        set => requested.Stencil = value;
    }


    public bool RenderDocMaterialMarkersEnabled => impl.RenderDocMaterialMarkersEnabled;
    public void PushRenderDocMaterialMarker(string label) => impl.PushRenderDocMaterialMarker(label);
    public void PopRenderDocMaterialMarker() => impl.PopRenderDocMaterialMarker();

    public void SetIdentityCamera() => Backend.SetIdentityCamera();
    public void SetCamera(ICamera camera) => Backend.SetCamera(camera);

    public void ReadBackbuffer(Span<Bgra8> pixels, int width, int height)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (Environment.CurrentManagedThreadId != shaderThread)
            throw new InvalidOperationException("Backbuffer readback requires the render thread");
        if (width <= 0 || height <= 0)
            throw new ArgumentOutOfRangeException(nameof(width), "Backbuffer dimensions must be positive");
        var required = checked(width * height);
        if (pixels.Length < required)
            throw new ArgumentException($"Backbuffer requires {required} pixels, but the buffer has {pixels.Length}", nameof(pixels));
        impl.ReadBackbuffer(pixels[..required], width, height);
    }

    /// <summary>Whether backbuffer rows are returned bottom-up by the active graphics backend.</summary>
    public bool ReadbackIsBottomUp => impl.ReadbackIsBottomUp;

    public Renderer2D Renderer2D { get; }

    private IRenderContext impl;

    internal IRenderContext Backend => impl;

    public bool HasFeature(GraphicsFeature feature) => impl.HasFeature(feature);

    public TextureSlots Textures { get; private set; }
    public SamplerSlots Samplers { get; private set; }

    internal RenderContext (IRenderContext impl)
    {
        this.impl = impl;
        gpuRetirement = new GpuFrameRetirement(impl.AfterGpuWork, impl.CompleteGpuWork);
        try {
        Instance = this;
        PreferredFilterLevel = TextureFiltering.Trilinear;
        impl.Init(ref requested);
        Renderer2D = ownedResources.Own(new Renderer2D(this));
        Textures = new(this);
        Samplers = new(this);
        SetIdentityCamera();
        tintShader = ShaderBundle.FromResource<RenderContext>(this, "FSTint.bin").Get(0);
        SMAAEdgeDetection = ShaderBundle.FromResource<RenderContext>(this, "SMAAEdgeDetection.bin");
        SMAABlendingWeightCalculation = ShaderBundle.FromResource<RenderContext>(this, "SMAABlendingWeightCalculation.bin");
        SMAANeighborhoodBlending = ShaderBundle.FromResource<RenderContext>(this, "SMAANeighborhoodBlending.bin");
        TonemapShader = ShaderBundle.FromResource<RenderContext>(this, "Tonemap.bin").Get(0);
        BloomExtractShader = ShaderBundle.FromResource<RenderContext>(this, "BloomExtract.bin").Get(0);
        BloomBlurShader = ShaderBundle.FromResource<RenderContext>(this, "BloomBlur.bin").Get(0);
        SsaoShader = ShaderBundle.FromResource<RenderContext>(this, "ScreenSpaceAmbientOcclusion.bin").Get(0);
        using (var stream = typeof(RenderContext).Assembly.GetManifestResourceStream("LibreLancer.Shaders.AreaTexDX10.dds")!)
        {
            SMAAAreaTex = ownedResources.Own((Texture2D)ImageLib.DDS.FromStream(this, stream));
        }
        using (var stream = typeof(RenderContext).Assembly.GetManifestResourceStream("LibreLancer.Shaders.SearchTex.dds")!)
        {
            SMAASearchTex = ownedResources.Own((Texture2D)ImageLib.DDS.FromStream(this, stream));
        }

        FullScreenTriangle = ownedResources.Own(new VertexBuffer(this, typeof(VertexPositionTexture), 3));
        FullScreenTriangle.SetData(new VertexPositionTexture[]
        {
            new(new(-1f, -1f, 0f), new(0f, 0f)),
            new(new(-1f, 3f, 0f), new(0f, 2f)),
            new(new(3f, -1f, 0f), new(2f, 0f))
        });
        } catch (Exception initializationError) {
            try { Dispose(); }
            catch (Exception cleanupError) {
                if (ReferenceEquals(Instance, this))
                    Instance = null!;
                throw new AggregateException("RenderContext initialization and cleanup failed",
                    initializationError, cleanupError);
            }
            if (ReferenceEquals(Instance, this))
                Instance = null!;
            throw;
        }
    }

    public Rectangle CurrentViewport => requested.Viewport;

    private Stack<Rectangle> viewports = new Stack<Rectangle>();
    private Stack<Rectangle> clips = new Stack<Rectangle>();

    public bool PushScissor(Rectangle clip, bool parentClip = true)
    {
        if(clips.Count > 0 && parentClip) {
            if (!Rectangle.Clip(clip, clips.Peek(), out var newRect))
            {
                return false;
            }
            ScissorRectangle = newRect;
            clips.Push(newRect);
            ScissorEnabled = true;
        }
        else
        {
            ScissorRectangle = clip;
            clips.Push(clip);
            ScissorEnabled = true;
        }
        return true;
    }

    public bool ReplaceScissor(Rectangle newRect, bool parentClip = true)
    {
        if (clips.Count == 0)
            throw new InvalidOperationException();
        clips.Pop();
        return PushScissor(newRect, parentClip);
    }

    public void PopScissor()
    {
        if (clips.Count == 0)
            throw new InvalidOperationException();
        clips.Pop();
        if (clips.Count > 0)
        {
            ScissorRectangle = clips.Peek();
            ScissorEnabled = true;
        }
        else
        {
            ScissorEnabled = false;
        }
    }

    public void ClearScissor()
    {
        ScissorEnabled = false;
        clips.Clear();
    }


    public void PushViewport(Rectangle vp)
    {
        viewports.Push (vp);
        SetViewport(vp);
    }

    public void PushViewport(int x, int y, int width, int height)
    {
        PushViewport(new Rectangle(x,y,width,height));
    }

    public void ReplaceViewport(int x, int y, int width, int height)
    {
        if(viewports.Count >= 1)
            viewports.Pop ();
        PushViewport (x, y, width, height);
    }

    public void PopViewport()
    {
        viewports.Pop ();
        if (viewports.Count > 0) {
            var vp = viewports.Peek();
            SetViewport(new Rectangle(vp.X, vp.Y, vp.Width, vp.Height));
        }
    }

    private void SetViewport(Rectangle vp)
    {
        requested.Viewport = vp;
    }

    public Vector2 PolygonOffset
    {
        get => requested.PolygonOffset;
        set => requested.PolygonOffset = value;
    }

    public void SSBOMemoryBarrier() => impl.MemoryBarrier();

    public void ClearAll()
    {
        var originalClearColor = requested.ClearColor;
        try
        {
            if (HdrOutputActive)
                requested.ClearColor = ToLinearClearColor(originalClearColor);
            Apply();
            impl.ClearAll();
            frameNumber++;
        }
        finally
        {
            requested.ClearColor = originalClearColor;
        }
    }

    public void ClearColorOnly()
    {
        var originalClearColor = requested.ClearColor;
        try
        {
            if (HdrOutputActive)
                requested.ClearColor = ToLinearClearColor(originalClearColor);
            Apply();
            impl.ClearColorOnly();
        }
        finally
        {
            requested.ClearColor = originalClearColor;
        }
    }

    private static Color4 ToLinearClearColor(Color4 color) => new(
        SRgbToLinear(color.R), SRgbToLinear(color.G), SRgbToLinear(color.B), color.A);

    private static float SRgbToLinear(float value)
    {
        value = MathF.Max(value, 0f);
        return value <= 0.04045f
            ? value / 12.92f
            : MathF.Pow((value + 0.055f) / 1.055f, 2.4f);
    }

    public void ClearDepth()
    {
        ClearDepth(1f);
    }

    /// <summary>Clears the active depth attachment to a normalized depth value.</summary>
    public void ClearDepth(float depth)
    {
        if (!float.IsFinite(depth) || depth < 0f || depth > 1f)
            throw new ArgumentOutOfRangeException(nameof(depth), "Depth clear value must be finite and between zero and one.");
        Apply();
        impl.ClearDepth(depth);
    }

    private GraphicsState requested;

    internal void ApplyViewport() => impl.ApplyViewport(ref requested);

    private bool viewportErrorTriggered;

    internal void EndFrame()
    {
        if (viewports.Count != 1)
        {
            if (!viewportErrorTriggered)
            {
                FLLog.Error("Render", "Internal Error: viewports.Count != 1 at end of frame (single trigger)");
                viewportErrorTriggered = true;
            }
#if DEBUG
                throw new Exception ("viewports.Count != 1 at end of frame");
#else
            viewports = new Stack<Rectangle>([viewports.Peek()]);
#endif
        }
        gpuRetirement.EndFrame();
    }

    internal void ApplyScissor() => impl.ApplyScissor(ref requested);

    internal void ApplyRenderTarget() => impl.ApplyRenderTarget(ref requested);

    internal void SetBlendMode(ushort mode) => impl.SetBlendMode(mode);
    internal void Set2DState(bool depth, bool cull) => impl.Set2DState(depth, cull);

    internal void Apply()
    {
        ApplyRenderTarget();
        ApplyViewport();
        impl.ApplyState(ref requested);
    }

    public void TintViewport(Color4 color)
    {
        tintShader.SetUniformBlock(3, ref color);
        ApplyRenderTarget();
        ApplyViewport();
        ApplyScissor();
        impl.Set2DState(false, false);
        impl.SetBlendMode(Graphics.BlendMode.Normal);
        impl.ApplyShader(tintShader.Backing);
        impl.DrawNoVertexBuffer(PrimitiveTypes.TriangleList, 1);
    }

    public void DrawNoVertexBuffer(PrimitiveTypes type, int primitiveCount)
    {
        Apply();
        impl.DrawNoVertexBuffer(type, primitiveCount);
    }
}
