// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System.Collections.Generic;
using System.Linq;
using LibreLancer.Data.Ini;
using LibreLancer.Data.IO;

namespace LibreLancer.Data.Schema.Effects;

[ParsedIni]
public partial class JumpEffectsIni
{
    [Section("jumpgateeffect")] public List<JumpGateEffect> JumpGateEffects = [];
    [Section("jumpshipeffect")] public List<JumpShipEffect> JumpShipEffects = [];

    public void Load(string path, FileSystem vfs, IniStringPool? stringPool = null) => ParseIni(path, vfs, stringPool);

    public JumpGateEffect? GetJumpGateEffect(string? nickname) =>
        nickname == null ? null : JumpGateEffects.FirstOrDefault(x =>
            x.Nickname.Equals(nickname, System.StringComparison.OrdinalIgnoreCase));
}
