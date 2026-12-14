using LibreLancer.Render;
using Xunit;

namespace LibreLancer.Tests;

public class RendererColorSpaceTests
{
    [Fact]
    public void HdrSceneClearColorDecodesSrgbAndPreservesAlpha()
    {
        var color = new Color4(0.5f, 0.04045f, 1f, 0.25f);

        var result = RenderHelpers.PrepareSceneClearColor(color, hdrOutput: true);

        Assert.Equal(0.21404114f, result.R, 6);
        Assert.Equal(0.0031308f, result.G, 6);
        Assert.Equal(1f, result.B, 6);
        Assert.Equal(color.A, result.A);
    }

    [Fact]
    public void LdrSceneClearColorRemainsUnchanged()
    {
        var color = new Color4(0.5f, 0.04045f, 1f, 0.25f);

        var result = RenderHelpers.PrepareSceneClearColor(color, hdrOutput: false);

        Assert.Equal(color, result);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(0.0031308f)]
    [InlineData(0.04045f)]
    [InlineData(0.18f)]
    [InlineData(0.5f)]
    [InlineData(1f)]
    [InlineData(2f)]
    public void SrgbTransferFunctionsRoundTripRgbAndPreserveAlpha(float value)
    {
        var encoded = new Color4(value, value, value, 0.37f);

        var decoded = RenderHelpers.DecodeSrgb(encoded);
        var roundTrip = RenderHelpers.EncodeSrgb(decoded);

        Assert.Equal(value, roundTrip.R, 5);
        Assert.Equal(value, roundTrip.G, 5);
        Assert.Equal(value, roundTrip.B, 5);
        Assert.Equal(encoded.A, decoded.A);
        Assert.Equal(encoded.A, roundTrip.A);
    }

    [Fact]
    public void SrgbTransferFunctionsMatchThePiecewiseBreakpoints()
    {
        var decoded = RenderHelpers.DecodeSrgb(new Color4(0.04045f, 0, 0, 0.8f));
        var encoded = RenderHelpers.EncodeSrgb(new Color4(0.0031308f, 0, 0, 0.6f));

        Assert.Equal(0.0031308f, decoded.R, 6);
        Assert.Equal(0.04044994f, encoded.R, 6);
        Assert.Equal(0.8f, decoded.A);
        Assert.Equal(0.6f, encoded.A);
    }
}
