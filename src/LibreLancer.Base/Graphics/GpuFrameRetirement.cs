using System;
using System.Collections.Generic;
using System.Threading;

namespace LibreLancer.Graphics;

/// <summary>Render-thread releases scheduled only after all work in the current frame.</summary>
public sealed class GpuFrameRetirement
{
    private readonly int thread = Environment.CurrentManagedThreadId;
    private readonly Action<Action> schedule;
    private readonly Action complete;
    private readonly List<Action> waiting = new();
    private int submitted;
    private bool closing;
    public bool IsClosed { get; private set; }
    public int PendingCount => waiting.Count + submitted;
    public GpuFrameRetirement(Action<Action> schedule, Action complete)
    {
        this.schedule = schedule ?? throw new ArgumentNullException(nameof(schedule));
        this.complete = complete ?? throw new ArgumentNullException(nameof(complete));
    }
    private void CheckThread()
    {
        if (Environment.CurrentManagedThreadId != thread)
            throw new InvalidOperationException("GPU retirement requires the render thread");
    }
    public void Defer(Action release)
    {
        CheckThread();
        ObjectDisposedException.ThrowIf(IsClosed || closing, this);
        ArgumentNullException.ThrowIfNull(release);
        waiting.Add(release);
    }
    public void EndFrame()
    {
        CheckThread();
        ObjectDisposedException.ThrowIf(IsClosed, this);
        if (waiting.Count == 0) return;
        var batch = waiting.ToArray();
        waiting.Clear(); submitted += batch.Length;
        const int submitting = 0;
        const int accepted = 1;
        const int canceled = 2;
        const int completed = 3;
        var state = submitting;
        try {
            schedule(() => {
                while (true) {
                    var current = Volatile.Read(ref state);
                    if (current is canceled or completed) return;
                    CheckThread();
                    if (Interlocked.CompareExchange(ref state, completed, current) == current)
                        break;
                }

                submitted -= batch.Length;
                List<Exception>? errors = null;
                foreach (var release in batch) {
                    try { release(); }
                    catch (Exception ex) { (errors ??= new()).Add(ex); }
                }
                if (errors != null) throw new AggregateException("GPU release callbacks failed", errors);
            });
            Interlocked.CompareExchange(ref state, accepted, submitting);
        } catch {
            if (Interlocked.CompareExchange(ref state, canceled, submitting) == submitting) {
                submitted -= batch.Length;
                waiting.InsertRange(0, batch);
            }
            throw;
        }
    }

    /// <summary>Submits queued releases and waits until all submitted GPU work completes.</summary>
    public void CompletePending()
    {
        CheckThread();
        ObjectDisposedException.ThrowIf(IsClosed, this);
        EndFrame();
        complete();
        if (PendingCount != 0)
            throw new InvalidOperationException("GPU completion did not retire all pending resources");
    }

    public void Close()
    {
        CheckThread();
        if (IsClosed) return;
        closing = true;
        try {
            CompletePending();
        } finally {
            closing = false;
            if (PendingCount == 0) IsClosed = true;
        }
    }
}
