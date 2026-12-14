using LibreLancer.Net.Protocol;
using Xunit;

namespace LibreLancer.Tests;

public sealed class CharacterSelectInfoTests
{
    [Fact]
    public void MissingGatewayPreviewValuesRenderAsEmptyCells()
    {
        var info = new CharacterSelectInfo();
        info.Characters.Add(new SelectableCharacter { Name = "Pilot", Rank = -1, Funds = -1 });

        Assert.Equal("", info.GetContentString(0, "rank"));
        Assert.Equal("", info.GetContentString(0, "funds"));
    }
}
