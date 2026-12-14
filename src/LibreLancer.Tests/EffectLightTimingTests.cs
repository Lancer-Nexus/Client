using System.Numerics;
using LibreLancer.Data.Ini;
using LibreLancer.Data.GameData;
using LibreLancer.Data.Schema.Effects;
using LibreLancer.Data.Schema;
using LibreLancer.Render;
using Xunit;

namespace LibreLancer.Tests;

public class EffectLightTimingTests
{
    [Fact]
    public void EffectTimeScaleDefaultsToOneAndParsesExplicitValue()
    {
        static Section MakeEffect(float? scale)
        {
            var section = new Section("Effect");
            var nickname = new Entry(section, "nickname");
            nickname.Add("explosion_test");
            section.Add(nickname);
            if (scale.HasValue)
            {
                var entry = new Entry(section, "lgt_time_scale");
                entry.Add(scale.Value);
                section.Add(entry);
            }
            return section;
        }

        Assert.True(Effect.TryParse(MakeEffect(null), out var defaults));
        Assert.Equal(1f, defaults!.LgtTimeScale);
        Assert.True(Effect.TryParse(MakeEffect(2.5f), out var parsed));
        Assert.Equal(2.5f, parsed!.LgtTimeScale);
    }

    [Fact]
    public void ScaledLightAnimationUsesElapsedTimeTimesScale()
    {
        var animation = new LightAnim("test",
        [
            new LightAnimFrame(0, Vector3.Zero, 0),
            new LightAnimFrame(1, Vector3.One, 1)
        ]);

        var sample = animation.Sample(0.25f, 2f);

        Assert.Equal(0.5f, sample.Time);
        Assert.Equal(0.5f, sample.Intensity);
        Assert.Equal(new Vector3(0.5f), sample.Color);
    }

    [Fact]
    public void NonPositiveOrNonFiniteTimeScaleFallsBackToNormalSpeed()
    {
        Assert.Equal(0.5f, LightAnim.ScalePlaybackTime(0.5f, 0));
        Assert.Equal(0.5f, LightAnim.ScalePlaybackTime(0.5f, float.NaN));
        Assert.Equal(0f, LightAnim.ScalePlaybackTime(-1, 1));
    }

    [Fact]
    public void TimeScaleChangesTransientLightPlaybackLifetime()
    {
        var animation = new LightAnim("test", [new LightAnimFrame(1, Vector3.One, 1)]);

        Assert.False(animation.IsPlaybackComplete(0.49f, 2f));
        Assert.True(animation.IsPlaybackComplete(0.5f, 2f));
        Assert.False(animation.IsPlaybackComplete(0.5f, 1f));
    }

    [Fact]
    public void PersistentEffectLightUsesCurvePositionAndConfiguredRadius()
    {
        var animation = new LightAnim("fire",
        [
            new LightAnimFrame(0, new Vector3(1, 0.5f, 0.25f), 0.2f),
            new LightAnimFrame(1, new Vector3(1, 0.5f, 0.25f), 0.8f)
        ]);
        var position = new Vector3(12, 34, 56);

        var light = ParticleEffectRenderer.CreateEffectLight(animation, 0.25f,
            2f, 75f, position);

        Assert.Equal(position, light.Position);
        Assert.Equal(75f, light.Range);
        Assert.Equal(new Color3f(0.5f, 0.25f, 0.125f), light.Color);
    }

    [Fact]
    public void PersistentEffectLightRepeatsCurveAtScaledDuration()
    {
        var animation = new LightAnim("fire",
        [
            new LightAnimFrame(0, new Vector3(1, 0.5f, 0.25f), 0.2f),
            new LightAnimFrame(1, new Vector3(1, 0.5f, 0.25f), 0.8f)
        ]);

        var light = ParticleEffectRenderer.CreateEffectLight(animation, 0.625f,
            2f, 75f, Vector3.Zero);

        var expectedSample = animation.Sample(0.25f);
        Assert.Equal(new Color3f(expectedSample.Color) * expectedSample.Intensity, light.Color);
    }

    [Fact]
    public void ProjectileTravelEffectLightUsesProjectileAgePositionAndLightGroup()
    {
        var animation = new LightAnim("projectile",
        [
            new LightAnimFrame(0, Vector3.One, 0.2f),
            new LightAnimFrame(1, Vector3.One, 0.8f)
        ]);
        var effect = new ResolvedFx
        {
            LibraryFiles = [],
            DynamicLightAnimation = animation,
            LightRadius = 70,
            LightTimeScale = 2
        };
        var light = new DynamicLight();
        var position = new Vector3(10, 20, 30);

        Assert.True(ProjectileRenderer.TryUpdateTravelEffectLight(light, effect,
            0.25f, position, 4));

        Assert.True(light.Active);
        Assert.Equal(4, light.LightGroup);
        Assert.Equal(position, light.Light.Position);
        Assert.Equal(70, light.Light.Range);
        Assert.Equal(new Color3f(0.5f, 0.5f, 0.5f), light.Light.Color);
    }

    [Fact]
    public void ProjectileTravelEffectWithoutValidLightDoesNotRemainActive()
    {
        var light = new DynamicLight { Active = true };
        var effect = new ResolvedFx
        {
            LibraryFiles = [],
            DynamicLightAnimation = new LightAnim("projectile", [new LightAnimFrame(0, Vector3.One, 1)]),
            LightRadius = 0
        };

        Assert.False(ProjectileRenderer.TryUpdateTravelEffectLight(light, effect,
            0, Vector3.Zero, 0));
        Assert.False(light.Active);
    }
}
