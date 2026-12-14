using LibreLancer.Data.Ini;

namespace LibreLancer.Data.Schema.Constants;

[ParsedSection]
public partial class ShieldEquipConsts
{
    [Entry("HULL_DAMAGE_FACTOR")]
    public float HullDamageFactor = 8;
}
