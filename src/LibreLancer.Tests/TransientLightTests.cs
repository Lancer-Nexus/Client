using System.Linq;
using System.Numerics;
using LibreLancer.Data.GameData;
using LibreLancer.Render;
using Xunit;

namespace LibreLancer.Tests;

public sealed class TransientLightTests
{
    [Fact]
    public void DirectPreviewLightingUsesPersistentSourcesWithoutFrameSetup()
    {
        var lighting = new SystemLighting();
        var source = CreateLight(1);
        lighting.Lights.Add(source);

        Assert.Same(lighting.Lights, lighting.FrameLights);
    }

    [Fact]
    public void FrameLightBudgetKeepsNearestLights()
    {
        var lighting = new SystemLighting();
        lighting.BeginFrame(Vector3.Zero);

        for (var i = 1; i <= lighting.MaxFrameLights; i++)
            Assert.True(lighting.AddFrameLight(CreateLight(i)));

        Assert.True(lighting.AddFrameLight(CreateLight(0.5f)));

        Assert.Equal(lighting.MaxFrameLights, lighting.FrameLights.Count);
        Assert.Contains(lighting.FrameLights, x => x.Light.Position.X == 0.5f);
        Assert.DoesNotContain(lighting.FrameLights, x => x.Light.Position.X == lighting.MaxFrameLights);
    }

    [Fact]
    public void FrameLightBudgetKeepsHigherAttenuatedContributionInsteadOfOnlyNearestLights()
    {
        var lighting = new SystemLighting();
        lighting.BeginFrame(Vector3.Zero);

        for (var i = 1; i <= lighting.MaxFrameLights; i++)
            Assert.True(lighting.AddFrameLight(CreateLight(i, attenuation: Vector3.One, range: 100)));

        Assert.True(lighting.AddFrameLight(CreateLight(9, intensity: 2, attenuation: Vector3.One, range: 100)));

        Assert.Equal(lighting.MaxFrameLights, lighting.FrameLights.Count);
        Assert.Contains(lighting.FrameLights, x => x.Light.Position.X == 9 && x.Light.Color.R == 2);
        Assert.DoesNotContain(lighting.FrameLights, x => x.Light.Position.X == lighting.MaxFrameLights);
    }

    [Fact]
    public void WeaponMuzzleLightCountTracksAcceptedLightsAfterPriorityEviction()
    {
        var lighting = new SystemLighting { MaxFrameLights = 1 };
        lighting.BeginFrame(Vector3.Zero);
        var muzzle = CreateLight(5);

        Assert.True(lighting.AddWeaponMuzzleLight(muzzle));
        Assert.Equal(1, lighting.FrameWeaponMuzzleLightCount);

        Assert.True(lighting.AddFrameLight(CreateLight(4, intensity: 2)));
        Assert.Equal(0, lighting.FrameWeaponMuzzleLightCount);
    }

    [Fact]
    public void WeaponMuzzleLightCountResetsAtFrameBoundary()
    {
        var lighting = new SystemLighting();
        lighting.BeginFrame(Vector3.Zero);
        Assert.True(lighting.AddWeaponMuzzleLight(CreateLight(1)));
        Assert.Equal(1, lighting.FrameWeaponMuzzleLightCount);

        lighting.BeginFrame(Vector3.Zero);

        Assert.Equal(0, lighting.FrameWeaponMuzzleLightCount);
    }

    [Fact]
    public void FrameLightBudgetRejectsHighIntensityCurveLightOutsideRange()
    {
        var lighting = new SystemLighting();
        lighting.BeginFrame(Vector3.Zero);

        for (var i = 1; i <= lighting.MaxFrameLights; i++)
            Assert.True(lighting.AddFrameLight(CreateLight(i, kind: LightKind.PointAttenCurve,
                attenuation: new Vector3(0, -1, 1), range: 100)));

        var outsideRange = CreateLight(101, intensity: 1000, kind: LightKind.PointAttenCurve,
            attenuation: new Vector3(0, -1, 1), range: 100);
        Assert.False(lighting.AddFrameLight(outsideRange));
        Assert.DoesNotContain(lighting.FrameLights, x => x.Light.Position.X == 101);
    }

    [Fact]
    public void DynamicLightingSettingDisablesFrameLights()
    {
        var lighting = new SystemLighting { DynamicLightsEnabled = false };
        lighting.BeginFrame(Vector3.Zero);

        Assert.False(lighting.AddFrameLight(CreateLight(1)));
        Assert.Empty(lighting.FrameLights);
    }

    [Fact]
    public void SunAmbientOffPreservesAuthoredAmbientExactly()
    {
        var lighting = new SystemLighting
        {
            Ambient = new Color4(0.2f, 0.3f, 0.4f, 1),
            SunAmbientEnabled = false
        };
        lighting.SunAmbientLights.Add(CreateSunAmbientLight(new Color3f(1, 0, 0)));

        var result = RenderHelpers.ApplyLights(lighting, 0, Vector3.Zero, 0, null,
            ldynamic: false);

        Assert.Equal(new Color3f(0.2f, 0.3f, 0.4f), result.Ambient);
    }

    [Theory]
    [InlineData(1f, 0f, 0f, 0.42741f, 0.24042f, 0.32056f)]
    [InlineData(0f, 1f, 0f, 0.10907f, 0.34539f, 0.21814f)]
    [InlineData(1f, 1f, 1f, 0.24627f, 0.29244f, 0.33862f)]
    public void SunAmbientBlendsLightColorAndPreservesLuminance(float sunR, float sunG, float sunB,
        float expectedR, float expectedG, float expectedB)
    {
        var lighting = new SystemLighting
        {
            Ambient = new Color4(0.2f, 0.3f, 0.4f, 1),
            SunAmbientEnabled = true
        };
        lighting.SunAmbientLights.Add(CreateSunAmbientLight(new Color3f(sunR, sunG, sunB)));

        var result = RenderHelpers.ApplyLights(lighting, 0, Vector3.Zero, 0, null,
            ldynamic: false);

        Assert.Equal(expectedR, result.Ambient.R, 5);
        Assert.Equal(expectedG, result.Ambient.G, 5);
        Assert.Equal(expectedB, result.Ambient.B, 5);
    }

    [Fact]
    public void SunAmbientAlsoTintsNebulaAmbientOverride()
    {
        var lighting = new SystemLighting
        {
            SunAmbientEnabled = true
        };
        lighting.SunAmbientLights.Add(CreateSunAmbientLight(new Color3f(0, 1, 0)));

        var result = RenderHelpers.ApplySunAmbient(lighting, 0, Vector3.Zero, 0,
            new Color3f(0.2f, 0.3f, 0.4f));

        Assert.True(result.G > 0.3f);
        Assert.True(result.R < 0.2f);
        Assert.True(result.B < 0.4f);
    }

    [Fact]
    public void SunAmbientKeepsNormalizedAmbientWithinRange()
    {
        var lighting = new SystemLighting
        {
            Ambient = new Color4(1f, 1f, 1f, 1f),
            SunAmbientEnabled = true
        };
        lighting.SunAmbientLights.Add(CreateSunAmbientLight(new Color3f(1, 0, 0)));

        var result = RenderHelpers.ApplyLights(lighting, 0, Vector3.Zero, 0, null,
            ldynamic: false);

        Assert.Equal(1f, result.Ambient.R, 5);
        Assert.Equal(0.75f, result.Ambient.G, 5);
        Assert.Equal(0.75f, result.Ambient.B, 5);
    }

    [Fact]
    public void SunAmbientUsesHdrHeadroomAndClampsLdrOutput()
    {
        static Color3f Evaluate(bool hdr)
        {
            var lighting = new SystemLighting
            {
                Ambient = new Color4(1.5f, 0.8f, 0.8f, 1),
                SunAmbientEnabled = true,
                SunAmbientHdr = hdr
            };
            lighting.SunAmbientLights.Add(CreateSunAmbientLight(new Color3f(1, 0, 0)));
            return RenderHelpers.ApplyLights(lighting, 0, Vector3.Zero, 0, null,
                ldynamic: false).Ambient;
        }

        var hdr = Evaluate(true);
        var ldr = Evaluate(false);

        Assert.True(hdr.R > 1f);
        Assert.InRange(ldr.R, 0f, 1f);
        Assert.InRange(ldr.G, 0f, 1f);
        Assert.InRange(ldr.B, 0f, 1f);
    }

    [Theory]
    [InlineData(1f, 0f, 0f, 0.462298f, 0.209474f, 0.283974f)]
    [InlineData(0f, 1f, 0f, 0.081838f, 0.334100f, 0.189163f)]
    [InlineData(1f, 1f, 1f, 0.278084f, 0.292826f, 0.313236f)]
    public void SunAmbientHdrBlendsAndPreservesLuminanceInLinearSpace(float sunR, float sunG, float sunB,
        float expectedR, float expectedG, float expectedB)
    {
        var lighting = new SystemLighting
        {
            Ambient = new Color4(0.2f, 0.3f, 0.4f, 1),
            SunAmbientEnabled = true,
            SunAmbientHdr = true
        };
        lighting.SunAmbientLights.Add(CreateSunAmbientLight(new Color3f(sunR, sunG, sunB)));

        var result = RenderHelpers.ApplyLights(lighting, 0, Vector3.Zero, 0, null,
            ldynamic: false);

        Assert.Equal(expectedR, result.Ambient.R, 5);
        Assert.Equal(expectedG, result.Ambient.G, 5);
        Assert.Equal(expectedB, result.Ambient.B, 5);
    }

    [Theory]
    [InlineData(true, 0f)]
    [InlineData(false, 0.25f)]
    public void SunAmbientHdrNoOpPreservesEncodedAmbient(bool hasLight, float strength)
    {
        var expected = new Color3f(0.2f, 0.3f, 0.4f);
        var lighting = new SystemLighting
        {
            Ambient = new Color4(expected.R, expected.G, expected.B, 1),
            SunAmbientEnabled = true,
            SunAmbientHdr = true,
            SunAmbientStrength = strength
        };
        if (hasLight)
            lighting.SunAmbientLights.Add(CreateSunAmbientLight(new Color3f(1, 0, 0)));

        var result = RenderHelpers.ApplyLights(lighting, 0, Vector3.Zero, 0, null,
            ldynamic: false);

        Assert.Equal(expected, result.Ambient);
    }

    [Fact]
    public void SunAmbientUsesLocalAttenuationAndIgnoresNonSystemLights()
    {
        var lighting = new SystemLighting
        {
            Ambient = new Color4(0.2f, 0.3f, 0.4f, 1),
            SunAmbientEnabled = true
        };
        lighting.SunAmbientLights.Add(CreateSunAmbientLight(new Color3f(1, 0, 0),
            LightKind.Point, Vector3.Zero, Vector3.UnitX, 10));
        lighting.SunAmbientLights.Add(CreateSunAmbientLight(new Color3f(0, 1, 0),
            LightKind.Point, new Vector3(20, 0, 0), Vector3.UnitX, 10));
        // Transient/scene lights stay in the regular list and must not tint system ambient.
        lighting.Lights.Add(CreateSunAmbientLight(new Color3f(0, 0, 1)));

        var result = RenderHelpers.ApplyLights(lighting, 0, Vector3.Zero, 0, null,
            ldynamic: false);

        Assert.Equal(0.42741f, result.Ambient.R, 5);
        Assert.Equal(0.24042f, result.Ambient.G, 5);
        Assert.Equal(0.32056f, result.Ambient.B, 5);
    }

    [Fact]
    public void ObjectLightingSelectsNearestEightMatchingLights()
    {
        var lighting = new SystemLighting();
        lighting.BeginFrame(Vector3.Zero);
        for (var i = 1; i <= 10; i++)
            lighting.AddFrameLight(CreateLight(i));

        var objectLighting = RenderHelpers.ApplyLights(lighting, 0, Vector3.Zero, 0, null).Lights;
        var selected = objectLighting.SourceEnabled;

        Assert.Equal((byte)1, objectLighting.HasCompactSourceLightSelection);
        Assert.Equal(8, objectLighting.SelectedSourceLightCount);
        for (var i = 0; i < 8; i++)
            Assert.True(selected[i]);
        Assert.False(selected[8]);
        Assert.False(selected[9]);

        for (var i = 0; i < objectLighting.SelectedSourceLightCount; i++)
        {
            var sourceIndex = (int)((objectLighting.SelectedSourceLightIndices >> (i * 8)) & 0xFF);
            Assert.True(selected[sourceIndex]);
        }
    }

    [Fact]
    public void ObjectLightingReservesOneShaderSlotForTheShadowLight()
    {
        var lighting = new SystemLighting();
        lighting.BeginFrame(Vector3.Zero);
        var shadowLight = CreateLight(1, intensity: 0.01f);
        lighting.AddFrameLight(shadowLight);
        for (var i = 1; i <= 8; i++)
            lighting.AddFrameLight(CreateLight(i + 1, intensity: i));

        RenderMaterial.ShadowLight = shadowLight;
        try
        {
            var selected = RenderHelpers.ApplyLights(lighting, 0, Vector3.Zero, 0, null).Lights;
            var sourceIndices = Enumerable.Range(0, selected.SelectedSourceLightCount)
                .Select(i => (int)((selected.SelectedSourceLightIndices >> (i * 8)) & 0xFF))
                .ToArray();

            Assert.Equal(8, selected.SelectedSourceLightCount);
            Assert.Contains(0, sourceIndices);
            Assert.DoesNotContain(8, sourceIndices);
            Assert.True(selected.SourceEnabled[0]);
            Assert.False(selected.SourceEnabled[8]);
        }
        finally
        {
            RenderMaterial.ShadowLight = null;
        }
    }

    [Fact]
    public void CompactShaderSelectionPreservesPriorityOrderForHighSourceIndices()
    {
        var lighting = new SystemLighting();
        for (var i = 0; i < 100; i++)
            lighting.Lights.Add(CreateLight(1, intensity: i + 1));
        lighting.BeginFrame(Vector3.Zero);

        var selected = RenderHelpers.ApplyLights(lighting, 0, Vector3.Zero, 0, null).Lights;

        Assert.Equal(8, selected.SelectedSourceLightCount);
        for (var i = 0; i < selected.SelectedSourceLightCount; i++)
        {
            var sourceIndex = (int)((selected.SelectedSourceLightIndices >> (i * 8)) & 0xFF);
            Assert.Equal(99 - i, sourceIndex);
            Assert.True(selected.SourceEnabled[sourceIndex]);
        }
    }

    [Fact]
    public void ObjectLightingPrioritizesLuminanceOverDistance()
    {
        var lighting = new SystemLighting();
        lighting.BeginFrame(Vector3.Zero);
        for (var i = 1; i <= 8; i++)
            lighting.AddFrameLight(CreateLight(i, 0.1f));
        lighting.AddFrameLight(CreateLight(9, 10f));

        var selected = RenderHelpers.ApplyLights(lighting, 0, Vector3.Zero, 0, null).Lights.SourceEnabled;

        Assert.True(selected[8]);
        Assert.False(selected[7]);
    }

    [Fact]
    public void ObjectLightingPrioritizesAttenuatedContribution()
    {
        var lighting = new SystemLighting();
        lighting.BeginFrame(Vector3.Zero);
        for (var i = 1; i <= 8; i++)
            lighting.AddFrameLight(CreateLight(i, 1, LightKind.Point, new Vector3(0, 0, 100)));
        lighting.AddFrameLight(CreateLight(9, 1, LightKind.Point, Vector3.UnitX));

        var selected = RenderHelpers.ApplyLights(lighting, 0, Vector3.Zero, 0, null).Lights.SourceEnabled;

        Assert.True(selected[8]);
        Assert.False(selected[7]);
    }

    [Fact]
    public void ObjectLightingPrioritizesCurveAttenuation()
    {
        var lighting = new SystemLighting();
        lighting.BeginFrame(Vector3.Zero);
        for (var i = 1; i <= 8; i++)
            lighting.AddFrameLight(CreateLight(i, 1, LightKind.PointAttenCurve, new Vector3(0, 0, 0.1f), 10));
        lighting.AddFrameLight(CreateLight(9, 1, LightKind.PointAttenCurve, new Vector3(0, 0, 0.5f), 10));

        var selected = RenderHelpers.ApplyLights(lighting, 0, Vector3.Zero, 0, null).Lights.SourceEnabled;

        Assert.True(selected[8]);
        Assert.False(selected[7]);
    }

    private static DynamicLight CreateLight(float distance, float intensity = 1,
        LightKind kind = LightKind.Point, Vector3? attenuation = null, float range = 100) => new()
    {
        Light = new RenderLight
        {
            Kind = kind,
            Position = new Vector3(distance, 0, 0),
            Range = range,
            Attenuation = attenuation ?? Vector3.One,
            Color = new Color3f(intensity, intensity, intensity)
        }
    };

    private static DynamicLight CreateSunAmbientLight(Color3f color,
        LightKind kind = LightKind.Directional, Vector3 position = default,
        Vector3? attenuation = null, float range = 100) => new()
    {
        Light = new RenderLight
        {
            Kind = kind,
            Position = position,
            Range = range,
            Attenuation = attenuation ?? Vector3.One,
            Color = color
        }
    };
}
