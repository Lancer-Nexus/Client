using LibreLancer.Data.Ini;
using LibreLancer.Data.IO;

namespace LibreLancer.Data.Schema.Constants;

[ParsedIni]
public partial class ConstantsIni
{
    [Section("Constants")]
    public FLConstants Constants = new();
    [Section("CommConsts")]
    public CommConsts CommConsts = new();
    [Section("EngineEquipConsts")]
    public EngineEquipConsts EngineEquipConsts = new();
    [Section("PhySysConsts")]
    public PhySysConsts PhySysConsts = new();
    [Section("ShieldEquipConsts")]
    public ShieldEquipConsts ShieldEquipConsts = new();
    [Section("AsteroidConsts")]
    public AsteroidConsts AsteroidConsts = new();
    [Section("ThrusterEquipConsts")]
    public ThrusterEquipConsts ThrusterEquipConsts = new();

    public void AddIni(string path, FileSystem vfs, IniStringPool? stringPool = null)
    {
        ParseIni(path, vfs, stringPool);
    }
}
