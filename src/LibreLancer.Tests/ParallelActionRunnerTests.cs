using System;
using System.Collections.Generic;
using System.Threading;
using LibreLancer;
using Xunit;

namespace LibreLancer.Tests;

public sealed class ParallelActionRunnerTests
{
    [Fact]
    public void ActionWorkerFailureIsRethrownOnCallerAndRunnerCanBeReused()
    {
        using var runner = new ParallelActionRunner(3);
        var completed = 0;

        var exception = Assert.Throws<InvalidOperationException>(() => runner.RunActions(index =>
        {
            if (index == 10)
                throw new InvalidOperationException("world-update-test-failure");
            Interlocked.Increment(ref completed);
        }, 64));

        Assert.Equal("world-update-test-failure", exception.Message);
        Assert.Equal(63, completed);

        var secondRunCompleted = 0;
        runner.RunActions(_ => Interlocked.Increment(ref secondRunCompleted), 32);
        Assert.Equal(32, secondRunCompleted);
    }

    [Fact]
    public void ActionListOverloadDispatchesAndPropagatesWorkerFailures()
    {
        using var runner = new ParallelActionRunner(2);
        var completed = 0;
        var actions = new List<Action>();
        for (var i = 0; i < 12; i++)
        {
            var index = i;
            actions.Add(() =>
            {
                if (index == 3)
                    throw new InvalidOperationException("action-list-test-failure");
                Interlocked.Increment(ref completed);
            });
        }

        var exception = Assert.Throws<InvalidOperationException>(() => runner.RunActions(actions));

        Assert.Equal("action-list-test-failure", exception.Message);
        Assert.Equal(11, completed);
    }
}
