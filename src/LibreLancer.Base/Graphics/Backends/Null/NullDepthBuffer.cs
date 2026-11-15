namespace LibreLancer.Graphics.Backends.Null;

internal class NullDepthBuffer : IDepthBuffer
{
    public bool HasStencil { get; }

    public NullDepthBuffer(bool hasStencil = false) => HasStencil = hasStencil;

    public void Dispose()
    {
    }
}
