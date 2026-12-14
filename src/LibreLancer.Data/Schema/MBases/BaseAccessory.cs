// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using LibreLancer.Data.Ini;

namespace LibreLancer.Data.Schema.MBases;

[ParsedSection]
public partial class BaseAccessory
{
    [Entry("nickname", Required = true)]
    public string Nickname = null!;
    [Entry("mesh")]
    public string? Mesh;
    [Entry("hardpoint")]
    public string? Hardpoint;
    [Entry("body_hardpoint")]
    public string? BodyHardpoint;
}