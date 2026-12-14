using System;
using System.Numerics;

namespace LibreLancer.Graphics;

internal static class TonemapPass
{
    private struct Parameters
    {
        public Vector4 Values;
    }

    public static void Draw(RenderContext context, Texture2D source, RenderTarget? target,
        int width, int height, Point offset, Texture2D? bloom = null, float bloomStrength = 0,
        float exposureEv = 0, Texture2D? bloomMedium = null, Texture2D? bloomWide = null,
        float bloomMediumWeight = 0, float bloomWideWeight = 0)
    {
        if (width <= 0 || height <= 0)
            return;

        var previousTarget = context.RenderTarget;
        var previousTexture = context.Textures[0];
        var previousBloomTexture = context.Textures[1];
        var previousBloomMediumTexture = context.Textures[2];
        var previousBloomWideTexture = context.Textures[3];
        var previousSampler = context.Samplers[0];
        var previousBloomSampler = context.Samplers[1];
        var previousBloomMediumSampler = context.Samplers[2];
        var previousBloomWideSampler = context.Samplers[3];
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
        try
        {
            context.RenderTarget = target;
            context.PushViewport(offset.X, offset.Y, width, height);
            viewportPushed = true;
            scissorPushed = context.PushScissor(new Rectangle(offset.X, offset.Y, width, height), false);
            context.DepthEnabled = false;
            context.DepthWrite = false;
            context.ColorWrite = true;
            context.Cull = false;
            context.StencilEnabled = false;
            context.BlendMode = BlendMode.Opaque;
            context.Textures[0] = source;
            context.Textures[1] = bloom ?? source;
            context.Textures[2] = bloomMedium ?? bloom ?? source;
            context.Textures[3] = bloomWide ?? bloom ?? source;
            context.Samplers[0] = new SamplerState(TextureFiltering.Linear,
                WrapMode.ClampToEdge, WrapMode.ClampToEdge);
            context.Samplers[1] = new SamplerState(TextureFiltering.Linear,
                WrapMode.ClampToEdge, WrapMode.ClampToEdge);
            context.Samplers[2] = new SamplerState(TextureFiltering.Linear,
                WrapMode.ClampToEdge, WrapMode.ClampToEdge);
            context.Samplers[3] = new SamplerState(TextureFiltering.Linear,
                WrapMode.ClampToEdge, WrapMode.ClampToEdge);
            var parameters = new Parameters
            {
                Values = new Vector4(exposureEv, bloomStrength,
                    Math.Clamp(bloomMediumWeight, 0f, 1f), Math.Clamp(bloomWideWeight, 0f, 1f))
            };
            context.TonemapShader.SetUniformBlock(3, ref parameters);
            context.Shader = context.TonemapShader;
            context.Apply();
            context.FullScreenTriangle.Draw(PrimitiveTypes.TriangleList, 1);
        }
        finally
        {
            context.Textures[0] = previousTexture;
            context.Textures[1] = previousBloomTexture;
            context.Textures[2] = previousBloomMediumTexture;
            context.Textures[3] = previousBloomWideTexture;
            context.Samplers[0] = previousSampler;
            context.Samplers[1] = previousBloomSampler;
            context.Samplers[2] = previousBloomMediumSampler;
            context.Samplers[3] = previousBloomWideSampler;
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
    }
}
