// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System.Numerics;
using LibreLancer.Data.Ini;

namespace LibreLancer.Data.Schema.Effects;

[ParsedSection]
public partial class JumpGateEffect
{
    [Entry("nickname", Required = true)] public string Nickname = null!;
    [Entry("glow_ring_effect")] public string[]? GlowRingEffects;
    [Entry("glow_ring_hp")] public string[]? GlowRingHardpoints;
    [Entry("glow_create_time")] public float[]? GlowCreateTimes;
    [Entry("jump_out_time")] public float JumpOutTime;
    [Entry("jump_out_tunnel_time")] public float JumpOutTunnelTime;
    [Entry("jump_in_tunnel_time")] public float JumpInTunnelTime;
    [Entry("jump_in_time")] public float JumpInTime;
    [Entry("kill_time_before_done")] public float KillTimeBeforeDone;
    [Entry("jump_tunnel_effect")] public string? JumpTunnelEffect;
    [Entry("jump_tunnel")] public string? JumpTunnel;
    [Entry("jump_ambient")] public Vector3 JumpAmbient;
    [Entry("jump_background_color")] public Vector3 JumpBackgroundColor;
}
