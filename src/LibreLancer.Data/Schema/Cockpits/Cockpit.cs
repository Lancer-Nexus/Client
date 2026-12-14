using System.Numerics;
using LibreLancer.Data.Ini;

namespace LibreLancer.Data.Schema.Cockpits;

[ParsedSection]
public partial class Cockpit
{
    [Entry("mesh")]
    public string Mesh = "";
    [Entry("int_brightness")]
    public float IntBrightness;
    [Entry("head_turn")]
    public Vector2 HeadTurn;
}
