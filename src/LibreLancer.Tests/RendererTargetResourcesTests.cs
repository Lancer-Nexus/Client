using System;
using System.Collections.Generic;
using LibreLancer.Render;
using Xunit;

namespace LibreLancer.Tests;

public class RendererTargetResourcesTests
{
    [Fact]
    public void ReplacingTargetsWaitsForGpuBeforeDisposingThePreviousSet()
    {
        var sequence = new List<string>();
        var resources = new RendererTargetResources(() => sequence.Add("wait"));
        var oldTarget = new TestTarget(() => sequence.Add("dispose old"));
        var newTarget = new TestTarget(() => sequence.Add("dispose new"));
        resources.Set("scene", oldTarget);

        resources.Set("scene", newTarget);

        Assert.Equal(new[] { "wait", "dispose old" }, sequence);
        Assert.Same(newTarget, resources.Get<TestTarget>("scene"));
        resources.Dispose();
        Assert.Equal(new[] { "wait", "dispose old", "wait", "dispose new" }, sequence);
    }

    [Fact]
    public void ClearingTargetsWaitsForGpuBeforeDisposal()
    {
        var sequence = new List<string>();
        var resources = new RendererTargetResources(() => sequence.Add("wait"));
        resources.Set("scene", new TestTarget(() => sequence.Add("dispose")));
        sequence.Clear();

        resources.Set<TestTarget>("scene", null);

        Assert.Equal(new[] { "wait", "dispose" }, sequence);
        Assert.Null(resources.Get<TestTarget>("scene"));
        resources.Dispose();
    }

    [Fact]
    public void FailedGpuWaitLeavesTheCurrentTargetInstalled()
    {
        var fail = false;
        var resources = new RendererTargetResources(() =>
        {
            if (fail)
                throw new InvalidOperationException("GPU did not become idle");
        });
        var current = new TestTarget(() => { });
        var replacement = new TestTarget(() => { });
        resources.Set("scene", current);
        fail = true;

        Assert.Throws<InvalidOperationException>(() => resources.Set("scene", replacement));

        Assert.Same(current, resources.Get<TestTarget>("scene"));
        Assert.False(current.IsDisposed);
        Assert.False(replacement.IsDisposed);
        fail = false;
        resources.Dispose();
    }

    private sealed class TestTarget(Action dispose) : IDisposable
    {
        public bool IsDisposed { get; private set; }

        public void Dispose()
        {
            IsDisposed = true;
            dispose();
        }
    }
}
