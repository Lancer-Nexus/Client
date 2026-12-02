using System.Reflection;
using LibreLancer.Render.Materials;
using Xunit;

namespace LibreLancer.Tests;

public class DetailMapPbrRoutingTests
{
    [Fact]
    public void DetailMapMaterialRoutesMatNormalSamplerThroughPbrWhenLit()
    {
        AssertMatNormalRouting(new DetailMapMaterial(null!, "diffuse", "detail")
        {
            NmSampler = "hull_normal"
        });
    }

    [Fact]
    public void Masked2DetailMapMaterialRoutesMatNormalSamplerThroughPbrWhenLit()
    {
        AssertMatNormalRouting(new Masked2DetailMapMaterial(null!, "diffuse", "mask0", "mask1")
        {
            NmSampler = "hull_normal"
        });
    }

    [Fact]
    public void IllumDetailMapMaterialRoutesMatNormalSamplerThroughPbrWhenLit()
    {
        AssertMatNormalRouting(new IllumDetailMapMaterial(null!, "diffuse", "mask0", "mask1")
        {
            NmSampler = "hull_normal"
        });
    }

    [Fact]
    public void DetailMap2Dm1Msk2PassMaterialRoutesMatNormalSamplerThroughPbrWhenLit()
    {
        AssertMatNormalRouting(new DetailMap2Dm1Msk2PassMaterial(null!, "diffuse", "mask")
        {
            NmSampler = "hull_normal"
        });
    }

    private static void AssertMatNormalRouting(object material)
    {
        var needsPbr = material.GetType().GetMethod("NeedsPbr",
            BindingFlags.Instance | BindingFlags.NonPublic)!;

        Assert.True((bool)needsPbr.Invoke(material, [true])!);
        Assert.False((bool)needsPbr.Invoke(material, [false])!);
    }
}
