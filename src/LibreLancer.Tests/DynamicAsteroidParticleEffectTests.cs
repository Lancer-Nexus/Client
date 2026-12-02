using LibreLancer.Data.Ini;
using LibreLancer.Data.Schema.Solar;
using Xunit;

namespace LibreLancer.Tests;

public class DynamicAsteroidParticleEffectTests
{
    [Theory]
    [InlineData("gf_blsmallasteroid")]
    [InlineData("gf_dynamiclavaast")]
    public void ParsesDynamicAsteroidParticleEffect(string nickname)
    {
        var section = new Section("DynamicAsteroid");
        Add(section, "nickname", "test_dynamic_asteroid");
        Add(section, "particle_effect", nickname);

        Assert.True(DynamicAsteroid.TryParse(section, out var asteroid));
        Assert.Equal(nickname, asteroid!.ParticleEffect);
    }

    [Fact]
    public void ParticleEffectRemainsOptional()
    {
        var section = new Section("DynamicAsteroid");
        Add(section, "nickname", "test_dynamic_asteroid");

        Assert.True(DynamicAsteroid.TryParse(section, out var asteroid));
        Assert.Null(asteroid!.ParticleEffect);
    }

    private static void Add(Section section, string key, string value)
    {
        var entry = new Entry(section, key);
        entry.Add(value);
        section.Add(entry);
    }
}
