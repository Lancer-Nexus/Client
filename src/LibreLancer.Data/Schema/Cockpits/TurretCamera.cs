using System.Numerics;
using LibreLancer.Data.Ini;

namespace LibreLancer.Data.Schema.Cockpits;

[ParsedSection]
public partial class TurretCamera
{
    [Entry("tether")] public Vector3 Tether;
    [Entry("yaw_rotate_speed")]
    public float YawRotateSpeed;
    [Entry("pitch_rotate_speed")]
    public float PitchRotateSpeed;
    [Entry("accel_speed")]
    public float AccelSpeed;
}
