using System;
using System.Reflection;
using System.Runtime.InteropServices;
using LibreLancer.Render.Materials;
using Xunit;
namespace LibreLancer.Tests;
public class NormalMapShaderTests
{
    [Fact]
    public void StrengthDefaultsToOneAndAllowsDisabledAndMaximum()
    {
        var material=new BasicMaterial("DcDt",null!);
        Assert.Equal(1,material.NormalStrength);
        material.NormalStrength=0;Assert.Equal(0,material.NormalStrength);
        material.NormalStrength=16;Assert.Equal(16,material.NormalStrength);
    }
    [Theory]
    [InlineData(float.NaN)] [InlineData(float.PositiveInfinity)] [InlineData(-1f)] [InlineData(16.1f)]
    public void RejectsInvalidStrength(float value)
    {
        var material=new BasicMaterial("DcDt",null!);
        Assert.Throws<ArgumentOutOfRangeException>(()=>material.NormalStrength=value);
        Assert.Equal(1,material.NormalStrength);
    }
    [Theory]
    [InlineData("BasicParameters",80,48)] [InlineData("PBRParameters",176,44)]
    public void UniformLayoutMatchesHlslRegisters(string name,int size,int strengthOffset)
    {
        var type=typeof(BasicMaterial).GetNestedType(name,BindingFlags.NonPublic)!;
        Assert.Equal(size,Marshal.SizeOf(type));
        Assert.Equal(strengthOffset,Marshal.OffsetOf(type,"NormalStrength").ToInt32());
    }

    [Fact]
    public void PbrEnvironmentMipCountMatchesHlslRegister()
    {
        var type=typeof(BasicMaterial).GetNestedType("PBRParameters",BindingFlags.NonPublic)!;
        Assert.Equal(176,Marshal.SizeOf(type));
        Assert.Equal(48,Marshal.OffsetOf(type,"EnvMipCount").ToInt32());
        Assert.Equal(52,Marshal.OffsetOf(type,"EnvMapStrength").ToInt32());
    }

    [Theory]
    [InlineData("BasicParameters")]
    [InlineData("PBRParameters")]
    public void EnvironmentMapStrengthUsesTheFinalMaterialRegister(string name)
    {
        var type=typeof(BasicMaterial).GetNestedType(name,BindingFlags.NonPublic)!;
        Assert.Equal(name == "PBRParameters" ? 176 : 80,Marshal.SizeOf(type));
        Assert.Equal(52,Marshal.OffsetOf(type,"EnvMapStrength").ToInt32());
    }

    [Fact]
    public void PbrFadeRangeMatchesHlslRegister()
    {
        var type=typeof(BasicMaterial).GetNestedType("PBRParameters",BindingFlags.NonPublic)!;
        Assert.Equal(160,Marshal.OffsetOf(type,"FadeRange").ToInt32());
        Assert.Equal(168,Marshal.OffsetOf(type,"FadePadding").ToInt32());
    }

    [Fact]
    public void PbrParametersMatchSpirvStd430MemberOffsets()
    {
        var type=typeof(BasicMaterial).GetNestedType("PBRParameters",BindingFlags.NonPublic)!;
        Assert.Equal(80,Marshal.OffsetOf(type,"Padding").ToInt32());
        Assert.Equal(96,Marshal.OffsetOf(type,"DetailMapParameters").ToInt32());
        Assert.Equal(112,Marshal.OffsetOf(type,"AmbientScale").ToInt32());
        Assert.Equal(128,Marshal.OffsetOf(type,"TexCoordSelectors1").ToInt32());
        Assert.Equal(144,Marshal.OffsetOf(type,"TexCoordSelectors2").ToInt32());
        Assert.Equal(176,Marshal.SizeOf(type));
    }
}
