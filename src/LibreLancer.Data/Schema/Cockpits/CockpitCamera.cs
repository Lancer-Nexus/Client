using LibreLancer.Data.Ini;

namespace LibreLancer.Data.Schema.Cockpits;

[ParsedSection]
public partial class CockpitCamera
{
    [Entry("znear")]
    public float ZNear;
}
