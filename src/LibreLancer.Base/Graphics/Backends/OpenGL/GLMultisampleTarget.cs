// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;

namespace LibreLancer.Graphics.Backends.OpenGL;

internal class GLMultisampleTarget : GLRenderTarget, IMultisampleTarget
{
    private uint texID;
    private uint fbo;
    private uint depthID;
    public int Width { get; private set; }
    public int Height { get; private set; }
    public MultisampleColorFormat RequestedColorFormat { get; }
    public int RequestedDepthBits => 24;
    public long EstimatedMemoryBytes => checked((long)Width * Height * Samples *
        (RequestedColorFormat == MultisampleColorFormat.Rgba16Float ? 12 : 8) +
        (resolveTexID != 0 ? (long)Width * Height *
            (RequestedColorFormat == MultisampleColorFormat.Rgba16Float ? 8 : 4) : 0));
    public int Samples { get; }
    public override bool HasColor => true;
    public override SurfaceFormat? ColorFormat => RequestedColorFormat switch
    {
        MultisampleColorFormat.Rgba16Float => SurfaceFormat.HdrBlendable,
        MultisampleColorFormat.Rgba8 => SurfaceFormat.Bgra8,
        _ => null
    };
    public override bool HasDepth => depthID != 0;

    private GLRenderContext context;

    private uint resolveTexID;
    private uint resolveFboID;

    public override bool HasStencil => false;

    public GLMultisampleTarget(GLRenderContext context, int width, int height, int samples, SurfaceFormat colorFormat)
    {
        this.context = context;
        Width = width;
        Height = height;
        Samples = samples;
        bool hdr = colorFormat is SurfaceFormat.HdrBlendable or SurfaceFormat.HalfVector4;
        RequestedColorFormat = hdr
            ? MultisampleColorFormat.Rgba16Float
            : GL.GLES ? MultisampleColorFormat.Rgba8 : MultisampleColorFormat.RgbaImplementationDefined;
        try
        {
            texID = GL.GenTexture();
            GLBind.BindTexture(0, GL.GL_TEXTURE_2D_MULTISAMPLE, texID);
            if(GL.GLES)
                GL.TexStorage2DMultisample(GL.GL_TEXTURE_2D_MULTISAMPLE, samples,
                    hdr ? GL.GL_RGBA16F : GL.GL_RGBA8, width, height, true);
            else
                GL.TexImage2DMultisample(GL.GL_TEXTURE_2D_MULTISAMPLE, samples,
                    hdr ? GL.GL_RGBA16F : GL.GL_RGBA, width, height, true);
            depthID = GL.GenRenderbuffer();
            GL.BindRenderbuffer(GL.GL_RENDERBUFFER, depthID);
            GL.RenderbufferStorageMultisample(GL.GL_RENDERBUFFER, samples, GL.GL_DEPTH_COMPONENT24, width, height);
            GL.BindRenderbuffer(GL.GL_RENDERBUFFER, 0);
            fbo = GL.GenFramebuffer();
            GL.BindFramebuffer(GL.GL_FRAMEBUFFER, fbo);
            GL.FramebufferTexture2D(GL.GL_FRAMEBUFFER, GL.GL_COLOR_ATTACHMENT0, GL.GL_TEXTURE_2D_MULTISAMPLE, texID, 0);
            GL.FramebufferRenderbuffer(GL.GL_FRAMEBUFFER,
                GL.GL_DEPTH_ATTACHMENT,
                GL.GL_RENDERBUFFER, depthID);
            var status = GL.CheckFramebufferStatus(GL.GL_FRAMEBUFFER);
            if (status != GL.GL_FRAMEBUFFER_COMPLETE)
                throw new InvalidOperationException($"OpenGL multisample framebuffer is incomplete (status 0x{status:X4}).");
        }
        catch
        {
            if (fbo != 0) GL.DeleteFramebuffer(fbo);
            if (depthID != 0) GL.DeleteRenderbuffer(depthID);
            if (texID != 0) GL.DeleteTexture(texID);
            fbo = depthID = texID = 0;
            throw;
        }
        finally
        {
            GL.BindRenderbuffer(GL.GL_RENDERBUFFER, 0);
            GL.BindFramebuffer(GL.GL_FRAMEBUFFER, 0);
        }
    }
    internal override void BindFramebuffer()
    {
        GL.BindFramebuffer(GL.GL_FRAMEBUFFER, fbo);
        if(!GL.GLES) GL.Enable(GL.GL_MULTISAMPLE);
    }

    private void CreateResolveFbo()
    {
        if (resolveFboID == 0)
        {
            resolveFboID = GL.GenFramebuffer();
            try
            {
                GL.BindFramebuffer(GL.GL_FRAMEBUFFER, resolveFboID);
                resolveTexID = GL.GenTexture();
                GLBind.Trash();
                GLBind.BindTextureForModify(0, GL.GL_TEXTURE_2D, resolveTexID);
                bool hdr = RequestedColorFormat == MultisampleColorFormat.Rgba16Float;
                GL.TexImage2D(GL.GL_TEXTURE_2D, 0,
                    hdr ? GL.GL_RGBA16F : GL.GL_RGBA,
                    Width, Height, 0,
                    hdr ? GL.GL_RGBA : GL.GL_BGRA,
                    hdr ? GL.GL_HALF_FLOAT : GL.GL_UNSIGNED_BYTE, IntPtr.Zero);
                GL.FramebufferTexture2D (GL.GL_FRAMEBUFFER,
                    GL.GL_COLOR_ATTACHMENT0,
                    GL.GL_TEXTURE_2D, resolveTexID, 0);
                var status = GL.CheckFramebufferStatus(GL.GL_FRAMEBUFFER);
                if (status != GL.GL_FRAMEBUFFER_COMPLETE)
                    throw new InvalidOperationException($"OpenGL multisample resolve framebuffer is incomplete (status 0x{status:X4}).");
            }
            catch
            {
                if (resolveFboID != 0) GL.DeleteFramebuffer(resolveFboID);
                if (resolveTexID != 0) GL.DeleteTexture(resolveTexID);
                resolveFboID = resolveTexID = 0;
                throw;
            }
            finally
            {
                GL.BindFramebuffer(GL.GL_FRAMEBUFFER, 0);
            }
        }
    }

    public void BlitToScreen(Point offset)
    {
        RenderContext.Instance.ApplyViewport();
        RenderContext.Instance.ApplyScissor();
        if(!GL.GLES) GL.Disable(GL.GL_MULTISAMPLE);
        int Y = RenderContext.Instance.DrawableSize.Y;

        // GLES does not allow an msaa buffer to be blitted with an offset
        if (offset != default && GL.GLES)
        {
            context.PrepareBlit(false);
            //create 2d rt
            CreateResolveFbo();
            //unbind everything
            GL.BindFramebuffer(GL.GL_FRAMEBUFFER, 0);
            //read from our fbo
            GL.BindFramebuffer(GL.GL_READ_FRAMEBUFFER, fbo);
            //draw to the rt
            GL.BindFramebuffer(GL.GL_DRAW_FRAMEBUFFER, resolveFboID);
            GL.DrawBuffer(GL.GL_COLOR_ATTACHMENT0);
            //resolve msaa
            GL.BlitFramebuffer(0, 0, Width, Height, 0, 0, Width, Height, GL.GL_COLOR_BUFFER_BIT, GL.GL_NEAREST);
            //blit resolved to screen
            GL.BindFramebuffer(GL.GL_READ_FRAMEBUFFER, resolveFboID);
            GL.BindFramebuffer(GL.GL_DRAW_FRAMEBUFFER, 0);
            GL.DrawBuffer(GL.GL_BACK);
            GL.BlitFramebuffer(0, Height, Width, 0, offset.X, Y - offset.Y, offset.X + Width, Y - (offset.Y + Height), GL.GL_COLOR_BUFFER_BIT, GL.GL_NEAREST);
            GL.BindFramebuffer(GL.GL_READ_FRAMEBUFFER, 0);
            return;
        }
        context.PrepareBlit(false);
        //Unbind everything
        GL.BindFramebuffer(GL.GL_FRAMEBUFFER, 0);
        //read from our fbo
        GL.BindFramebuffer(GL.GL_READ_FRAMEBUFFER, fbo);
        //draw to the back buffer
        GL.BindFramebuffer(GL.GL_DRAW_FRAMEBUFFER, 0);
        GL.DrawBuffer(GL.GL_BACK);
        //blit
        GL.BlitFramebuffer(0, Height, Width, 0, offset.X, Y - offset.Y, offset.X + Width, Y - (offset.Y + Height), GL.GL_COLOR_BUFFER_BIT, GL.GL_NEAREST);
        GL.BindFramebuffer(GL.GL_READ_FRAMEBUFFER, 0);
    }

    public void BlitToRenderTarget(IRenderTarget2D rTarget)
    {
        if (!GL.GLES) GL.Disable(GL.GL_MULTISAMPLE);
        context.PrepareBlit(false);
        //Unbind everything
        GL.BindFramebuffer(GL.GL_FRAMEBUFFER, 0);
        //read from our fbo
        GL.BindFramebuffer(GL.GL_READ_FRAMEBUFFER, fbo);
        //draw to the fbo
        GL.BindFramebuffer(GL.GL_DRAW_FRAMEBUFFER, ((GLRenderTarget2D)rTarget).FBO);
        GL.DrawBuffer(GL.GL_COLOR_ATTACHMENT0);
        //blit
        GL.BlitFramebuffer(0, 0, Width, Height, 0, 0, Width, Height, GL.GL_COLOR_BUFFER_BIT, GL.GL_NEAREST);
        //reset state
        GL.BindFramebuffer(GL.GL_DRAW_FRAMEBUFFER, 0);
        GL.BindFramebuffer(GL.GL_READ_FRAMEBUFFER, 0);
        GL.DrawBuffer(GL.GL_BACK);
    }

    public override void Dispose()
    {
        GL.DeleteFramebuffer(fbo);
        GL.DeleteRenderbuffer(depthID);
        GL.DeleteTexture(texID);
        if (resolveTexID != 0)
        {
            GL.DeleteFramebuffer(resolveFboID);
            GL.DeleteTexture(resolveTexID);
        }
    }
}
