using LibreLancer.Data.Ini;

namespace LibreLancer.Data.Schema.Constants;

[ParsedSection]
public partial class ThrusterEquipConsts
{
    // Unknown default values
    [Entry("OUTSIDE_CONE_ATTENUATION")]
    public float OutsideConeAttenuation;
    [Entry("OUTSIDE_CONE_ANGLE")]
    public float OutsideConeAngle;
    [Entry("INSIDE_CONE_ANGLE")]
    public float InsideConeAngle;
    [Entry("MIN_VOLUME_FORCE")]
    public float MinVolumeForce;
    [Entry("MAX_VOLUME_FORCE")]
    public float MaxVolumeForce;
    // Known default values
    [Entry("EXTERIOR_SOUND_NAME")]
    public string ExteriorSoundName = "exterior_thruster_sound";
    [Entry("INTERIOR_SOUND_NAME")]
    public string InteriorSoundName = "interior_thruster_sound";
}
