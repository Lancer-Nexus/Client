using System;
using System.IO;
using Xunit;

namespace LibreLancer.Tests;

public sealed class GameConfigChatPreferencesTests
{
    [Fact]
    public void ChatFiltersAndColorsPersistInLibrelancerIni()
    {
        var directory = Path.Combine(Path.GetTempPath(), "librelancer-chat-config-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "librelancer.ini");
            var config = GameConfig.Create(loadFile: false, filePath: () => path);
            config.ChatEnabledChannels = "World|Party";
            config.ChatChannelColors = "World=102030FF|Party=AABBCCDD";
            config.ChatMentionHighlightColor = "12345678";
            config.Save();

            var reloaded = GameConfig.Create(filePath: () => path);
            Assert.Equal("World|Party", reloaded.ChatEnabledChannels);
            Assert.Equal("World=102030FF|Party=AABBCCDD", reloaded.ChatChannelColors);
            Assert.Equal("12345678", reloaded.ChatMentionHighlightColor);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
