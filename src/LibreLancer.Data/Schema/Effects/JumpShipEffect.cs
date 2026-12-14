// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using LibreLancer.Data.Ini;

namespace LibreLancer.Data.Schema.Effects;

[ParsedSection]
public partial class JumpShipEffect
{
    [Entry("jump_out_effect")] public string? JumpOutEffect;
    [Entry("jump_in_effect")] public string? JumpInEffect;
}
