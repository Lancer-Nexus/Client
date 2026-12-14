using System.Numerics;
using System.Runtime.InteropServices;
using LibreLancer.Render.Materials;
using Xunit;

namespace LibreLancer.Tests;

public class AsteroidBandFadeTests
{
    [Fact]
    public void FadeDistancesScaleByRetailBandHeight()
    {
        var fade = new Vector4(1f, 1.35f, 15f, 17f);

        Assert.Equal(new Vector4(1000f, 1350f, 15000f, 17000f),
            AsteroidBandFadeMath.ScaleDistances(fade, 1000f));
    }

    [Fact]
    public void DistanceFadeUsesInnerAndOuterSquaredDistanceRanges()
    {
        var distances = new Vector4(10f, 20f, 30f, 40f);
        var innerMidpointSquared = (distances.X * distances.X + distances.Y * distances.Y) / 2f;
        var outerMidpointSquared = (distances.Z * distances.Z + distances.W * distances.W) / 2f;

        Assert.Equal(0f, AsteroidBandFadeMath.EvaluateAlpha(9f * 9f, 1f, distances));
        Assert.Equal(0.5f, AsteroidBandFadeMath.EvaluateAlpha(innerMidpointSquared, 1f, distances));
        Assert.Equal(1f, AsteroidBandFadeMath.EvaluateAlpha(25f * 25f, 1f, distances));
        Assert.Equal(0.5f, AsteroidBandFadeMath.EvaluateAlpha(outerMidpointSquared, 1f, distances));
        Assert.Equal(0f, AsteroidBandFadeMath.EvaluateAlpha(41f * 41f, 1f, distances));
    }

    [Theory]
    [InlineData(0.29f, 0f)]
    [InlineData(0.3f, 0f)]
    [InlineData(0.4f, 0.5f)]
    [InlineData(0.5f, 1f)]
    [InlineData(0.8f, 1f)]
    public void GrazingAngleFadeMatchesRetailThresholds(float facing, float expected)
    {
        Assert.Equal(expected, AsteroidBandFadeMath.EvaluateAlpha(25f * 25f, facing,
            new Vector4(10f, 20f, 30f, 40f)), 5);
    }

    [Fact]
    public void UniformLayoutMatchesTheShaderConstantBufferRegisters()
    {
        var type = typeof(AsteroidBandMaterial).GetNestedType("BandParameters",
            System.Reflection.BindingFlags.NonPublic)!;

        Assert.Equal(48, Marshal.SizeOf(type));
        Assert.Equal(0, Marshal.OffsetOf(type, "ColorShift").ToInt32());
        Assert.Equal(16, Marshal.OffsetOf(type, "TextureAspect").ToInt32());
        Assert.Equal(20, Marshal.OffsetOf(type, "Padding").ToInt32());
        Assert.Equal(32, Marshal.OffsetOf(type, "FadeDistances").ToInt32());
    }
}
