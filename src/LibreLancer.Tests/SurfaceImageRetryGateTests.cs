using System.Threading.Tasks;
using LibreLancer.Resources;
using Xunit;

namespace LibreLancer.Tests;

public sealed class SurfaceImageRetryGateTests
{
    [Fact]
    public void RetryBackoffIsIndependentPerChannel()
    {
        var roughness = new SurfaceImageRetryGate();
        var metallic = new SurfaceImageRetryGate();

        Assert.True(roughness.TryBegin(100));
        roughness.RetryAfter(1100);

        Assert.False(roughness.TryBegin(500));
        Assert.True(metallic.TryBegin(500));
        Assert.True(roughness.TryBegin(1100));
    }

    [Fact]
    public void OnlyOneWorkerCanStartAnAttempt()
    {
        var gate = new SurfaceImageRetryGate();
        var starts = 0;
        Parallel.For(0, 64, _ =>
        {
            if (gate.TryBegin(0))
                System.Threading.Interlocked.Increment(ref starts);
        });

        Assert.Equal(1, starts);
    }

    [Fact]
    public void ResidentCacheCanReopenCompletedLoad()
    {
        var gate = new SurfaceImageRetryGate();
        Assert.True(gate.TryBegin(0));
        gate.Loaded();
        gate.RetryFromResidentCache();
        Assert.True(gate.TryBegin(1));
    }

    [Fact]
    public void FailedLoadDoesNotRestart()
    {
        var gate = new SurfaceImageRetryGate();
        Assert.True(gate.TryBegin(0));
        gate.Failed();
        Assert.False(gate.TryBegin(long.MaxValue));
    }
}
