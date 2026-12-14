using System.IO;
using System.Linq;
using System.Text;
using Xunit;

namespace LibreLancer.Tests;

public sealed class ShadowShaderContractTests
{
    private static string ReadShader(string suffix)
    {
        var assembly = typeof(ShadowShaderContractTests).Assembly;
        var resource = assembly.GetManifestResourceNames()
            .Single(x => x.EndsWith(suffix, System.StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(resource)!;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    [Fact]
    public void ShadowReceiverBiasIsAppliedToEveryPcfDepthComparison()
    {
        var source = ReadShader("Shaders.includes.Lighting.hlsl");
        Assert.Contains("float ShadowBias;", source);
        Assert.Contains("receiverDepth - ShadowBias <= sampleDepth", source);
        Assert.Contains("return visible / 9.0;", source);
    }

    [Fact]
    public void ShadowDepthConversionMatchesTheSelectedBackendContract()
    {
        var source = ReadShader("Shaders.includes.Lighting.hlsl");
        Assert.Contains("ShadowZeroToOneClipDepth > 0.5 ? ndc.z * 0.5 + 0.5 : ndc.z", source);
        Assert.Contains("ShadowFarViewProjection", source);
        Assert.Contains("float tileStart = useFar ? 0.5 : 0.0", source);
        Assert.Contains("float tileTexelSizeY = ShadowTexelSize * 0.5", source);
        Assert.Contains("tileStart + tileTexelSizeY * 1.5", source);
        Assert.Contains("tileStart + 0.5 - tileTexelSizeY * 1.5", source);
        Assert.Contains("clip.w <= 0.0", source);
        Assert.Contains("any(uv < 0.0) || any(uv > 1.0)", source);
    }

    [Theory]
    [InlineData("Shaders.Basic.frag.hlsl", "#ifdef DEPTH_ONLY")]
    [InlineData("Shaders.PBR.frag.hlsl", "#ifdef DEPTH_ONLY")]
    public void DepthOnlyShaderPreservesAlphaCutout(string resourceSuffix, string depthOnlyMarker)
    {
        var source = ReadShader(resourceSuffix);
        var depthOnly = source.IndexOf(depthOnlyMarker, System.StringComparison.Ordinal);
        Assert.True(depthOnly >= 0);
        var depthEnd = source.IndexOf("#else", depthOnly, System.StringComparison.Ordinal);

        Assert.True(depthEnd > depthOnly);
        var depthSource = source.Substring(depthOnly, depthEnd - depthOnly);
        Assert.Contains("DtTexture.Sample", depthSource);
        Assert.Contains("alpha < 0.5", depthSource);
        Assert.Contains("discard", depthSource);
    }
}
