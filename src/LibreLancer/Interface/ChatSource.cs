using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using LibreLancer.Graphics.Text;
using LibreLancer.Infocards;
using LibreLancer.Net.Protocol;
using LancerNexus.Protocol;
using WattleScript.Interpreter;

namespace LibreLancer.Interface
{
    [WattleScriptUserData]
    public class ChatSource
    {
        internal CircularBuffer<DisplayMessage> Messages = new(1000);
        public class DisplayMessage
        {
            public required List<RichTextNode> Nodes;
            public float TimeAlive = 20;
            public ChatChannelKindV1? Channel;
        }

        [WattleScriptHidden]
        public int Version = 0;
        private readonly HashSet<ChatChannelKindV1> enabledChannels = new()
        {
            ChatChannelKindV1.World, ChatChannelKindV1.Region, ChatChannelKindV1.Guild,
            ChatChannelKindV1.Alliance, ChatChannelKindV1.Party, ChatChannelKindV1.Whisper
        };
        private readonly Dictionary<ChatChannelKindV1, Color4> channelColors = new();
        private readonly object channelLock = new();
        private Color4 mentionHighlightColor = new(1f, 0.835f, 0.29f, 1f);

        [WattleScriptHidden]
        public event Action<string>? ChannelFiltersChanged;
        [WattleScriptHidden]
        public event Action<string>? ChannelColorsChanged;
        [WattleScriptHidden]
        public event Action<string>? MentionHighlightColorChanged;

        [WattleScriptHidden]
        public void ConfigureEnabledChannels(string? value)
        {
            var names = (value ?? string.Empty).Split(['|', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var explicitlyDisabled = names.Length == 1 && names[0].Equals("None", StringComparison.OrdinalIgnoreCase);
            var parsed = names
                .Select(name => Enum.TryParse<ChatChannelKindV1>(name, true, out var channel) && Enum.IsDefined(channel)
                    ? (ChatChannelKindV1?)channel : null)
                .Where(channel => channel.HasValue).Select(channel => channel!.Value).ToHashSet();
            lock (channelLock)
            {
                enabledChannels.Clear();
                if (parsed.Count == 0 && !explicitlyDisabled)
                    parsed = [ChatChannelKindV1.World, ChatChannelKindV1.Region, ChatChannelKindV1.Guild,
                        ChatChannelKindV1.Alliance, ChatChannelKindV1.Party, ChatChannelKindV1.Whisper];
                foreach (var channel in parsed) enabledChannels.Add(channel);
                Version++;
            }
        }

        [WattleScriptHidden]
        public string ExportEnabledChannels()
        {
            lock (channelLock)
                return enabledChannels.Count == 0
                    ? "None"
                    : string.Join('|', enabledChannels.OrderBy(channel => (byte)channel));
        }

        [WattleScriptHidden]
        public void ConfigureChannelColors(string? value)
        {
            var defaults = new Dictionary<ChatChannelKindV1, Color4>
            {
                [ChatChannelKindV1.World] = Color4.White,
                [ChatChannelKindV1.Region] = Color4.CornflowerBlue,
                [ChatChannelKindV1.Guild] = Color4.LightGreen,
                [ChatChannelKindV1.Alliance] = Color4.Gold,
                [ChatChannelKindV1.Party] = Color4.MediumPurple,
                [ChatChannelKindV1.Whisper] = Color4.LightPink
            };
            foreach (var entry in (value ?? string.Empty).Split(['|', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var separator = entry.IndexOf('=');
                if (separator <= 0 || separator == entry.Length - 1 ||
                    !Enum.TryParse<ChatChannelKindV1>(entry[..separator], true, out var channel) ||
                    !Enum.IsDefined(channel) || !uint.TryParse(entry[(separator + 1)..], NumberStyles.HexNumber,
                        CultureInfo.InvariantCulture, out var rgba)) continue;
                defaults[channel] = new Color4((byte)(rgba >> 24), (byte)(rgba >> 16), (byte)(rgba >> 8), (byte)rgba);
            }
            lock (channelLock)
            {
                channelColors.Clear();
                foreach (var (channel, color) in defaults) channelColors[channel] = color;
            }
        }

        [WattleScriptHidden]
        public Color4 GetChannelColor(ChatChannelKindV1 channel)
        {
            lock (channelLock) return channelColors.TryGetValue(channel, out var color) ? color : Color4.White;
        }

        [WattleScriptHidden]
        public void ConfigureMentionHighlightColor(string? value)
        {
            if (TryParseRgba(value, out var color))
                lock (channelLock) mentionHighlightColor = color;
        }

        [WattleScriptHidden]
        public Color4 GetMentionHighlightColor()
        {
            lock (channelLock) return mentionHighlightColor;
        }

        [WattleScriptHidden]
        public string ExportMentionHighlightColor()
        {
            lock (channelLock) return ToRgba(mentionHighlightColor);
        }

        [WattleScriptHidden]
        public bool SetMentionHighlightColor(string rgbaHex)
        {
            if (!TryParseRgba(rgbaHex, out var color)) return false;
            string setting;
            lock (channelLock)
            {
                mentionHighlightColor = color;
                setting = ToRgba(color);
            }
            MentionHighlightColorChanged?.Invoke(setting);
            return true;
        }

        private static bool TryParseRgba(string? value, out Color4 color)
        {
            color = default;
            if (value is not { Length: 8 } ||
                !uint.TryParse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgba))
                return false;
            color = new Color4((byte)(rgba >> 24), (byte)(rgba >> 16), (byte)(rgba >> 8), (byte)rgba);
            return true;
        }

        private static string ToRgba(Color4 color) =>
            ((byte)(color.R * 255)).ToString("X2", CultureInfo.InvariantCulture) +
            ((byte)(color.G * 255)).ToString("X2", CultureInfo.InvariantCulture) +
            ((byte)(color.B * 255)).ToString("X2", CultureInfo.InvariantCulture) +
            ((byte)(color.A * 255)).ToString("X2", CultureInfo.InvariantCulture);

        [WattleScriptHidden]
        public bool SetChannelColor(ChatChannelKindV1 channel, string rgbaHex)
        {
            if (!Enum.IsDefined(channel) || rgbaHex is not { Length: 8 } ||
                !uint.TryParse(rgbaHex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgba))
                return false;
            string setting;
            lock (channelLock)
            {
                channelColors[channel] = new Color4((byte)(rgba >> 24), (byte)(rgba >> 16),
                    (byte)(rgba >> 8), (byte)rgba);
                setting = string.Join('|', channelColors.OrderBy(pair => (byte)pair.Key).Select(pair =>
                    pair.Key + "=" + ((byte)(pair.Value.R * 255)).ToString("X2", CultureInfo.InvariantCulture) +
                    ((byte)(pair.Value.G * 255)).ToString("X2", CultureInfo.InvariantCulture) +
                    ((byte)(pair.Value.B * 255)).ToString("X2", CultureInfo.InvariantCulture) +
                    ((byte)(pair.Value.A * 255)).ToString("X2", CultureInfo.InvariantCulture)));
            }
            ChannelColorsChanged?.Invoke(setting);
            return true;
        }

        [WattleScriptHidden]
        public string ExportChannelColors()
        {
            lock (channelLock)
                return string.Join('|', channelColors.OrderBy(pair => (byte)pair.Key).Select(pair =>
                    pair.Key + "=" + ((byte)(pair.Value.R * 255)).ToString("X2", CultureInfo.InvariantCulture) +
                    ((byte)(pair.Value.G * 255)).ToString("X2", CultureInfo.InvariantCulture) +
                    ((byte)(pair.Value.B * 255)).ToString("X2", CultureInfo.InvariantCulture) +
                    ((byte)(pair.Value.A * 255)).ToString("X2", CultureInfo.InvariantCulture)));
        }

        public bool IsChannelEnabled(int channel)
        {
            if (channel < 0 || channel > byte.MaxValue || !Enum.IsDefined((ChatChannelKindV1)channel)) return false;
            lock (channelLock) return enabledChannels.Contains((ChatChannelKindV1)channel);
        }

        private RichTextNode Convert(BinaryChatSegment msg, string fontName, Color4 defaultColor)
        {
            var size = msg.Size switch
            {
                ChatMessageSize.XLarge => 42,
                ChatMessageSize.Large => 32,
                ChatMessageSize.Regular => 26,
                ChatMessageSize.Small => 18,
                _ => 26
            };
            return new RichTextTextNode()
            {
                Bold = msg.Bold ?? false,
                Italic = msg.Italic ?? false,
                Underline = msg.Underline ?? false,
                Color = msg.Color.Enabled ? msg.Color.Color : defaultColor,
                Shadow = new OptionalColor(Color4.Black),
                Contents = msg.Contents,
                FontSize = size,
                FontName = fontName
            };
        }
        public void Append(BinaryChatMessage? source, BinaryChatMessage msg, Color4 color, string font,
            ChatChannelKindV1? channel = null)
        {
            var nodes = new List<RichTextNode>();
            if (source != null)
            {
                nodes.AddRange(source.Segments.Select(n => Convert(n, font, color)));
            }

            nodes.AddRange(msg.Segments.Select(n => Convert(n, font, color)));
            lock (Messages)
            {
                Messages.Enqueue(new DisplayMessage() { Nodes = nodes, Channel = channel });
                Version++;
            }
        }

        [WattleScriptHidden]
        public void AppendGatewayMessage(string text, Color4 color, string font, ChatChannelKindV1 channel,
            string? characterName, Color4 highlightColor)
        {
            var nodes = new List<RichTextNode>();
            var marker = string.IsNullOrWhiteSpace(characterName) ? "" : "@" + characterName.Trim();
            var offset = 0;
            var searchOffset = 0;
            while (marker.Length > 1)
            {
                var match = text.IndexOf(marker, searchOffset, StringComparison.OrdinalIgnoreCase);
                if (match < 0) break;
                var end = match + marker.Length;
                if ((match > 0 && IsMentionNameCharacter(text[match - 1])) ||
                    (end < text.Length && IsMentionNameCharacter(text[end])))
                {
                    searchOffset = match + 1;
                    continue;
                }
                if (match > offset) nodes.Add(CreateTextNode(text[offset..match], font, color));
                nodes.Add(new RichTextTextNode
                {
                    Contents = text[match..end],
                    FontName = font,
                    FontSize = 26,
                    Color = Color4.Black,
                    Shadow = new OptionalColor(Color4.Black),
                    Background = new OptionalColor(highlightColor),
                    Bold = true,
                    Underline = true
                });
                offset = end;
                searchOffset = end;
            }
            if (offset < text.Length || nodes.Count == 0)
                nodes.Add(CreateTextNode(text[offset..], font, color));
            lock (Messages)
            {
                Messages.Enqueue(new DisplayMessage { Nodes = nodes, Channel = channel });
                Version++;
            }
        }

        private static bool IsMentionNameCharacter(char value) =>
            char.IsLetterOrDigit(value) || value is '_' or '-';

        private static RichTextTextNode CreateTextNode(string text, string font, Color4 color) => new()
        {
            Contents = text,
            FontName = font,
            FontSize = 26,
            Color = color,
            Shadow = new OptionalColor(Color4.Black)
        };

        public bool ToggleChannel(int channel)
        {
            if (channel < 0 || channel > byte.MaxValue || !Enum.IsDefined((ChatChannelKindV1)channel)) return false;
            var parsed = (ChatChannelKindV1)channel;
            bool enabled;
            string setting;
            lock (channelLock)
            {
                if (!enabledChannels.Add(parsed)) enabledChannels.Remove(parsed);
                Version++;
                enabled = enabledChannels.Contains(parsed);
                setting = enabledChannels.Count == 0
                    ? "None"
                    : string.Join('|', enabledChannels.OrderBy(item => (byte)item));
            }
            ChannelFiltersChanged?.Invoke(setting);
            return enabled;
        }

        public DisplayMessage[] GetVisibleMessages()
            => GetVisibleMessages(int.MaxValue);

        [WattleScriptHidden]
        public DisplayMessage[] GetRecentMessages(int maxCount)
        {
            if (maxCount <= 0) return [];
            lock (channelLock)
            lock (Messages)
            {
                var visible = new List<DisplayMessage>();
                for (var index = Messages.Count - 1; index >= 0; index--)
                {
                    var message = Messages[index];
                    if (message.TimeAlive <= 0 ||
                        (message.Channel is not null && !enabledChannels.Contains(message.Channel.Value))) continue;
                    visible.Add(message);
                    if (visible.Count >= maxCount) break;
                }
                visible.Reverse();
                return visible.ToArray();
            }
        }

        [WattleScriptHidden]
        public DisplayMessage[] GetVisibleMessages(int maxCount)
        {
            if (maxCount <= 0) return [];
            lock (channelLock)
            lock (Messages)
            {
                var visible = new List<DisplayMessage>();
                for (var index = Messages.Count - 1; index >= 0; index--)
                {
                    var message = Messages[index];
                    if (message.Channel is not null && !enabledChannels.Contains(message.Channel.Value)) continue;
                    visible.Add(message);
                    if (visible.Count >= maxCount) break;
                }
                visible.Reverse();
                return visible.ToArray();
            }
        }

        [WattleScriptHidden]
        public void AgeMessages(float delta)
        {
            lock (Messages)
            {
                for (var index = 0; index < Messages.Count; index++)
                    Messages[index].TimeAlive -= delta;
            }
        }
    }
}
