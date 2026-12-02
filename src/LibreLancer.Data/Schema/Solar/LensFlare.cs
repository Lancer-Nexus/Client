// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.Collections.Generic;
using LibreLancer.Data.Ini;

namespace LibreLancer.Data.Schema.Solar;

[ParsedSection]
public partial class LensFlare
{
    [Entry("nickname", Required = true)]
    public string Nickname = null!;
    [Entry("shape")]
    public string? Shape;
    [Entry("min_radius")]
    public int MinRadius;
    [Entry("max_radius")]
    public int MaxRadius;

    public List<Bead> Beads = [];

    [EntryHandler("bead", MinComponents = 6, Multiline = true)]
    private void HandleBead(Entry e) => Beads.Add(new Bead(e));
}

public struct Bead
{
    // Retail FUN_0050f850 uses these as position along the sun-to-screen-center
    // vector, radius multiplier, RGB, and alpha multiplier respectively.
    public float Position;
    public float RadiusScale;
    public float Red;
    public float Green;
    public float Blue;
    public float Alpha;

    public Bead(Entry e)
    {
        Position = e[0].ToSingle();
        RadiusScale = e[1].ToSingle();
        Red = e[2].ToSingle();
        Green = e[3].ToSingle();
        Blue = e[4].ToSingle();
        Alpha = e[5].ToSingle();
    }
}
