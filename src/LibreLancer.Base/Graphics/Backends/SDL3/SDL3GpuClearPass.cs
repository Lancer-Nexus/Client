using System;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using LibreLancer.Graphics.Backends;
using LibreLancer.Platforms;

namespace LibreLancer.Graphics.Backends.SDL3Gpu;

/// <summary>Emulates scissored framebuffer clears with a fullscreen SDL_GPU draw.</summary>
internal sealed class SDL3GpuClearPass : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct ClearParameters
    {
        public Vector4 Color;
        public float Depth;
    }

    private readonly SDL3GpuShader shader;
    private bool disposed;

    public IntPtr Device { get; }

    public SDL3GpuClearPass(IntPtr device, SDL3GpuWorkQueue workQueue)
    {
        if (device == IntPtr.Zero)
            throw new ArgumentException("SDL_GPU device handle is null.", nameof(device));
        ArgumentNullException.ThrowIfNull(workQueue);
        if (workQueue.Device != device)
            throw new ArgumentException("SDL_GPU clear shader and work queue must use the same device.", nameof(workQueue));

        using var stream = typeof(SDL3GpuClearPass).Assembly.GetManifestResourceStream("SDLGPUClear.bin")
                           ?? throw new FileNotFoundException("SDLGPUClear.bin");
        var bundle = BytecodesBundle.FromStream(stream);
        if (bundle.ShaderCount != 1)
            throw new InvalidDataException("SDLGPUClear shader bundle must contain exactly one variant.");
        shader = new SDL3GpuShader(device,
            SDL3GpuShaderProgramReader.Parse(bundle.GetShader(0)), workQueue);
        Device = device;
    }

    public void Clear(SDL3GpuDrawState drawState, SDL3GpuRenderPass pass,
        in GraphicsState requested, int width, int height,
        bool clearColor, bool clearDepth, bool clearStencil, float depthValue = 1f)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        ArgumentNullException.ThrowIfNull(drawState);
        ArgumentNullException.ThrowIfNull(pass);
        if (width <= 0 || height <= 0)
            throw new ArgumentOutOfRangeException(nameof(width));
        if (!clearColor && !clearDepth && !clearStencil)
            return;

        var parameters = new ClearParameters
        {
            Color = new Vector4(requested.ClearColor.R, requested.ClearColor.G,
                requested.ClearColor.B, requested.ClearColor.A),
            Depth = depthValue
        };
        shader.SetUniformBlock(3, ref parameters);

        var clearState = requested;
        clearState.Shader = shader;
        clearState.Viewport = new Rectangle(0, 0, width, height);
        if (!clearState.ScissorEnabled)
            clearState.ScissorRect = clearState.Viewport;
        clearState.BlendMode = BlendMode.Opaque;
        clearState.BlendEnabled = false;
        clearState.CullEnabled = false;
        clearState.DepthEnabled = false;
        clearState.DepthWrite = clearDepth && requested.DepthWrite;
        clearState.ColorWrite = clearColor && requested.ColorWrite;
        clearState.PolygonOffset = Vector2.Zero;
        clearState.StencilEnabled = clearStencil;
        clearState.Stencil = new StencilTest(StencilFunction.Always,
            StencilOperation.Keep, StencilOperation.Keep, StencilOperation.Replace,
            reference: 0, uint.MaxValue);

        try
        {
            drawState.ApplyState(in clearState);
            drawState.PrepareDrawNoVertexBuffer(PrimitiveTypes.TriangleList);
            pass.Draw(3);
        }
        finally
        {
            drawState.ApplyState(in requested);
        }
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        shader.Dispose();
    }
}
