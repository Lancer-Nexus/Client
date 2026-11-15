using System;

namespace LibreLancer.Graphics;

/// <summary>Wraps a backend failure while creating a renderer-owned resource target.</summary>
public sealed class RenderResourceAllocationException : Exception
{
    public SystemRenderResourceId Resource { get; }

    public RenderResourceAllocationException(SystemRenderResourceId resource, Exception innerException)
        : base($"Failed to allocate render resource '{resource}'.", innerException)
    {
        Resource = resource;
    }
}
