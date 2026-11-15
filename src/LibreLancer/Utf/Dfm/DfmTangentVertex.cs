using System.Numerics;
using System.Runtime.InteropServices;
using LibreLancer.Graphics;
using LibreLancer.Graphics.Vertices;

namespace LibreLancer.Utf.Dfm;

/// <summary>A per-corner DFM vertex; the original UVs, weights and bone IDs remain intact.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DfmTangentVertex : IVertexType
{
    public DfmVertex Vertex;
    public Vector4 Tangent;

    public VertexDeclaration GetVertexDeclaration() => new(
        Marshal.SizeOf<DfmTangentVertex>(),
        new VertexElement(VertexSlots.Position, 3, VertexElementType.Float, false, 0),
        new VertexElement(VertexSlots.Normal, 3, VertexElementType.Float, false, 12),
        new VertexElement(VertexSlots.Texture1, 2, VertexElementType.Float, false, 24),
        new VertexElement(VertexSlots.Texture2, 2, VertexElementType.Float, false, 32),
        new VertexElement(VertexSlots.BoneWeights, 4, VertexElementType.Float, false, 40),
        new VertexElement(VertexSlots.BoneIds, 4, VertexElementType.UnsignedByte, false, 56, true),
        new VertexElement(VertexSlots.Texture3, 2, VertexElementType.Float, false, 60),
        new VertexElement(VertexSlots.Texture4, 2, VertexElementType.Float, false, 68));
}

/// <summary>Owned by the resource manager; caches discard this handle after feature disable or shutdown.</summary>
public sealed class DfmTangentBuffer
{
    public VertexBuffer Buffer { get; }
    public bool IsDisposed { get; private set; }

    internal DfmTangentBuffer(VertexBuffer buffer) => Buffer = buffer;

    internal void Dispose()
    {
        if (IsDisposed) return;
        Buffer.Dispose();
        IsDisposed = true;
    }
}
