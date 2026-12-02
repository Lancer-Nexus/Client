
namespace LibreLancer.Graphics.Backends;

internal enum MultisampleColorFormat
{
    Unknown,
    Rgba8,
    Rgba16Float,
    RgbaImplementationDefined
}

internal interface IMultisampleTarget : IRenderTarget
{
    int Width { get; }
    int Height { get; }
    int Samples { get; }
    MultisampleColorFormat RequestedColorFormat { get; }
    int RequestedDepthBits { get; }
    long EstimatedMemoryBytes { get; }
    void BlitToScreen(Point offset);
    void BlitToRenderTarget(IRenderTarget2D rTarget);
}
