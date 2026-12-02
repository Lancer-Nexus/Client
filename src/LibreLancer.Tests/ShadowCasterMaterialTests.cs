using LibreLancer.Render;
using LibreLancer.Render.Materials;
using Xunit;

namespace LibreLancer.Tests;

public sealed class ShadowCasterMaterialTests
{
    [Fact]
    public void AlphaTestedBasicMaterialCastsCutoutShadow()
    {
        var material = new BasicMaterial("DcDt", null!)
        {
            AlphaEnabled = true,
            AlphaTest = true
        };

        Assert.True(material.IsTransparent);
        Assert.True(material.CanCastShadow);
    }

    [Fact]
    public void AlphaTestedCutoutsBypassTransparentQueueInDepthOnlyPass()
    {
        var material = new BasicMaterial("DcDt", null!)
        {
            AlphaEnabled = true,
            AlphaTest = true
        };

        Assert.True(material.IsTransparent);
        Assert.False(CommandBuffer.ShouldQueueTransparentCommand(
            depthOnlyPass: true, transparent: material.IsTransparent, opacity: 1f));
        Assert.True(CommandBuffer.ShouldQueueTransparentCommand(
            depthOnlyPass: false, transparent: material.IsTransparent, opacity: 1f));
    }

    [Fact]
    public void BlendedOrFadedBasicMaterialDoesNotCastSolidShadow()
    {
        var material = new BasicMaterial("DcDt", null!)
        {
            AlphaEnabled = true,
            AlphaTest = true,
            OcEnabled = true,
            Oc = 0.5f
        };

        Assert.False(material.CanCastShadow);

        material.OcEnabled = false;
        material.OpacityMultiplier = 0.5f;
        Assert.False(material.CanCastShadow);
    }

    [Fact]
    public void NonCutoutTransparentBasicMaterialDoesNotCastShadow()
    {
        var material = new BasicMaterial("DcDt", null!)
        {
            AlphaEnabled = true
        };

        Assert.True(material.IsTransparent);
        Assert.False(material.CanCastShadow);
    }
}
