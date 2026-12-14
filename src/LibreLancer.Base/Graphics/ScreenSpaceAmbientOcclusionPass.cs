using System;
using System.Numerics;

namespace LibreLancer.Graphics;

/// <summary>Conservative, optional depth-based screen-space occlusion for opaque geometry.</summary>
internal sealed class ScreenSpaceAmbientOcclusionPass : IPostProcessPass
{
    private struct Parameters
    {
        public Matrix4x4 InverseProjection;
        public Vector4 Settings;
        public Vector4 TexelSize;
    }

    private readonly RenderContext graphics;
    private readonly Texture2D depth;
    private readonly SurfaceFormat format;
    private readonly bool hasFollowingPass;
    private SystemRenderResourceTargetSet? intermediateTargets;
    private RenderTarget2D? intermediate =>
        intermediateTargets?.GetTarget(SystemRenderResourceId.SsaoOutputColor);
    private int width;
    private int height;
    public long EstimatedMemoryBytes => intermediateTargets?.EstimatedMemoryBytes ?? 0;

    public ScreenSpaceAmbientOcclusionPass(RenderContext graphics, Texture2D depth, SurfaceFormat format,
        bool hasFollowingPass)
    {
        this.graphics = graphics;
        this.depth = depth;
        this.format = format;
        this.hasFollowingPass = hasFollowingPass;
    }

    public void Execute(ref PostProcessContext context)
    {
        if (context.SceneDepth == null)
            return;
        if (width != context.Width || height != context.Height || intermediate?.Texture.Format != format)
        {
            intermediateTargets?.Dispose();
            intermediateTargets = CreateIntermediateTargets(graphics, context.Width, context.Height, format);
            width = context.Width;
            height = context.Height;
        }
        var target = hasFollowingPass ? intermediate : context.Target;
        // Intermediate targets use local coordinates; only the final drawable pass
        // should inherit the letterbox or split-screen offset from the caller.
        var offset = ResolveTargetOffset(context.Offset, hasFollowingPass);

        var oldTarget = graphics.RenderTarget;
        var oldTexture0 = graphics.Textures[0];
        var oldTexture1 = graphics.Textures[1];
        var oldSampler0 = graphics.Samplers[0];
        var oldSampler1 = graphics.Samplers[1];
        var oldShader = graphics.Shader;
        var oldBlend = graphics.BlendMode;
        var oldDepth = graphics.DepthEnabled;
        var oldDepthWrite = graphics.DepthWrite;
        var oldColorWrite = graphics.ColorWrite;
        var oldCull = graphics.Cull;
        var viewport = false;
        var scissor = false;
        try
        {
            graphics.RenderTarget = target;
            graphics.PushViewport(offset.X, offset.Y, context.Width, context.Height);
            viewport = true;
            scissor = graphics.PushScissor(new Rectangle(offset.X, offset.Y, context.Width, context.Height), false);
            graphics.DepthEnabled = false;
            graphics.DepthWrite = false;
            graphics.ColorWrite = true;
            graphics.Cull = false;
            graphics.BlendMode = BlendMode.Opaque;
            graphics.Textures[0] = context.Source;
            graphics.Textures[1] = depth;
            graphics.Samplers[0] = new SamplerState(TextureFiltering.Linear, WrapMode.ClampToEdge, WrapMode.ClampToEdge);
            graphics.Samplers[1] = new SamplerState(TextureFiltering.Nearest, WrapMode.ClampToEdge, WrapMode.ClampToEdge);
            var parameters = new Parameters
            {
                InverseProjection = context.SsaoInverseProjection,
                Settings = new Vector4(Math.Clamp(context.SsaoRadius, 0.05f, 50f),
                    Math.Clamp(context.SsaoStrength, 0f, 4f), 0f, 0f),
                TexelSize = new Vector4(1f / context.Width, 1f / context.Height,
                    context.Width, context.Height)
            };
            var bias = context.SsaoBias;
            if (!float.IsFinite(bias)) bias = 0.025f;
            parameters.Settings.Z = Math.Clamp(bias, 0.0001f, 0.25f);
            parameters.Settings.W = Math.Clamp(context.SsaoProjectionY, 0.01f, 100f);
            graphics.SsaoShader.SetUniformBlock(3, ref parameters);
            graphics.Shader = graphics.SsaoShader;
            context.GpuSubpassMarker?.Invoke(SystemRenderSubpass.ScreenSpaceAmbientOcclusion,
                SystemRenderSubpassEvent.Begin);
            var succeeded = false;
            try
            {
                graphics.Apply();
                graphics.FullScreenTriangle.Draw(PrimitiveTypes.TriangleList, 1);
                succeeded = true;
            }
            finally
            {
                context.GpuSubpassMarker?.Invoke(SystemRenderSubpass.ScreenSpaceAmbientOcclusion,
                    succeeded ? SystemRenderSubpassEvent.End : SystemRenderSubpassEvent.Abort);
            }
            if (hasFollowingPass)
                context.Source = intermediate!.Texture;
        }
        finally
        {
            graphics.Textures[0] = oldTexture0;
            graphics.Textures[1] = oldTexture1;
            graphics.Samplers[0] = oldSampler0;
            graphics.Samplers[1] = oldSampler1;
            graphics.Shader = oldShader;
            graphics.BlendMode = oldBlend;
            graphics.DepthEnabled = oldDepth;
            graphics.DepthWrite = oldDepthWrite;
            graphics.ColorWrite = oldColorWrite;
            graphics.Cull = oldCull;
            if (scissor) graphics.PopScissor();
            if (viewport) graphics.PopViewport();
            graphics.RenderTarget = oldTarget;
        }
    }

    internal static Point ResolveTargetOffset(Point callerOffset, bool rendersToIntermediate) =>
        rendersToIntermediate ? Point.Zero : callerOffset;

    internal static SystemRenderResourceTargetSet CreateIntermediateTargets(RenderContext graphics,
        int width, int height, SurfaceFormat format)
    {
        var graph = new SystemRenderPassGraph();
        graph.AddResourceAction("SSAO intermediate output", static () => { },
            SystemRenderResource.None, SystemRenderResource.SsaoOutputColor,
            SystemRenderResource.None, SystemRenderResource.None, 0);
        var allocationPlan = SystemRenderResourceAllocationPlan.Create(
            graph.AnalyzeResourceLifetimes(), includeConditional: true);
        var extents = new SystemRenderResourceExtentContext(width, height, width, height, 1, 1);
        return SystemRenderResourceTargetSet.Create(graphics, allocationPlan, extents,
            targetCreated: null, allocationFailure: null,
            formatOverride: id => id == SystemRenderResourceId.SsaoOutputColor ? format : null);
    }

    public void Dispose()
    {
        intermediateTargets?.Dispose();
        intermediateTargets = null;
    }
}
