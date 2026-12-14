namespace LibreLancer.Graphics.Backends.OpenGL;

internal abstract class GLRenderTarget : IRenderTarget
{
    public abstract bool HasColor { get; }
    public abstract SurfaceFormat? ColorFormat { get; }
    public abstract bool HasDepth { get; }
    public abstract bool HasStencil { get; }
    internal abstract void BindFramebuffer();
    public abstract void Dispose();
}
