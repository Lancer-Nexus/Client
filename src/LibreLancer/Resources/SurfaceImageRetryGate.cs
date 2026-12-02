using System.Threading;

namespace LibreLancer.Resources;

/// <summary>Per-channel retry gate for asynchronous supplemental texture reads.</summary>
internal sealed class SurfaceImageRetryGate
{
    private int state;
    private long retryAfter;

    public bool TryBegin(long now)
    {
        if (now < Volatile.Read(ref retryAfter)) return false;
        return Interlocked.CompareExchange(ref state, 1, 0) == 0;
    }

    public void RetryAfter(long timestamp)
    {
        Volatile.Write(ref retryAfter, timestamp);
        Volatile.Write(ref state, 0);
    }

    public void Loaded() => Volatile.Write(ref state, 2);
    public void Failed() => Volatile.Write(ref state, 3);

    public void RetryFromResidentCache() => Interlocked.CompareExchange(ref state, 0, 2);
}
