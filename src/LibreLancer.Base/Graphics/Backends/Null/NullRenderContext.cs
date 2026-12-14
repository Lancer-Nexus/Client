using System;
using System.Numerics;
using LibreLancer.Graphics;
using LibreLancer.Graphics.Vertices;

namespace LibreLancer.Graphics.Backends.Null;

internal class NullRenderContext : IRenderContext
{
    public void Dispose() { }

    public bool ReadbackIsBottomUp => false;
    public AntialiasMode MaxAntialias => AntialiasMode.SMAAUltra;
    public int MaxAnisotropy => 0;
    public int AnisotropyLevel { get; set; }
    public bool SupportsWireframe => false;
    public bool SupportsGpuTimerQueries => false;
    public bool RenderDocMaterialMarkersEnabled => false;
    public void PushRenderDocMaterialMarker(string label) { }
    public void PopRenderDocMaterialMarker() { }
    public IGpuTimerQuery? CreateGpuTimerQuery() => null;
    public void Init(ref GraphicsState requested)
    {
        FLLog.Info("Graphics", "NULL backend requested");
        requested.BlendEnabled = true;
        requested.ClearColor = Color4.Black;
        requested.DepthEnabled = true;
        requested.CullEnabled = true;
        requested.CullFaces = CullFaces.Back;
        requested.BlendMode = BlendMode.Normal;
        requested.ScissorEnabled = false;
        requested.DepthFunction = (int)DepthFunction.LessEqual;
        requested.DepthRange = new Vector2(0, 1);
        requested.ColorWrite = true;
        requested.DepthWrite = true;
    }

    public void ApplyState(ref GraphicsState requested)
    {
    }

    public void ApplyViewport(ref GraphicsState requested)
    {
    }

    public void SetIdentityCamera()
    {
    }

    public void SetCamera(ICamera camera)
    {
    }

    public void ApplyScissor(ref GraphicsState requested)
    {
    }

    public void ApplyRenderTarget(ref GraphicsState requested)
    {
    }

    public void Set2DState(bool cull, bool depth)
    {
    }

    public void SetBlendMode(ushort mode)
    {
    }

    public void ClearAll()
    {
    }

    public void ClearColorOnly()
    {
    }

    public void ClearDepth()
    {
    }

    public void ClearDepth(float depth)
    {
    }

    public void MemoryBarrier()
    {
    }

    public void ApplyShader(IShader? shader)
    {
    }


    public IShader CreateShader(ReadOnlySpan<byte> program) =>
        new NullShader();

    public IElementBuffer CreateElementBuffer(int count, bool isDynamic = false) =>
        new NullElementBuffer(count);

    public IVertexBuffer CreateVertexBuffer(Type type, int length, bool isStream = false) =>
        new NullVertexBuffer(type, length, isStream);

    public IVertexBuffer CreateVertexBuffer(IVertexType type, int length, bool isStream = false) =>
        new NullVertexBuffer(type, length, isStream);

    public ITexture2D CreateTexture2D(int width, int height, bool hasMipMaps, SurfaceFormat format) =>
        new NullTexture2D(width, height, hasMipMaps, format, 1);

    public ITextureCube CreateTextureCube(int size, bool mipMap, SurfaceFormat format) =>
        new NullTextureCube(size, format, 1, 256 * 256 * 6);

    public IDepthBuffer CreateDepthBuffer(int width, int height, bool stencil) =>
        new NullDepthBuffer(stencil);

    public IRenderTarget2D CreateRenderTarget2D(ITexture2D texture, IDepthBuffer? buffer) =>
        new NullRenderTarget2D(texture.Width, texture.Height, texture.Format,
            texture.Format == SurfaceFormat.Depth || buffer != null, buffer?.HasStencil ?? false);

    public IMultisampleTarget CreateMultisampleTarget(int width, int height, int samples,
        SurfaceFormat colorFormat = SurfaceFormat.Bgra8) =>
        new NullMultisampleTarget(width, height, samples);

    public IStorageBuffer CreateStorageBuffer(int size, int stride) =>
        new NullStorageBuffer(size, stride);

    public bool HasFeature(GraphicsFeature feature) => false;

    public string GetRenderer() => "NULL";

    public void MakeCurrent(IntPtr sdlWindow)
    {
    }

    public unsafe void SwapWindow(IntPtr sdlWindow, bool vsync, bool fullscreen)
    {
        if (SDL3.Supported)
        {
            SDL3.SDL_Surface* window_surface = (SDL3.SDL_Surface*)SDL3.SDL_GetWindowSurface(sdlWindow);
            var r = new SDL3.SDL_Rect();
            r.x = 0;
            r.y = 0;
            r.w = window_surface->w;
            r.h = window_surface->h;
            SDL3.SDL_FillSurfaceRect((IntPtr)window_surface, (IntPtr)(&r), 0xFFFF0000);
            SDL3.SDL_UpdateWindowSurface(sdlWindow);
        }
        else
        {
            SDL2.SDL_Surface* window_surface = (SDL2.SDL_Surface*)SDL2.SDL_GetWindowSurface(sdlWindow);
            var r = new SDL2.SDL_Rect();
            r.x = 0;
            r.y = 0;
            r.w = window_surface->w;
            r.h = window_surface->h;
            SDL2.SDL_FillRect((IntPtr)window_surface, ref r, 0xFFFF0000);
            SDL2.SDL_UpdateWindowSurface(sdlWindow);
        }

    }

    public void ReadBackbuffer(Span<Bgra8> pixels, int width, int height)
    {
        var required = checked(width * height);
        if (width <= 0 || height <= 0 || pixels.Length < required)
            throw new ArgumentException("Invalid backbuffer readback dimensions or destination length");
        pixels[..required].Clear();
    }

    public Point GetDrawableSize(IntPtr sdlWindow)
    {
        if (SDL3.Supported)
        {
            SDL3.SDL_GetWindowSize(sdlWindow, out int windowWidth, out int windowHeight);
            return new Point(windowWidth, windowHeight);
        }
        else
        {
            SDL2.SDL_GetWindowSize(sdlWindow, out int windowWidth, out int windowHeight);
            return new Point(windowWidth, windowHeight);
        }
    }

    public void AfterGpuWork(Action release) => release();
    public void CompleteGpuWork() { }

    public void QueryFences()
    {
    }

    public void SetTextureSlot(int slot, Texture? texture)
    {
    }

    public void SetSamplerState(int slot, SamplerState state)
    {
    }

    public void DrawNoVertexBuffer(PrimitiveTypes type, int primitiveCount)
    {
    }
}
