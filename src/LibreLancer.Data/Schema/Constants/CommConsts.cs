using LibreLancer.Data.Ini;

namespace LibreLancer.Data.Schema.Constants;

[ParsedSection]
public partial class CommConsts
{
    [Entry("COMM_PLAYER_FAR_DIST")]
    public float CommPlayerFarDist = 6000;
    [Entry("COMM_PLAYER_FAR_DIST_ATTEN")]
    public float CommPlayerFarDistAtten = 0;
    [Entry("CHATTER_MAX_DIST")]
    public float ChatterMaxDist = 3500;
    [Entry("CHATTER_MAX_DIST_ATTEN")]
    public float ChatterMaxDistAtten = -16;
    [Entry("COMM_CONFLICT_PRIORITY_CUTOFF")]
    public int CommConflictPriorityCutoff = -3;
    [Entry("WALLA_MAX_DIST")]
    public float WallaMaxDist = 3500;
    [Entry("WALLA_MAX_DIST_ATTEN")]
    public float WallaMaxDistAtten = -24;
    [Entry("WALLA_START_ATTEN")]
    public float WallaStartAtten = 8;
    [Entry("WALLA_PRIORITY_CUTOFF")]
    public int WallaPriorityCutoff = -3;
}
