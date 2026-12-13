using LibreLancer.Data.Ini;
using LibreLancer.Data.IO;

namespace LibreLancer.Data.Schema.Cockpits;

[ParsedIni]
public partial class CockpitIni
{
    [Section("Cockpit")]
    public Cockpit? Cockpit;

    [Section("CockpitCamera")]
    public CockpitCamera? CockpitCamera;

    [Section("TurretCamera")]
    public TurretCamera? TurretCamera;

    public CockpitIni(string path, FileSystem vfs)
    {
        ParseIni(path, vfs);
    }
}
