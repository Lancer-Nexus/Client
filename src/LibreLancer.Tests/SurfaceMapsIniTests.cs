using System;
using System.IO;
using System.Text;
using LibreLancer.Data.Ini;
using LibreLancer.Data.IO;
using LibreLancer.Data.Schema;
using Nexus.Assets;
using Xunit;

namespace LibreLancer.Tests;

public class SurfaceMapsIniTests
{
    private static SurfaceMapsIni Parse(string text)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text));
        var maps = new SurfaceMapsIni();
        maps.AddSections(IniFile.ParseFile("surface.ini", stream), "DATA/");
        return maps;
    }

    [Fact]
    public void ParsesAllSectionsAndResolvesNamesCaseInsensitively()
    {
        var maps = Parse("""
            [NormalMap]
            texture = Hull.tga
            library = SHIPS
            map = nm_hull
            strength = 6
            uv = 1
            pbr_uv = 0
            roughness_map = rt_hull
            roughness = 0.8
            metallic = 0
            [Texture]
            name = ships
            file = fx/ships.txm
            [CubeMap]
            nickname = sky
            file = fx/sky.mat
            kind = nebula
            strength = 0.35
            prefiltered = true
            irradiance_file = fx/sky_irradiance.mat
            """);
        Assert.True(maps.TryResolveNormalMap("HULL.TGA", out var binding));
        Assert.Equal("DATA/fx/ships.txm", binding!.Library.File);
        Assert.Equal(6, binding.Map.Strength);
        Assert.Equal(1, binding.Map.UvChannel);
        Assert.Equal(0, binding.Map.PbrUvChannel);
        Assert.Equal(0.8f, binding.Map.Roughness);
        Assert.Equal(0, binding.Map.Metallic);
        Assert.Equal(0.35f, maps.CubeMaps["SKY"].Strength);
        Assert.True(maps.TryResolveCubeMap("sky", out var cubeMap));
        Assert.Equal("DATA/fx/sky.mat", cubeMap!.File);
        Assert.Equal("nebula", cubeMap.Kind);
        Assert.True(cubeMap.Prefiltered);
        Assert.Equal("DATA/fx/sky_irradiance.mat", cubeMap.IrradianceFile);
        Assert.Empty(maps.Diagnostics);
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("2")]
    [InlineData("NaN")]
    public void RejectsInvalidNormalMapUvChannel(string value)
    {
        var maps = Parse($"[NormalMap]\ntexture = hull\nlibrary = ships\nmap = nm\nuv = {value}\n");
        Assert.Empty(maps.NormalMaps);
        Assert.NotEmpty(maps.Diagnostics);
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("2")]
    [InlineData("NaN")]
    public void RejectsInvalidPbrMapUvChannel(string value)
    {
        var maps = Parse($"[NormalMap]\ntexture = hull\nlibrary = ships\nmap = nm\npbr_uv = {value}\n");
        Assert.Empty(maps.NormalMaps);
        Assert.NotEmpty(maps.Diagnostics);
    }

    [Theory]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("-1")]
    [InlineData("17")]
    [InlineData("1e50")]
    public void RejectsNonFiniteOrOutOfRangeNormalStrength(string value)
    {
        var maps = Parse($"[NormalMap]\ntexture = hull\nlibrary = ships\nmap = nm\nstrength = {value}\n");
        Assert.Empty(maps.NormalMaps);
        Assert.NotEmpty(maps.Diagnostics);
    }

    [Fact]
    public void DefaultsPreserveAbsentPbrFactorsAndLastMappingWins()
    {
        var maps = Parse("[NormalMap]\ntexture = Hull\nlibrary = ships\nmap = old\n[NormalMap]\ntexture = HULL\nlibrary = ships\nmap = new\n");
        var map = Assert.Single(maps.NormalMaps).Value;
        Assert.Equal("new", map.Map);
        Assert.Equal(1, map.Strength);
        Assert.Equal(0, map.UvChannel);
        Assert.Null(map.PbrUvChannel);
        Assert.Null(map.Roughness);
        Assert.Null(map.Metallic);
        Assert.False(maps.TryResolveNormalMap("hull", out _));
        Assert.NotEmpty(maps.Diagnostics);
    }

    [Theory]
    [InlineData("../outside.txm")]
    [InlineData("/outside.txm")]
    [InlineData("C:/outside.txm")]
    [InlineData("fx/./outside.txm")]
    public void RejectsNonRelativeLibraryPaths(string path)
    {
        var maps = Parse($"[Texture]\nname = ships\nfile = {path}\n");
        Assert.Empty(maps.Libraries);
    }

    [Fact]
    public void DuplicateKeysAndMultipleValuesSkipOnlyTheirSection()
    {
        var maps = Parse("[Texture]\nname = ships\nfile = first\nfile = second\n[NormalMap]\ntexture = hull, other\nlibrary = ships\nmap = nm\n[CubeMap]\nnickname = sky\nfile = fx/sky.mat\n");
        Assert.Empty(maps.Libraries);
        Assert.Empty(maps.NormalMaps);
        Assert.Single(maps.CubeMaps);
    }

    [Theory]
    [InlineData("roughness", "1.01")]
    [InlineData("metallic", "NaN")]
    [InlineData("metallic", "-0.1")]
    public void InvalidPbrFactorsSkipMapping(string key, string value)
    {
        var maps = Parse($"[NormalMap]\ntexture = hull\nlibrary = ships\nmap = nm\n{key} = {value}\n");
        Assert.Empty(maps.NormalMaps);
        Assert.NotEmpty(maps.Diagnostics);
    }

    [Fact]
    public void CubeRangeAndUnknownKeysHaveExplicitDiagnostics()
    {
        var maps = Parse("[CubeMap]\nnickname = bad\nfile = fx/sky.mat\nstrength = 1.01\n[Texture]\nname = good\nfile = fx/good.txm\nfuture_hint = supported_later\n[FutureSection]\nkey = ignored\n");
        Assert.Empty(maps.CubeMaps);
        Assert.False(maps.TryResolveCubeMap("bad", out _));
        Assert.Single(maps.Libraries);
        Assert.Equal(3, maps.Diagnostics.Count);
    }

    [Theory]
    [InlineData("yes")]
    [InlineData("2")]
    public void RejectsInvalidCubePrefilterMetadata(string value)
    {
        var maps = Parse($"[CubeMap]\nnickname = sky\nfile = fx/sky.mat\nprefiltered = {value}\n");
        Assert.Empty(maps.CubeMaps);
        Assert.NotEmpty(maps.Diagnostics);
    }

    [Fact]
    public void LegacyCubeMetadataDefaultsToUnprefiltered()
    {
        var maps = Parse("[CubeMap]\nnickname = sky\nfile = fx/sky.mat\n");
        Assert.False(Assert.Single(maps.CubeMaps).Value.Prefiltered);
        Assert.Empty(maps.Diagnostics);
    }

    [Theory]
    [InlineData("../outside.mat")]
    [InlineData("/outside.mat")]
    [InlineData("fx/../outside.mat")]
    public void RejectsNonRelativeIrradiancePaths(string path)
    {
        var maps = Parse($"[CubeMap]\nnickname = sky\nfile = fx/sky.mat\nirradiance_file = {path}\n");
        Assert.Empty(maps.CubeMaps);
        Assert.NotEmpty(maps.Diagnostics);
    }

    [Fact]
    public void ReadsConfiguredListFromNapWithoutOpeningTextureLibraries()
    {
        var temporary = Path.Combine(Path.GetTempPath(), "surface-ini-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(temporary, "source", "fx"));
        try
        {
            var source = Path.Combine(temporary, "source");
            File.WriteAllText(Path.Combine(source, "librelancer.ini"), "[Freelancer]\ndata path = DATA\n[Data]\nsurface_maps = fx/SurfaceMaps.ini\n");
            File.WriteAllText(Path.Combine(source, "fx", "SurfaceMaps.ini"), "[Texture]\nname = ships\nfile = fx/ships.txm\n[NormalMap]\ntexture = hull\nlibrary = ships\nmap = nm\n");
            File.WriteAllText(Path.Combine(source, "fx", "ships.txm"), "Not a UTF: metadata loading must not parse this");
            var archivePath = Path.Combine(temporary, "surface.nap");
            NapWriter.PackDirectory(source, archivePath);
            var provider = new NexusPackageFileProvider([new NexusPackageMount("surface", NapArchive.Open(archivePath), 100, 1, [])]);
            var fs = new FileSystem(provider);
            var config = new FreelancerIni(fs);
            Assert.Single(config.SurfaceMapPaths);
            var maps = new SurfaceMapsIni();
            maps.Load(config.SurfaceMapPaths, fs, config.DataPath);
            Assert.True(maps.TryResolveNormalMap("HULL", out var binding));
            Assert.EndsWith("fx/ships.txm", binding!.Library.File);
            Assert.Empty(maps.Diagnostics);
        }
        finally { Directory.Delete(temporary, recursive: true); }
    }
}
