using System;
using System.Numerics;

namespace LibreLancer.Graphics;

/// <summary>Draws separable Gaussian blur passes into graph-allocated targets.</summary>
internal sealed class SeparableGaussianBlurPass
{
    private readonly RenderContext context;
    private bool failed;

    public SeparableGaussianBlurPass(RenderContext context) => this.context = context;

    public void BeginFrame() => failed = false;

    public bool DrawHorizontalTo(Texture2D source, RenderTarget2D target, float radius, int kernelPairs,
        Action<SystemRenderSubpass, SystemRenderSubpassEvent>? marker,
        SystemRenderSubpass pass = SystemRenderSubpass.BloomHorizontalBlur) =>
        DrawTo(source, target, radius, kernelPairs, marker, pass, horizontal: true);

    public bool DrawVerticalTo(Texture2D source, RenderTarget2D target, float radius, int kernelPairs,
        Action<SystemRenderSubpass, SystemRenderSubpassEvent>? marker,
        SystemRenderSubpass pass = SystemRenderSubpass.BloomVerticalBlur) =>
        DrawTo(source, target, radius, kernelPairs, marker, pass, horizontal: false);

    private bool DrawTo(Texture2D source, RenderTarget2D target, float radius, int kernelPairs,
        Action<SystemRenderSubpass, SystemRenderSubpassEvent>? marker,
        SystemRenderSubpass pass, bool horizontal)
    {
        if (failed || source.Width <= 0 || source.Height <= 0 || target.Width <= 0 || target.Height <= 0)
            return false;
        radius = float.IsFinite(radius) ? Math.Clamp(radius, 0.25f, 4f) : 1f;
        kernelPairs = Math.Clamp(kernelPairs, 1, 4);
        try
        {
            Draw(source, target, new Vector4(horizontal ? 1f / source.Width : 0f,
                horizontal ? 0f : 1f / source.Height, radius, kernelPairs), pass, marker);
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException)
        {
            failed = true;
            FLLog.Warning("Graphics", $"Gaussian blur failed; continuing without blur. {ex.Message}");
            return false;
        }
    }

    private void Draw(Texture2D source, RenderTarget2D target, Vector4 parameters,
        SystemRenderSubpass pass, Action<SystemRenderSubpass, SystemRenderSubpassEvent>? marker)
    {
        var previousTarget = context.RenderTarget;
        var previousTexture = context.Textures[0];
        var previousSampler = context.Samplers[0];
        var previousShader = context.Shader;
        var previousBlend = context.BlendMode;
        var previousDepth = context.DepthEnabled;
        var previousDepthWrite = context.DepthWrite;
        var previousColorWrite = context.ColorWrite;
        var previousCull = context.Cull;
        var previousStencil = context.Stencil;
        var previousStencilEnabled = context.StencilEnabled;
        var viewportPushed = false;
        var scissorPushed = false;
        marker?.Invoke(pass, SystemRenderSubpassEvent.Begin);
        var succeeded = false;
        try
        {
            context.RenderTarget = target;
            context.PushViewport(0, 0, target.Width, target.Height);
            viewportPushed = true;
            scissorPushed = context.PushScissor(new Rectangle(0, 0, target.Width, target.Height), false);
            context.DepthEnabled = false;
            context.DepthWrite = false;
            context.ColorWrite = true;
            context.Cull = false;
            context.StencilEnabled = false;
            context.BlendMode = BlendMode.Opaque;
            context.Textures[0] = source;
            context.Samplers[0] = new SamplerState(TextureFiltering.Linear, WrapMode.ClampToEdge, WrapMode.ClampToEdge);
            context.BloomBlurShader.SetUniformBlock(3, ref parameters);
            context.Shader = context.BloomBlurShader;
            context.Apply();
            context.FullScreenTriangle.Draw(PrimitiveTypes.TriangleList, 1);
            succeeded = true;
        }
        finally
        {
            try
            {
                context.Textures[0] = previousTexture;
                context.Samplers[0] = previousSampler;
                context.Shader = previousShader;
                context.BlendMode = previousBlend;
                context.DepthEnabled = previousDepth;
                context.DepthWrite = previousDepthWrite;
                context.ColorWrite = previousColorWrite;
                context.Cull = previousCull;
                context.Stencil = previousStencil;
                context.StencilEnabled = previousStencilEnabled;
                if (scissorPushed) context.PopScissor();
                if (viewportPushed) context.PopViewport();
                context.RenderTarget = previousTarget;
            }
            finally
            {
                marker?.Invoke(pass,
                    succeeded ? SystemRenderSubpassEvent.End : SystemRenderSubpassEvent.Abort);
            }
        }
    }

}
