// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package


using System;

namespace LibreLancer.Graphics.Backends.OpenGL;

internal class GLRenderTarget2D : GLRenderTarget, IRenderTarget2D
{
    public uint FBO;
    private GLRenderContext context;

    private GLTexture2D texture;

    public int Width => texture.Width;
    public int Height => texture.Height;
    public override bool HasColor => texture.Format != SurfaceFormat.Depth;
    public override SurfaceFormat? ColorFormat => HasColor ? texture.Format : null;
    public override bool HasDepth => texture.Format == SurfaceFormat.Depth || depthBuffer != null;

    private bool isDisposed = false;
    private bool stencil = false;
    private GLDepthBuffer? depthBuffer;

    public GLRenderTarget2D (GLRenderContext context, GLTexture2D texture, GLDepthBuffer? depth)
    {
        this.context = context;
        this.texture = texture;
        depthBuffer = depth;
        //generate the FBO
        FBO = GL.GenFramebuffer ();
        try
        {
            GL.BindFramebuffer (GL.GL_FRAMEBUFFER, FBO);
            if (texture.Format == SurfaceFormat.Depth)
            {
                if (depth != null)
                    throw new ArgumentException("A depth-texture render target cannot also attach a depth renderbuffer.", nameof(depth));
                GL.FramebufferTexture2D(GL.GL_FRAMEBUFFER, GL.GL_DEPTH_ATTACHMENT,
                    GL.GL_TEXTURE_2D, texture.ID, 0);
                GL.DrawBuffer(GL.GL_NONE);
                GL.ReadBuffer(GL.GL_NONE);
            }
            else
            {
                if (depth != null)
                {
                    GL.FramebufferRenderbuffer(GL.GL_FRAMEBUFFER,
                        depth.HasStencil ? GL.GL_DEPTH_STENCIL_ATTACHMENT : GL.GL_DEPTH_ATTACHMENT,
                        GL.GL_RENDERBUFFER, depth.ID);
                    stencil = depth.HasStencil;
                }
                GL.FramebufferTexture2D(GL.GL_FRAMEBUFFER, GL.GL_COLOR_ATTACHMENT0,
                    GL.GL_TEXTURE_2D, texture.ID, 0);
            }
            EnsureFramebufferComplete();
        }
        catch
        {
            GL.DeleteFramebuffer(FBO);
            FBO = 0;
            throw;
        }
        finally
        {
            GL.BindFramebuffer (GL.GL_FRAMEBUFFER, 0);
        }
    }

    private static void EnsureFramebufferComplete()
    {
        var status = GL.CheckFramebufferStatus(GL.GL_FRAMEBUFFER);
        if (status != GL.GL_FRAMEBUFFER_COMPLETE)
            throw new InvalidOperationException($"OpenGL 2D framebuffer is incomplete (status 0x{status:X4}).");
    }

    public override bool HasStencil => stencil;

    internal override void BindFramebuffer()
    {
        if (isDisposed)
        {
            throw new ObjectDisposedException("RenderTarget2D");
        }
        GL.BindFramebuffer(GL.GL_FRAMEBUFFER, FBO);
    }

    public void BlitToScreen(Point offset)
    {
        ThrowIfDepthTarget();
        if (isDisposed)
        {
            throw new ObjectDisposedException("RenderTarget2D");
        }
        RenderContext.Instance.ApplyViewport();
        RenderContext.Instance.ApplyScissor();
        context.PrepareBlit(true);
        int Y = RenderContext.Instance.DrawableSize.Y;

        GL.BindFramebuffer(GL.GL_READ_FRAMEBUFFER, FBO);
        GL.BindFramebuffer(GL.GL_DRAW_FRAMEBUFFER, 0);
        GL.BlitFramebuffer(0, Height, Width, 0, offset.X, Y - offset.Y, offset.X + Width, Y - (offset.Y + Height), GL.GL_COLOR_BUFFER_BIT, GL.GL_NEAREST);
        GL.BindFramebuffer(GL.GL_READ_FRAMEBUFFER, 0);
    }

    public void BlitToBuffer(RenderTarget2D other, Point offset)
    {
        if ((texture.Format == SurfaceFormat.Depth) != (other.Texture.Format == SurfaceFormat.Depth))
            throw new InvalidOperationException("Blitting between color and depth render targets is not supported.");
        if (isDisposed)
        {
            throw new ObjectDisposedException("RenderTarget2D");
        }
        RenderContext.Instance.ApplyViewport();
        RenderContext.Instance.ApplyScissor();
        context.PrepareBlit(true);

        var Y = ((GLRenderTarget2D)other.Backing).texture.Height;
        GL.BindFramebuffer(GL.GL_READ_FRAMEBUFFER, FBO);
        GL.BindFramebuffer(GL.GL_DRAW_FRAMEBUFFER, ((GLRenderTarget2D)other.Backing).FBO);
        GL.BlitFramebuffer(0, 0, texture.Width, texture.Height, offset.X, Y - offset.Y, offset.X + texture.Width, Y - (offset.Y + texture.Height),
            texture.Format == SurfaceFormat.Depth ? GL.GL_DEPTH_BUFFER_BIT : GL.GL_COLOR_BUFFER_BIT, GL.GL_NEAREST);
        GL.BindFramebuffer(GL.GL_READ_FRAMEBUFFER, 0);
    }

    public void BlitToScreen()
    {
        ThrowIfDepthTarget();
        if (isDisposed)
        {
            throw new ObjectDisposedException("RenderTarget2D");
        }
        context.PrepareBlit(false);
        GL.BindFramebuffer(GL.GL_READ_FRAMEBUFFER, FBO);
        GL.BindFramebuffer(GL.GL_DRAW_FRAMEBUFFER, 0);
        GL.BlitFramebuffer(0, 0, texture.Width, texture.Height, 0, 0, texture.Width, texture.Height,
            GL.GL_COLOR_BUFFER_BIT, GL.GL_LINEAR);
        GL.BindFramebuffer(GL.GL_READ_FRAMEBUFFER, 0);
    }

    private void ThrowIfDepthTarget()
    {
        if (texture.Format == SurfaceFormat.Depth)
            throw new InvalidOperationException("A depth-only render target cannot be blitted to the color backbuffer.");
    }

    public override void Dispose ()
    {
        if (isDisposed)
        {
            throw new ObjectDisposedException("RenderTarget2D");
        }
        isDisposed = true;
        GL.DeleteFramebuffer(FBO);
    }
}
