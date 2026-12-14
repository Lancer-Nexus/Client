using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;

namespace LibreLancer.Render;

/// <summary>Owns replaceable render targets by role and disposes them in reverse acquisition order.</summary>
internal sealed class RendererTargetResources : IDisposable
{
    private readonly Action completeGpuWork;
    private readonly Dictionary<string, IDisposable> current = new(StringComparer.Ordinal);
    private readonly List<string> acquisitionOrder = new(4);
    private readonly List<IDisposable> retired = new(2);
    private bool disposed;

    public RendererTargetResources(Action completeGpuWork) =>
        this.completeGpuWork = completeGpuWork ?? throw new ArgumentNullException(nameof(completeGpuWork));

    public T? Get<T>(string role) where T : class, IDisposable
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (!current.TryGetValue(role, out var resource))
            return null;
        return resource as T ?? throw new InvalidOperationException(
            $"Render-target role '{role}' is owned by {resource.GetType().Name}, not {typeof(T).Name}.");
    }

    public void Set<T>(string role, T? replacement) where T : class, IDisposable
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(role);
        ObjectDisposedException.ThrowIf(disposed, this);

        current.TryGetValue(role, out var previous);
        if (ReferenceEquals(previous, replacement))
            return;

        if (previous != null)
            completeGpuWork();

        if (replacement == null)
        {
            if (previous == null)
                return;
            current.Remove(role);
            acquisitionOrder.Remove(role);
        }
        else
        {
            if (previous != null)
                acquisitionOrder.Remove(role);
            current[role] = replacement;
            acquisitionOrder.Add(role);
        }

        if (previous == null)
            return;

        try
        {
            previous.Dispose();
        }
        catch
        {
            retired.Add(previous);
            throw;
        }
    }

    public void Dispose()
    {
        if (disposed)
            return;
        completeGpuWork();
        disposed = true;

        List<Exception>? errors = null;
        for (var i = acquisitionOrder.Count - 1; i >= 0; i--)
        {
            var role = acquisitionOrder[i];
            try
            {
                current[role].Dispose();
            }
            catch (Exception exception)
            {
                (errors ??= []).Add(exception);
            }
        }
        current.Clear();
        acquisitionOrder.Clear();

        for (var i = retired.Count - 1; i >= 0; i--)
        {
            try
            {
                retired[i].Dispose();
            }
            catch (Exception exception)
            {
                (errors ??= []).Add(exception);
            }
        }
        retired.Clear();

        if (errors is { Count: 1 })
            ExceptionDispatchInfo.Capture(errors[0]).Throw();
        if (errors is { Count: > 1 })
            throw new AggregateException("One or more renderer targets failed to dispose.", errors);
    }
}
