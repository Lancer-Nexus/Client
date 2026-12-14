using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using LibreLancer.Data.Ini;
using LibreLancer.Data.Schema;
using Xunit;

namespace LibreLancer.Tests;

public class SurfaceMapProfileTests
{
    [Theory]
    [InlineData(SurfaceMapProfile.Original, 0)]
    [InlineData(SurfaceMapProfile.Minimal, 1)]
    [InlineData(SurfaceMapProfile.Standard, 3)]
    [InlineData(SurfaceMapProfile.Full, 4)]
    public void ChoosesCanonicalIniSet(SurfaceMapProfile profile, int count)
    {
        var paths = new[] { @"DATA\fx\SurfaceMaps.ini", "fx/SURFACEMAPSSHIPS.INI", "fx/SurfaceMapsSolar.ini", "fx/SurfaceMapsBases.ini" };
        Assert.Equal(count, paths.Count(path => SurfaceMapsIni.IncludesPath(path, profile)));
    }

    [Fact]
    public void ExplicitCustomIniIsSharedByEnabledProfiles()
    {
        Assert.False(SurfaceMapsIni.IncludesPath("fx/custom.ini", SurfaceMapProfile.Original));
        foreach (var profile in new[] { SurfaceMapProfile.Minimal, SurfaceMapProfile.Standard, SurfaceMapProfile.Full })
            Assert.True(SurfaceMapsIni.IncludesPath("fx/custom.ini", profile));
        Assert.Throws<ArgumentOutOfRangeException>(() => SurfaceMapsIni.IncludesPath("fx/custom.ini", (SurfaceMapProfile)99));
    }

    [Theory]
    [InlineData("minimal", SurfaceMapProfile.Minimal)]
    [InlineData("STANDARD", SurfaceMapProfile.Standard)]
    [InlineData("Full", SurfaceMapProfile.Full)]
    [InlineData("original", SurfaceMapProfile.Original)]
    [InlineData("garbage", SurfaceMapProfile.Original)]
    [InlineData("42", SurfaceMapProfile.Original)]
    [InlineData("3", SurfaceMapProfile.Original)]
    public void SettingsParseNamesAndFailToOriginal(string text, SurfaceMapProfile expected)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("[Settings]\nsurface_profile = " + text + "\n"));
        Assert.True(GameSettings.TryParse(Assert.Single(IniFile.ParseFile("settings.ini", stream)), out var settings));
        Assert.Equal(expected, settings!.SurfaceProfile);
    }

    [Fact]
    public void CopyApplyAndWritePreserveProfile()
    {
        Assert.Equal(SurfaceMapProfile.Original, new GameSettings().SurfaceProfile);
        var source = new GameSettings();
        source.SetSurfaceProfileIndex((int)SurfaceMapProfile.Standard);
        var copy = source.MakeCopy();
        Assert.Equal(source.SurfaceProfile, copy.SurfaceProfile);
        var target = new GameSettings(); target.Apply(copy);
        Assert.Equal(2, target.GetSurfaceProfileIndex());
        Assert.Throws<ArgumentOutOfRangeException>(() => target.SetSurfaceProfileIndex(4));
        using var writer = new StringWriter(); target.Write(writer);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(writer.ToString()));
        GameSettings.TryParse(Assert.Single(IniFile.ParseFile("settings.ini", stream)), out var roundTrip);
        Assert.Equal(SurfaceMapProfile.Standard, roundTrip!.SurfaceProfile);
    }
    [Theory]
    [InlineData(0f)]
    [InlineData(0.0015f)]
    [InlineData(0.02f)]
    public void ShadowBiasSurvivesCopyApplyAndReload(float bias)
    {
        var settings = new GameSettings { RenderShadowBias = bias };
        var copy = settings.MakeCopy();
        Assert.Equal(bias, copy.RenderShadowBias);
        var applied = new GameSettings { RenderShadowBias = 0.01f };
        applied.Apply(copy);
        Assert.Equal(bias, applied.RenderShadowBias);
        using var writer = new StringWriter();
        applied.Write(writer);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(writer.ToString()));
        Assert.True(GameSettings.TryParse(Assert.Single(IniFile.ParseFile("settings.ini", stream)), out var loaded));
        Assert.Equal(bias, loaded!.RenderShadowBias);
    }

    [Fact]
    public void FreelancerIniRendererOptionsApplyUnlessLocallyOverridden()
    {
        const string ini = "[LancerNexusRender]\nrender_hdr = true\nrender_bloom = true\nsurface_profile = full\nmaster_volume = 0.2\n";
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(ini));
        var section = Assert.Single(IniFile.ParseFile("freelancer.ini", stream));
        var settings = new GameSettings();

        settings.ApplyFreelancerRendererOptions(section, new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "render_bloom"
        });

        Assert.True(settings.RenderHdr);
        Assert.False(settings.RenderBloom);
        Assert.Equal(SurfaceMapProfile.Full, settings.SurfaceProfile);
        Assert.Equal(1f, settings.MasterVolume);
    }

    [Fact]
    public void FreelancerIniRendererOptionsCanBeAppliedWithoutLocalOverrides()
    {
        const string ini = "[LancerNexusRender]\nrender_shadows = true\nrender_shadow_bias = 0.01\n";
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(ini));
        var section = Assert.Single(IniFile.ParseFile("freelancer.ini", stream));
        var settings = new GameSettings();

        settings.ApplyFreelancerRendererOptions(section);

        Assert.True(settings.RenderShadows);
        Assert.Equal(0.01f, settings.RenderShadowBias);
    }

    [Fact]
    public void FreelancerIniRendererOptionsApplyEveryRendererEntry()
    {
        var defaults = new GameSettings();
        var ini = new StringBuilder("[LancerNexusRender]\n");
        var rendererFields = typeof(GameSettings).GetFields(BindingFlags.Instance | BindingFlags.Public)
            .SelectMany(field => field.GetCustomAttributes<EntryAttribute>()
                .Where(attribute => IsRendererOption(attribute.Name))
                .Select(attribute => (attribute.Name, Field: field)))
            .ToArray();

        foreach (var (name, field) in rendererFields)
        {
            var value = field.FieldType == typeof(bool)
                ? (!(bool)field.GetValue(defaults)!).ToString().ToLowerInvariant()
                : field.FieldType == typeof(int)
                    ? ((int)field.GetValue(defaults)! == 32 ? 8 : (int)field.GetValue(defaults)! + 1).ToString()
                    : field.FieldType == typeof(float)
                        ? ((float)field.GetValue(defaults)! + 0.25f).ToString(System.Globalization.CultureInfo.InvariantCulture)
                        : "always";
            ini.Append(name).Append(" = ").Append(value).Append('\n');
        }

        ini.Append("surface_profile = full\n");
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(ini.ToString()));
        var section = Assert.Single(IniFile.ParseFile("freelancer.ini", stream));
        Assert.True(GameSettings.TryParse(section, out var expected));
        var actual = new GameSettings();

        actual.ApplyFreelancerRendererOptions(section);

        foreach (var (_, field) in rendererFields)
            Assert.Equal(field.GetValue(expected), field.GetValue(actual));
        Assert.Equal(expected!.SurfaceProfile, actual.SurfaceProfile);
    }

    private static bool IsRendererOption(string name) =>
        name.StartsWith("render_", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("surface_", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("pbr_", StringComparison.OrdinalIgnoreCase) ||
        name is "anisotropy" or "antialias" or "lod_multiplier" or "per_pixel_lighting" or
            "dynamic_lighting" or "dynamic_light_budget" or "transient_effect_light_budget" or
                "space_dust_detail";


    [Theory]
    [InlineData(0f)]
    [InlineData(0.75f)]
    [InlineData(1f)]
    [InlineData(2.5f)]
    [InlineData(0.0004f)]
    public void SpaceDustDetailSurvivesCopyApplyAndReload(float detail)
    {
        var settings = new GameSettings { SpaceDustDetail = detail };
        var copy = settings.MakeCopy();
        Assert.Equal(detail, copy.SpaceDustDetail);
        var applied = new GameSettings { SpaceDustDetail = 0.25f };
        applied.Apply(copy);
        Assert.Equal(detail, applied.SpaceDustDetail);
        using var writer = new StringWriter();
        applied.Write(writer);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(writer.ToString()));
        Assert.True(GameSettings.TryParse(Assert.Single(IniFile.ParseFile("settings.ini", stream)), out var loaded));
        Assert.Equal(detail, loaded!.SpaceDustDetail);
    }

    [Theory]
    [InlineData(0f, 30f)]
    [InlineData(0.5f, 55f)]
    [InlineData(1f, 80f)]
    [InlineData(2f, 80f)]
    public void SpaceDustSystemDetailMatchesRetailInterpolation(float detail, float expectedCount)
    {
        Assert.Equal(expectedCount, GameSettings.GetSpaceDustSystemParticleCount(detail));
    }

    [Theory]
    [InlineData(-1f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void SpaceDustDetailRejectsNegativeAndNonFinite(float detail)
    {
        Assert.Equal(1f, GameSettings.NormalizeSpaceDustDetail(detail));
    }

    [Fact]
    public void FreelancerIniLoadsGlobalRendererOptionsWithLocalOverrides()
    {
        var directory = Path.Combine(Path.GetTempPath(), "lancer-render-options-" + Guid.NewGuid().ToString("N"));
        var exeDirectory = Path.Combine(directory, "EXE");
        Directory.CreateDirectory(exeDirectory);
        try
        {
            File.WriteAllText(Path.Combine(exeDirectory, "Freelancer.ini"),
                "[Freelancer]\ndata path = ..\\DATA\\\n\n" +
                "[LancerNexusRender]\nrender_hdr = true\nrender_bloom = true\n");
            var vfs = LibreLancer.Data.IO.FileSystem.FromPath(directory);
            var config = new GameConfig();
            config.ExplicitSettings.Add("render_bloom");

            config.ApplyFreelancerRendererOptions(vfs);

            Assert.True(config.Settings.RenderHdr);
            Assert.False(config.Settings.RenderBloom);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SurfaceNormalMapToggleSurvivesCopyApplyAndReload(bool enabled)
    {
        var settings = new GameSettings { SurfaceNormalMapsEnabled = enabled };
        var copy = settings.MakeCopy();
        Assert.Equal(enabled, copy.SurfaceNormalMapsEnabled);
        var applied = new GameSettings { SurfaceNormalMapsEnabled = !enabled };
        applied.Apply(copy);
        Assert.Equal(enabled, applied.SurfaceNormalMapsEnabled);
        using var writer = new StringWriter();
        applied.Write(writer);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(writer.ToString()));
        Assert.True(GameSettings.TryParse(Assert.Single(IniFile.ParseFile("settings.ini", stream)), out var loaded));
        Assert.Equal(enabled, loaded!.SurfaceNormalMapsEnabled);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SunAmbientToggleSurvivesCopyApplyAndReload(bool enabled)
    {
        var settings = new GameSettings { RenderSunAmbient = enabled };
        var copy = settings.MakeCopy();
        Assert.Equal(enabled, copy.RenderSunAmbient);
        var applied = new GameSettings { RenderSunAmbient = !enabled };
        applied.Apply(copy);
        Assert.Equal(enabled, applied.RenderSunAmbient);
        using var writer = new StringWriter();
        applied.Write(writer);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(writer.ToString()));
        Assert.True(GameSettings.TryParse(Assert.Single(IniFile.ParseFile("settings.ini", stream)), out var loaded));
        Assert.Equal(enabled, loaded!.RenderSunAmbient);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DisplayVSyncPreferenceSurvivesCopyApplyAndReload(bool enabled)
    {
        var settings = new GameSettings { VSync = enabled };
        var copy = settings.MakeCopy();
        Assert.Equal(enabled, copy.VSync);
        var applied = new GameSettings { VSync = !enabled };
        applied.Apply(copy);
        Assert.Equal(enabled, applied.VSync);
        using var writer = new StringWriter();
        applied.Write(writer);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(writer.ToString()));
        Assert.True(GameSettings.TryParse(Assert.Single(IniFile.ParseFile("settings.ini", stream)), out var loaded));
        Assert.Equal(enabled, loaded!.VSync);
    }

}

