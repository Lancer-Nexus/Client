using System;
using System.Numerics;
using System.Runtime.InteropServices;
using LibreLancer.Graphics;
using LibreLancer.Graphics.Vertices;
using LibreLancer.Resources;
using LibreLancer.Shaders;
using LibreLancer.Utf.Mat;

namespace LibreLancer.Render.Materials;

internal static class AsteroidBandFadeMath
{
    public static Vector4 ScaleDistances(Vector4 fade, float bandHeight) => fade * bandHeight;

    public static float EvaluateAlpha(float distanceSquared, float normalDotView, Vector4 distances)
    {
        var fadeSquared = distances * distances;
        float alpha;
        if (distanceSquared <= fadeSquared.Y)
        {
            if (distanceSquared < fadeSquared.X)
                return 0f;
            var range = fadeSquared.Y - fadeSquared.X;
            alpha = range > 0f ? (distanceSquared - fadeSquared.X) / range : 1f;
        }
        else if (distanceSquared < fadeSquared.Z)
        {
            alpha = 1f;
        }
        else if (distanceSquared > fadeSquared.W)
        {
            alpha = 0f;
        }
        else
        {
            var range = fadeSquared.W - fadeSquared.Z;
            alpha = range > 0f ? (fadeSquared.W - distanceSquared) / range : 0f;
        }

        var facing = MathF.Abs(normalDotView);
        if (facing < 0.3f)
            alpha = 0f;
        else if (facing < 0.5f)
            alpha *= (facing - 0.3f) * 5f;
        return Math.Clamp(alpha, 0f, 1f);
    }
}

public class AsteroidBandMaterial : RenderMaterial
{
    public Color4 ColorShift;
    public float TextureAspect;
    public Vector4 FadeDistances;
    public required string Texture;

    public AsteroidBandMaterial(ResourceManager library) : base(library)
    {
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct BandParameters
    {
        public Color4 ColorShift;
        public float TextureAspect;
        public Vector3 Padding;
        public Vector4 FadeDistances;
    }

    public override void Use(RenderContext rstate, IVertexType vertextype, ref Lighting lights, int userData)
    {
        var shader = AllShaders.AsteroidBand.Get(0);
        SetWorld(shader);
        var p = new BandParameters()
        {
            ColorShift = ColorShift,
            TextureAspect = TextureAspect,
            FadeDistances = FadeDistances
        };
        shader.SetUniformBlock(3, ref p);
        var ma = new Vector4(0, 0, 1, 1);
        shader.SetUniformBlock(4, ref ma);
        SetLights(shader, ref lights, rstate.FrameNumber, rstate.HdrOutputActive);
        BindTexture(rstate, 0, Texture, 0, SamplerFlags.Default);
        rstate.BlendMode = BlendMode.Normal;
        rstate.Shader = shader;
    }

    public override bool IsTransparent => true;

    public override bool DisableCull => true;
}
