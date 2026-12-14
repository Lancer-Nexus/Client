using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using SimpleMesh;

namespace LibreLancer.Utf.Dfm;

public static class DfmTangentBuilder
{
    // Also bounds the transient CPU work for malformed/unreasonably large groups.
    public const int MaxCorners = 262144;
    private const float MinProjectedTangentLengthSquared = 1e-6f;

    /// <summary>Expands one face group to a non-indexed list, preserving strip parity and per-corner seams.</summary>
    public static DfmTangentVertex[] Build(DfmVertex[] vertices, FaceGroup group, int uvChannel)
    {
        if (uvChannel is < 0 or > 1) throw new ArgumentOutOfRangeException(nameof(uvChannel));
        var strip = group.TriangleStripIndices;
        var indices = strip ?? group.FaceIndices ?? throw new InvalidDataException("DFM group has no indices");
        var corners = strip != null ? checked(Math.Max(0, indices.Length - 2) * 3) : indices.Length;
        if (corners > MaxCorners || corners % 3 != 0)
            throw new InvalidDataException("DFM tangent group exceeds corner limit or has an incomplete triangle");
        var expanded = new List<DfmTangentVertex>(corners);
        void Triangle(int a, int b, int c)
        {
            if ((uint)a >= vertices.Length || (uint)b >= vertices.Length || (uint)c >= vertices.Length)
                throw new InvalidDataException("DFM triangle index exceeds vertex range");
            // Connector triangles in strips have no rasterized area. Keep their parity in the caller.
            if (a == b || b == c || c == a) return;
            expanded.Add(new() { Vertex = vertices[a] });
            expanded.Add(new() { Vertex = vertices[b] });
            expanded.Add(new() { Vertex = vertices[c] });
        }
        if (strip != null)
        {
            for (int i = 2; i < strip.Length; i++)
                if ((i & 1) == 0) Triangle(strip[i - 2], strip[i - 1], strip[i]);
                else Triangle(strip[i - 1], strip[i - 2], strip[i]);
        }
        else
        {
            for (int i = 0; i < indices.Length; i += 3)
                Triangle(indices[i], indices[i + 1], indices[i + 2]);
        }
        var result = expanded.ToArray();
        foreach (var v in result)
        {
            var uv = uvChannel == 0 ? v.Vertex.Texture1 : v.Vertex.Texture2;
            if (!Finite(v.Vertex.Position) || !Finite(v.Vertex.Normal) || !float.IsFinite(uv.X) || !float.IsFinite(uv.Y))
                throw new InvalidDataException("Non-finite DFM tangent input");
        }
        if (result.Length > 0) TangentGeneration.GenerateMikkTSpace(new Geometry(result, uvChannel));
        for (int i = 0; i < result.Length; i++)
        {
            var n = Normalize(result[i].Vertex.Normal, Vector3.UnitZ);
            var fallback = Normalize(Vector3.Cross(MathF.Abs(n.Z) < 0.999f ? Vector3.UnitZ : Vector3.UnitY, n), Vector3.UnitX);
            var t = result[i].Tangent;
            var direction = Normalize(new Vector3(t.X, t.Y, t.Z), fallback);
            var projected = direction - n * Vector3.Dot(n, direction);
            // A nearly normal-parallel result can normalize float residue into a non-orthogonal unit tangent.
            direction = Vector3.Dot(projected, projected) < MinProjectedTangentLengthSquared
                ? fallback
                : Normalize(projected, fallback);
            // Undo the SimpleMesh exporter adapter's sign inversion, as in VMeshTangentBuilder.
            result[i].Tangent = new(direction, t.W > 0 ? -1 : 1);
        }
        return result;
    }

    private static bool Finite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
    private static Vector3 Normalize(Vector3 v, Vector3 fallback)
    {
        if (!Finite(v)) return fallback;
        var scale = MathF.Max(MathF.Abs(v.X), MathF.Max(MathF.Abs(v.Y), MathF.Abs(v.Z)));
        if (scale < 1e-20f) return fallback;
        var scaled = v / scale;
        return scaled / MathF.Sqrt(Vector3.Dot(scaled, scaled));
    }

    private sealed class Geometry(DfmTangentVertex[] vertices, int channel) : ITangentGeometry
    {
        public int GetNumFaces() => vertices.Length / 3;
        public int GetNumVerticesOfFace(int face) => 3;
        public Vector3 GetPosition(int face, int corner) => vertices[face * 3 + corner].Vertex.Position;
        public Vector3 GetNormal(int face, int corner) => Normalize(vertices[face * 3 + corner].Vertex.Normal, Vector3.UnitZ);
        public Vector2 GetTexCoord(int face, int corner) => channel == 0
            ? vertices[face * 3 + corner].Vertex.Texture1 : vertices[face * 3 + corner].Vertex.Texture2;
        public void SetTangent(Vector4 tangent, int face, int corner) => vertices[face * 3 + corner].Tangent = tangent;
    }
}
