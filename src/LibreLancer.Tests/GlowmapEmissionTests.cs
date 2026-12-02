using LibreLancer;
using LibreLancer.Data.IO;
using LibreLancer.Render.Materials;
using LibreLancer.Resources;
using LibreLancer.Utf.Mat;
using Xunit;

namespace LibreLancer.Tests;

public class GlowmapEmissionTests
{
    private static ServerResourceManager Resources() => new(null, new FileSystem());

    [Fact]
    public void GlowmapWithoutEmissionColorDefaultsToWhiteMask()
    {
        var resources = Resources();
        var material = new Material(resources) { Type = "DcDtEt", EtName = "glow" };

        material.Initialize(resources);

        Assert.Equal(Color4.White, Assert.IsType<BasicMaterial>(material.Render).Ec);
    }

    [Fact]
    public void ExplicitEmissionColorIsPreservedForGlowmapMask()
    {
        var emission = new Color4(0.25f, 0.5f, 0.75f, 1f);
        var resources = Resources();
        var material = new Material(resources) { Type = "DcDtEcEt", EtName = "glow", Ec = emission };

        material.Initialize(resources);

        Assert.Equal(emission, Assert.IsType<BasicMaterial>(material.Render).Ec);
    }
}
