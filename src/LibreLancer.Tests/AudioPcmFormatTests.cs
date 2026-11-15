using System;
using LibreLancer.Media;
using Xunit;

namespace LibreLancer.Tests;

public sealed class AudioPcmFormatTests
{
    [Theory]
    [InlineData(1, 8, 0x1100)]
    [InlineData(1, 16, 0x1101)]
    [InlineData(2, 8, 0x1102)]
    [InlineData(2, 16, 0x1103)]
    public void ChannelCountAndSampleWidthSelectMatchingOpenAlFormat(int channels, int bits, int expected)
    {
        Assert.Equal(expected, ALUtils.GetFormat(channels, bits));
    }

    [Theory]
    [InlineData(3, 8)]
    [InlineData(3, 16)]
    [InlineData(2, 24)]
    public void UnsupportedPcmIsRejected(int channels, int bits)
    {
        Assert.Throws<NotSupportedException>(() => ALUtils.GetFormat(channels, bits));
    }
}
