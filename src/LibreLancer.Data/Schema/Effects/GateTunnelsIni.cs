// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System.Collections.Generic;
using System.Linq;
using LibreLancer.Data.Ini;
using LibreLancer.Data.IO;

namespace LibreLancer.Data.Schema.Effects;

[ParsedIni]
public partial class GateTunnelsIni
{
    [Section("gate_tunnel")]
    [Section("layer", Type = typeof(GateTunnelLayer), Child = true)]
    public List<GateTunnel> Tunnels = [];

    public void Load(string path, FileSystem vfs, IniStringPool? stringPool = null) => ParseIni(path, vfs, stringPool);

    public GateTunnel? GetGateTunnel(string? nickname) =>
        nickname == null ? null : Tunnels.FirstOrDefault(x =>
            x.Nickname.Equals(nickname, System.StringComparison.OrdinalIgnoreCase));
}
