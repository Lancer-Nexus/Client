// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.Collections.Generic;
using System.Numerics;

namespace LibreLancer.Data.GameData.World;

public class AsteroidBand : IDataEquatable<AsteroidBand>
{
    public Zone? Zone;
    public int RenderParts;
    public string? Shape;
    public int Height;
    public Vector4 Fade;
    public Color4 ColorShift;
    public float TextureAspect;
    public float OffsetDistance;

    public AsteroidBand Clone(Dictionary<string, Zone>? newZones = null)
    {
        var o = (AsteroidBand) MemberwiseClone();
        if (Zone != null && newZones != null)
            o.Zone = newZones.GetValueOrDefault(Zone.Nickname);
        return o;
    }
    public bool DataEquals(AsteroidBand other) =>
        DataEquality.IdEquals(Zone?.Nickname, other.Zone?.Nickname) &&
        RenderParts == other.RenderParts &&
        string.Equals(Shape, other.Shape, StringComparison.OrdinalIgnoreCase) &&
        Height == other.Height &&
        Fade == other.Fade &&
        ColorShift == other.ColorShift &&
        // ReSharper disable CompareOfFloatsByEqualityOperator
        TextureAspect  == other.TextureAspect &&
        OffsetDistance == other.OffsetDistance;
}
