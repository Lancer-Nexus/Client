using System.IO;
using System.Text;
using LibreLancer;
using LibreLancer.Data.Ini;
using Xunit;

namespace LibreLancer.Tests;

public class RendererSettingsValidationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SoftParticleToggleSurvivesCopyApplyAndReload(bool enabled)
    {
        var source = new GameSettings { RenderSoftParticles = enabled };
        var copy = source.MakeCopy();
        Assert.Equal(enabled, copy.RenderSoftParticles);

        var applied = new GameSettings { RenderSoftParticles = !enabled };
        applied.Apply(copy);
        Assert.Equal(enabled, applied.RenderSoftParticles);

        using var writer = new StringWriter();
        applied.Write(writer);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(writer.ToString()));
        Assert.True(GameSettings.TryParse(Assert.Single(IniFile.ParseFile("settings.ini", stream)), out var reloaded));
        Assert.Equal(enabled, reloaded!.RenderSoftParticles);
    }

    [Theory]
    [InlineData(0.05f)]
    [InlineData(2f)]
    [InlineData(20f)]
    public void SoftParticleDistanceKeepsSupportedValues(float value)
    {
        Assert.Equal(value, GameSettings.NormalizeSoftParticleDistance(value));
    }

    [Theory]
    [InlineData(-1f)]
    [InlineData(0f)]
    [InlineData(20.01f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    public void SoftParticleDistanceFallsBackForUnsupportedValues(float value)
    {
        Assert.Equal(2f, GameSettings.NormalizeSoftParticleDistance(value));
    }
}
