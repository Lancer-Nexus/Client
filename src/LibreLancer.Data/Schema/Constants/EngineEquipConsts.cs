using LibreLancer.Data.Ini;

namespace LibreLancer.Data.Schema.Constants;

[ParsedSection]
public partial class EngineEquipConsts
{
    [Entry("CRUISE_DISRUPT_TIME")]
    public float CruiseDisruptTime = 5;
    [Entry("MAX_DELTA_FX_THROTTLE")]
    public float MaxDeltaFxThrottle = 0.25f;
    [Entry("THROTTLE_STEADY_TIME")]
    public float ThrottleSteadyTime = 0.5f;
    [Entry("THROTTLE_ATTEN_MOD_RANGE")]
    public float ThrottleAttenModRange = 8;
    [Entry("DELTA_THROTTLE_ATTEN_MOD_CHANGING")]
    public float DeltaThrottleAttenModChanging = 8;
    [Entry("DELTA_THROTTLE_ATTEN_MOD_STEADY")]
    public float DeltaThrottleAttenModSteady = 1;
    [Entry("CRUISE_STEADY_TIME")]
    public float CruiseSteadyTime = 2;
    [Entry("DELTA_CRUISE_ATTEN_MOD_STEADY")]
    public float DeltaCruiseAttenModSteady = -1;
    [Entry("CRUISE_ATTEN_MOD_RANGE")]
    public float CruiseAttenModRange = 8;
    [Entry("MAX_ENGINE_FX_THROTTLE")]
    public string? MaxEngineFxThrottle; //Unknown, valid key.
    [Entry("CRUISE_DRAG")]
    public float CruiseDrag = 1; // -128 to 128 (?)
    [Entry("CRUISE_ACCEL_TIME")]
    public float CruiseAccelTime = 5;      // Needs confirmation: Should be 5
    [Entry("CRUISING_SPEED")]
    public float CruisingSpeed = 300;
}
