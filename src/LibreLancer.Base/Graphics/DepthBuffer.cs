// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using LibreLancer.Graphics.Backends;

namespace LibreLancer.Graphics;

public class DepthBuffer : IDisposable
{
    internal IDepthBuffer Backing;
    public long EstimatedMemoryBytes { get; }
    /// <summary>Whether this buffer was created with a stencil attachment.</summary>
    public bool HasStencil { get; }
    public DepthBuffer(RenderContext context, int width, int height, bool stencil = false)
    {
        EstimatedMemoryBytes = (long)width * height * 4;
        HasStencil = stencil;
        Backing = context.Backend.CreateDepthBuffer(width, height, stencil);
    }
    public void Dispose()
    {
        Backing.Dispose();
    }
}
