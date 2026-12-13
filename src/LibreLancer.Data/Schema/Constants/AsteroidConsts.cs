using LibreLancer.Data.Ini;

namespace LibreLancer.Data.Schema.Constants;

[ParsedSection]
public partial class AsteroidConsts
{
    [Entry("MAX_ASTEROID_LOOT_DAMAGE")]
    public float MaxAsteroidLootDamage = 20000;
    [Entry("MAX_LOOT_PER_ASTEROID")]
    public int MaxLootPerAsteroid = 3;
}
