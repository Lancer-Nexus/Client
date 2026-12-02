using System;
using LibreLancer.Graphics;
using LibreLancer.Graphics.Vertices;

namespace LibreLancer.Graphics.Backends;

internal interface IRenderContext : IDisposable
{
    AntialiasMode MaxAntialias { get; }
    int MaxAnisotropy { get; }
    int AnisotropyLevel { get; set; }
    bool SupportsWireframe { get; }
    void Init(ref GraphicsState requested);
    void ApplyState(ref GraphicsState requested);
    void ApplyViewport(ref GraphicsState requested);
    void ApplyScissor(ref GraphicsState requested);
    void ApplyRenderTarget(ref GraphicsState requested);
    void ApplyShader(IShader shader);

    void Set2DState(bool cull, bool depth);

    void SetBlendMode(ushort mode);

    void ClearAll();
    void ClearColorOnly();
    void ClearDepth();
    void ClearDepth(float depth);
    void MemoryBarrier();

    IShader CreateShader(ReadOnlySpan<byte> program);

    IElementBuffer CreateElementBuffer(int count, bool isDynamic = false);
    IVertexBuffer CreateVertexBuffer(Type type, int length, bool isStream = false);
    IVertexBuffer CreateVertexBuffer(IVertexType type, int length, bool isStream = false);

    ITexture2D CreateTexture2D(int width, int height, bool hasMipMaps, SurfaceFormat format);

    ITextureCube CreateTextureCube(int size, bool mipMap, SurfaceFormat format);

    IDepthBuffer CreateDepthBuffer(int width, int height, bool stencil);

    IRenderTarget2D CreateRenderTarget2D(ITexture2D texture, IDepthBuffer? buffer);

    IMultisampleTarget CreateMultisampleTarget(int width, int height, int samples,
        SurfaceFormat colorFormat = SurfaceFormat.Bgra8);

    IStorageBuffer CreateStorageBuffer(int size, int stride);

    bool SupportsGpuTimerQueries { get; }
    IGpuTimerQuery? CreateGpuTimerQuery();

    void SetCamera(ICamera camera);
    void SetIdentityCamera();

    bool HasFeature(GraphicsFeature feature);

    string GetRenderer();

    /// <summary>True when backbuffer readback rows are returned from bottom to top.</summary>
    bool ReadbackIsBottomUp { get; }

    void MakeCurrent(IntPtr sdlWindow);
    void SwapWindow(IntPtr sdlWindow, bool vsync, bool fullscreen);
    void ReadBackbuffer(Span<Bgra8> pixels, int width, int height);

    Point GetDrawableSize(IntPtr sdlWindow);

    void QueryFences();
    void AfterGpuWork(Action release);
    void CompleteGpuWork();

    void SetTextureSlot(int slot, Texture? texture);
    void SetSamplerState(int slot, SamplerState state);
    void DrawNoVertexBuffer(PrimitiveTypes type, int primitiveCount);

    bool RenderDocMaterialMarkersEnabled { get; }
    void PushRenderDocMaterialMarker(string label);
    void PopRenderDocMaterialMarker();
}
