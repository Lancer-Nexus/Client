using LibreLancer.Media;
using Xunit;

namespace LibreLancer.Tests;

public sealed class AudioLoopQueueTargetTests
{
    [Fact]
    public void FasterPlaybackReservesEnoughInputForSameTimeWindow()
    {
        // 48 kHz stereo float: preserve 80 ms of input at both playback rates.
        Assert.Equal(30720, SDL3AudioDevice.CalculateLoopQueueTarget(48000, 1, 8));
        Assert.Equal(61440, SDL3AudioDevice.CalculateLoopQueueTarget(48000, 2, 8));
    }

    [Theory]
    [InlineData(0.001f, 16384)]
    [InlineData(16f, 262144)]
    public void QueueBudgetRemainsBounded(float pitch, int expected)
    {
        Assert.Equal(expected, SDL3AudioDevice.CalculateLoopQueueTarget(48000, pitch, 8));
    }
}
