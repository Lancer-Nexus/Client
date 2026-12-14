using System;

namespace LibreLancer.Graphics.Backends;

public interface IRenderTarget : IDisposable
{
    bool HasColor { get; }
    SurfaceFormat? ColorFormat { get; }
    bool HasDepth { get; }
    bool HasStencil { get; }
}
