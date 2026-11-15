using LibreLancer.Graphics;
using LibreLancer.Render;
using Xunit;

namespace LibreLancer.Tests;

public class GpuPassProfileTests
{
    [Fact]
    public void MissingTimerQueryIsIgnored()
    {
        Assert.False(GpuPassProfile.TryGetQueryResult(null, out var nanoseconds, out var frameNumber));
        Assert.Equal(0UL, nanoseconds);
        Assert.Equal(0L, frameNumber);
    }

    [Fact]
    public void TimerQueryResultIsForwarded()
    {
        var query = new FakeGpuTimerQuery(12_500_000, 42);

        Assert.True(GpuPassProfile.TryGetQueryResult(query, out var nanoseconds, out var frameNumber));
        Assert.Equal(12_500_000UL, nanoseconds);
        Assert.Equal(42L, frameNumber);
    }

    private sealed class FakeGpuTimerQuery(ulong elapsed, long submittedFrame) : IGpuTimerQuery
    {
        public bool Begin(long frameNumber) => false;
        public void End() { }
        public bool TryGetResult(out ulong nanoseconds, out long frameNumber)
        {
            nanoseconds = elapsed;
            frameNumber = submittedFrame;
            return true;
        }
        public void Dispose() { }
    }

    [Fact]
    public void SampleAgeAdvancesWithRenderedFrameSequence()
    {
        GpuPassProfile.Clear();
        try
        {
            GpuPassProfile.SetSample(0, 2.5, 10, 10);
            Assert.Equal(0, GpuPassProfile.GetSample(0)!.Value.AgeFrames);

            GpuPassProfile.UpdateAges(11);
            Assert.Equal(1, GpuPassProfile.GetSample(0)!.Value.AgeFrames);

            GpuPassProfile.UpdateAges(14);
            Assert.Equal(4, GpuPassProfile.GetSample(0)!.Value.AgeFrames);
        }
        finally
        {
            GpuPassProfile.Clear();
        }
    }
}
