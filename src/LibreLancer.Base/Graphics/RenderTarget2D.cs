// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using LibreLancer.Graphics.Backends;

namespace LibreLancer.Graphics;

public class RenderTarget2D : RenderTarget
{
    public DepthBuffer? DepthBuffer { get; private set; }
    public Texture2D Texture { get; private set; }
    public int Width => Texture.Width;
    public int Height => Texture.Height;
    public long EstimatedMemoryBytes => Texture.EstimatedTextureMemory + (DepthBuffer?.EstimatedMemoryBytes ?? 0);

    internal readonly IRenderTarget2D Backing;
    private bool disposeDepth;
    public RenderTarget2D (RenderContext context, int width, int height, DepthBuffer? depth, bool disposeDepth,
        SurfaceFormat format = SurfaceFormat.Bgra8)
    {
        if (format == SurfaceFormat.Depth && depth != null)
            throw new ArgumentException("A depth-texture render target cannot also own a separate depth buffer.", nameof(depth));
        Texture = new Texture2D(context, width, height, format: format);
        DepthBuffer = depth;
        try
        {
            Backing = context.Backend.CreateRenderTarget2D(Texture.Backing, DepthBuffer?.Backing);
        }
        catch
        {
            Texture.Dispose();
            if (disposeDepth)
                DepthBuffer?.Dispose();
            throw;
        }
        Target = Backing;
        this.disposeDepth = disposeDepth;
    }

    public RenderTarget2D(RenderContext context, int width, int height)
        : this(context, width, height, new DepthBuffer(context, width, height), true, SurfaceFormat.Bgra8)
    {
    }

    /// <summary>Creates a color target, or a sampleable depth-only target when <paramref name="format"/> is <see cref="SurfaceFormat.Depth"/>.</summary>
    public RenderTarget2D(RenderContext context, int width, int height, SurfaceFormat format)
        : this(context, width, height,
            format == SurfaceFormat.Depth ? null : new DepthBuffer(context, width, height),
            format != SurfaceFormat.Depth, format)
    {
    }

    public void BlitToScreen() => Backing.BlitToScreen();

    public void BlitToBuffer(RenderTarget2D other, Point offset) => Backing.BlitToBuffer(other, offset);

    public void BlitToScreen(Point offset) => Backing.BlitToScreen(offset);

    public override void Dispose ()
    {
        Dispose(false);
    }

    public void Dispose(bool keepTexture)
    {
        Backing.Dispose();
        if(disposeDepth)
            DepthBuffer?.Dispose();
        if(!keepTexture)
            Texture.Dispose();
    }
}
