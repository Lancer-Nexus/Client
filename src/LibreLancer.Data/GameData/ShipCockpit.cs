using LibreLancer.Data.Schema.Cockpits;

namespace LibreLancer.Data.GameData;

public class ShipCockpit(string source, ResolvedModel modelFile)
{
    public string Source = source;
    public ResolvedModel ModelFile = modelFile;
    public TurretCamera? TurretCamera;
}
