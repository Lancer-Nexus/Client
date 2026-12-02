
namespace LibreLancer.Graphics.Backends.Null;

internal class NullMultisampleTarget : IMultisampleTarget
{
    public NullMultisampleTarget(int width, int height, int samples)
    {
        Width = width;
        Height = height;
        Samples = samples;
    }

    public void Dispose()
    {
    }

    public int Width { get; }
    public int Height { get; }
    public int Samples { get; }
    public bool HasColor => true;
    public SurfaceFormat? ColorFormat => null;
    public bool HasDepth => true;
    public MultisampleColorFormat RequestedColorFormat => MultisampleColorFormat.Unknown;
    public int RequestedDepthBits => 24;
    public long EstimatedMemoryBytes => (long)Width * Height * Samples * 8;
    public void BlitToScreen(Point offset)
    {
    }

    public void BlitToRenderTarget(IRenderTarget2D rTarget)
    {
    }

    public bool HasStencil => false;
}
