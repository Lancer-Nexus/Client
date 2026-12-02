using System.Numerics;
using LibreLancer.Media;
using Xunit;

namespace LibreLancer.Tests;

public sealed class AudioSpatialPitchTests
{
    [Theory]
    [InlineData(0, 100, 1.030003f)]
    [InlineData(0, -100, 0.971695f)]
    [InlineData(-100, 0, 1.029129f)]
    [InlineData(100, 0, 0.970871f)]
    [InlineData(100, 100, 1)]
    [InlineData(-100, -100, 1)]
    public void RadialMotionHasExpectedFrequencyRatio(float listenerSpeed, float sourceSpeed, float expected)
    {
        var pitch = AudioManager.CalculateSpatialPitch(1, true, Vector3.UnitX * 10,
            Vector3.UnitX * listenerSpeed, Vector3.UnitX * sourceSpeed);
        Assert.InRange(pitch, expected - 0.00001f, expected + 0.00001f);
    }

    [Fact]
    public void TransverseMotionDoesNotShiftFrequency()
    {
        Assert.Equal(1.25f, AudioManager.CalculateSpatialPitch(1.25f, true, Vector3.UnitX * 10,
            Vector3.UnitY * 300, Vector3.UnitZ * 200));
    }

    [Fact]
    public void NonSpatialAndCoincidentSourcesKeepAuthoredPitch()
    {
        Assert.Equal(0.8f, AudioManager.CalculateSpatialPitch(0.8f, false, Vector3.UnitX,
            Vector3.UnitX * 100, -Vector3.UnitX * 100));
        Assert.Equal(0.8f, AudioManager.CalculateSpatialPitch(0.8f, true, Vector3.Zero,
            Vector3.UnitX * 100, -Vector3.UnitX * 100));
    }
}
