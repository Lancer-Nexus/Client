using LibreLancer.Interface;
using LibreLancer.Net.Protocol;
using LancerNexus.Protocol;
using Xunit;

namespace LibreLancer.Tests;

public sealed class ChatSourceTests
{
    [Fact]
    public void ChannelFilterSettingsRoundTripAndKeepPartyVisibleByDefault()
    {
        var source = new ChatSource();
        Assert.Equal("World|Region|Guild|Alliance|Party|Whisper", source.ExportEnabledChannels());

        source.ConfigureEnabledChannels("World,Party,unknown");
        Assert.True(source.IsChannelEnabled(1));
        Assert.False(source.IsChannelEnabled(2));
        Assert.True(source.IsChannelEnabled(5));
        Assert.False(source.IsChannelEnabled(6));
    }

    [Theory]
    [InlineData(ChatChannelKindV1.World, "Region|Guild|Alliance|Party|Whisper")]
    [InlineData(ChatChannelKindV1.Region, "World|Guild|Alliance|Party|Whisper")]
    [InlineData(ChatChannelKindV1.Guild, "World|Region|Alliance|Party|Whisper")]
    [InlineData(ChatChannelKindV1.Alliance, "World|Region|Guild|Party|Whisper")]
    [InlineData(ChatChannelKindV1.Party, "World|Region|Guild|Alliance|Whisper")]
    [InlineData(ChatChannelKindV1.Whisper, "World|Region|Guild|Alliance|Party")]
    public void FilterToggleEmitsPersistableSettingAndInvalidSettingFallsBack(
        ChatChannelKindV1 channel, string expectedWithoutChannel)
    {
        var source = new ChatSource();
        string? changed = null;
        source.ChannelFiltersChanged += value => changed = value;

        Assert.False(source.ToggleChannel((int)channel));
        Assert.Equal(expectedWithoutChannel, changed);
        Assert.True(source.ToggleChannel((int)channel));
        Assert.Equal("World|Region|Guild|Alliance|Party|Whisper", changed);

        source.ConfigureEnabledChannels("not-a-channel");
        Assert.Equal("World|Region|Guild|Alliance|Party|Whisper", source.ExportEnabledChannels());
    }

    [Theory]
    [InlineData(ChatChannelKindV1.World)]
    [InlineData(ChatChannelKindV1.Region)]
    [InlineData(ChatChannelKindV1.Guild)]
    [InlineData(ChatChannelKindV1.Alliance)]
    [InlineData(ChatChannelKindV1.Party)]
    [InlineData(ChatChannelKindV1.Whisper)]
    public void VisibleMessagesApplyEveryChannelFilterAndPreserveUnchannelledNotices(
        ChatChannelKindV1 enabledChannel)
    {
        var source = new ChatSource();
        var message = new BinaryChatMessage { Segments = [new() { Contents = "message" }] };
        foreach (var channel in new[]
                 {
                     ChatChannelKindV1.World, ChatChannelKindV1.Region, ChatChannelKindV1.Guild,
                     ChatChannelKindV1.Alliance, ChatChannelKindV1.Party, ChatChannelKindV1.Whisper
                 })
            source.Append(null, message, LibreLancer.Color4.White, "test", channel);
        source.Append(null, message, LibreLancer.Color4.White, "test");

        source.ConfigureEnabledChannels(enabledChannel.ToString());

        var visible = source.GetVisibleMessages();
        Assert.Equal(2, visible.Length);
        Assert.Contains(visible, item => item.Channel == enabledChannel);
        Assert.Contains(visible, item => item.Channel is null);
        Assert.DoesNotContain(visible, item => item.Channel is not null && item.Channel != enabledChannel);
    }

    [Fact]
    public void RecentMessagesSkipExpiredEntriesBeforeApplyingTheLimit()
    {
        var source = new ChatSource();
        var message = new BinaryChatMessage { Segments = [new() { Contents = "message" }] };
        source.Append(null, message, LibreLancer.Color4.White, "test", ChatChannelKindV1.World);
        source.Append(null, message, LibreLancer.Color4.White, "test", ChatChannelKindV1.World);
        source.Append(null, message, LibreLancer.Color4.White, "test", ChatChannelKindV1.World);
        var all = source.GetVisibleMessages();
        all[1].TimeAlive = 0;
        all[2].TimeAlive = 0;

        var recent = source.GetRecentMessages(2);

        Assert.Single(recent);
        Assert.Same(all[0], recent[0]);
    }

    [Fact]
    public void ChannelColorsLoadFromAndExportToIniFriendlyRgbaValues()
    {
        var source = new ChatSource();
        source.ConfigureChannelColors("World=FF0000FF|Party=00FF0080|invalid=not-hex");

        var world = source.GetChannelColor(LancerNexus.Protocol.ChatChannelKindV1.World);
        Assert.Equal(1f, world.R);
        Assert.Equal(0f, world.G);
        Assert.Equal(0f, world.B);
        Assert.Equal(1f, world.A);
        var party = source.GetChannelColor(LancerNexus.Protocol.ChatChannelKindV1.Party);
        Assert.Equal(0f, party.R);
        Assert.Equal(1f, party.G);
        Assert.Equal(0f, party.B);
        Assert.Equal(128 / 255f, party.A);
        Assert.Contains("World=FF0000FF", source.ExportChannelColors());
        Assert.Contains("Party=00FF0080", source.ExportChannelColors());
    }

    [Fact]
    public void ChannelColorChangeRaisesPersistableSettingAndRejectsMalformedValues()
    {
        var source = new ChatSource();
        string? changed = null;
        source.ChannelColorsChanged += value => changed = value;

        Assert.False(source.SetChannelColor(LancerNexus.Protocol.ChatChannelKindV1.Guild, "#FF0000"));
        Assert.True(source.SetChannelColor(LancerNexus.Protocol.ChatChannelKindV1.Guild, "12345678"));
        Assert.Contains("Guild=12345678", changed);
        var color = source.GetChannelColor(LancerNexus.Protocol.ChatChannelKindV1.Guild);
        Assert.Equal(0x12 / 255f, color.R);
        Assert.Equal(0x34 / 255f, color.G);
        Assert.Equal(0x56 / 255f, color.B);
        Assert.Equal(0x78 / 255f, color.A);
    }

    [Fact]
    public void GatewayChatHighlightsExactCaseInsensitiveCharacterMentions()
    {
        var source = new ChatSource();
        source.AppendGatewayMessage("[WORLD] Beta: hi @pIlOtAlPhA, but not @PilotAlpha2", LibreLancer.Color4.White,
            "test", ChatChannelKindV1.World, "PilotAlpha", new LibreLancer.Color4(1f, 0.8f, 0.2f, 1f));

        var nodes = Assert.IsType<ChatSource.DisplayMessage>(Assert.Single(source.GetVisibleMessages()));
        var text = Assert.IsType<LibreLancer.Graphics.Text.RichTextTextNode>(nodes.Nodes[0]);
        var mention = Assert.IsType<LibreLancer.Graphics.Text.RichTextTextNode>(nodes.Nodes[1]);
        var suffix = Assert.IsType<LibreLancer.Graphics.Text.RichTextTextNode>(nodes.Nodes[2]);
        Assert.Equal("[WORLD] Beta: hi ", text.Contents);
        Assert.Equal("@pIlOtAlPhA", mention.Contents);
        Assert.True(mention.Bold);
        Assert.True(mention.Underline);
        Assert.True(mention.Background.Enabled);
        Assert.Equal(", but not @PilotAlpha2", suffix.Contents);
    }

    [Fact]
    public void MentionHighlightColorLoadsExportsAndRaisesPersistableChange()
    {
        var source = new ChatSource();
        source.ConfigureMentionHighlightColor("12345678");
        Assert.Equal("12345678", source.ExportMentionHighlightColor());
        string? changed = null;
        source.MentionHighlightColorChanged += value => changed = value;

        Assert.False(source.SetMentionHighlightColor("#ffffff"));
        Assert.True(source.SetMentionHighlightColor("A1B2C3D4"));

        Assert.Equal("A1B2C3D4", changed);
        Assert.Equal("A1B2C3D4", source.ExportMentionHighlightColor());
    }
}
