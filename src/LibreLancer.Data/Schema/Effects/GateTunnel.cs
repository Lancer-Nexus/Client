// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System.Collections.Generic;
using System.Numerics;
using LibreLancer.Data.Ini;

namespace LibreLancer.Data.Schema.Effects;

[ParsedSection]
public partial class GateTunnel
{
    [Entry("nickname", Required = true)] public string Nickname = null!;
    [Entry("write_depth_buffer")] public int WriteDepthBuffer;
    [Entry("num_spline_control_points")] public int SplineControlPoints;
    [Entry("x_range")] public float XRange;
    [Entry("y_range")] public float YRange;
    [Entry("z_range")] public float ZRange;
    [Entry("min_radius")] public float MinRadius;
    [Entry("max_radius")] public float MaxRadius;
    [Entry("far_radius_factor")] public float FarRadiusFactor;
    [Entry("min_speed")] public float MinSpeed;
    [Entry("max_speed")] public float MaxSpeed;
    [Entry("time_to_max_speed")] public float TimeToMaxSpeed;
    [Entry("fade_distance")] public float FadeDistance;
    [Entry("near_alpha")] public float NearAlpha;
    [Entry("far_alpha")] public float FarAlpha;
    [Entry("num_t_steps")] public int TSteps;
    [Entry("num_s_steps")] public int SSteps;
    [Entry("min_rotation")] public float MinRotation;
    [Entry("max_rotation")] public float MaxRotation;
    [Entry("min_rgb")] public Vector3 MinRgb;
    [Entry("max_rgb")] public Vector3 MaxRgb;
    [Section("layer", Child = true)] public List<GateTunnelLayer> Layers = [];
}

[ParsedSection]
public partial class GateTunnelLayer
{
    [Entry("texture")] public string? Texture;
    [Entry("color")] public Vector3 Color;
    [Entry("near_alpha_factor")] public float NearAlphaFactor;
    [Entry("far_alpha_factor")] public float FarAlphaFactor;
    [Entry("radius_factor")] public float RadiusFactor;
    [Entry("u_offset")] public float UOffset;
    [Entry("v_offset")] public float VOffset;
    [Entry("du")] public float DU;
    [Entry("dv")] public float DV;
    [Entry("v_scale")] public float VScale;
}
