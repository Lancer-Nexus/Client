using LibreLancer.Data.Ini;

namespace LibreLancer.Data;

[ParsedSection]
public partial class FLConstants
{
    [Entry("COLLISION_DAMAGE_FACTOR")]
    public float CollisionDamageFactor = 0.25f;
    [Entry("MUSIC_CROSS_FADE_DELAY")]
    public float MusicCrossFadeDelay = 30f;
    [Entry("MUZZLE_CONE_ANGLE")]
    public float MuzzleConeAngle = 90f;
    [Entry("PLAYER_COLLISION_GROUP_HIT_PTS_SCALE")]
    public float PlayerCollisionGroupHitPtsScale = 1;
    [Entry("PLAYER_ATTACHED_EQUIP_HIT_PTS_SCALE")]
    public float PlayerAttachedEquipHitPtsScale = 1;
    [Entry("MAX_PLAYER_AMMO")]
    public int MaxPlayerAmmo = 50;
    [Entry("FIRE_FAILED_DELAY")]
    public float FireFailedDelay = 1;
    [Entry("FIRE_FAILED_SOUND")]
    public string FireFailedSound = "fire_dry";
    [Entry("SND_CARGO_JETTISONED")]
    public string SndCargoJettisoned = "cargo_jettison";
    [Entry("JETTISONED_CARGO_VELOCITY")]
    public float JettisonedCargoVelocity = 10;
    [Entry("LOOT_UNSEEN_RADIUS")]
    public float LootUnseenRadius = 2500;
    [Entry("LOOT_UNSEEN_LIFE_TIME")]
    public float LootUnseenLifeTime = 60;
    [Entry("LOOT_OWNER_SAFE_TIME")]
    public float LootOwnerSafeTime = 1;
}
