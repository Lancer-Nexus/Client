using System;
using System.Numerics;

namespace LibreLancer.Graphics;

/// <summary>Runs SMAA edge detection, weights, and neighborhood blending.</summary>
internal sealed class SmaaPostProcessPass : IPostProcessPass, IFrameGraphPostProcessPass
{
    private readonly RenderContext renderContext;
    private readonly AntialiasMode mode;
    private readonly int width;
    private readonly int height;
    private readonly RenderTarget2D smaaEdges;
    private readonly RenderTarget2D smaaBlend;

    public long EstimatedMemoryBytes => 0;

    public SmaaPostProcessPass(RenderContext renderContext, AntialiasMode mode, int width, int height,
        RenderTarget2D smaaEdges, RenderTarget2D smaaBlend)
    {
        this.renderContext = renderContext;
        this.mode = mode;
        this.width = width;
        this.height = height;
        this.smaaEdges = smaaEdges;
        this.smaaBlend = smaaBlend;
    }

    public void Execute(ref PostProcessContext context)
    {
        ExecuteSubpass(SystemRenderSubpass.SmaaEdgeDetection, context);
        ExecuteSubpass(SystemRenderSubpass.SmaaBlendWeights, context);
        ExecuteSubpass(SystemRenderSubpass.SmaaNeighborhoodBlend, context);
    }

    public int AddToFrameGraph(SystemRenderPassGraph graph, Func<PostProcessContext> contextFactory,
        Action<PostProcessContext> updateContext, Action clearContext, bool clearOnSuccess,
        int priorityBase, string namePrefix)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(contextFactory);
        ArgumentNullException.ThrowIfNull(updateContext);
        ArgumentNullException.ThrowIfNull(clearContext);
        ArgumentException.ThrowIfNullOrWhiteSpace(namePrefix);

        var passes = new[]
        {
            SystemRenderSubpass.SmaaEdgeDetection,
            SystemRenderSubpass.SmaaBlendWeights,
            SystemRenderSubpass.SmaaNeighborhoodBlend
        };
        for (var i = 0; i < passes.Length; i++)
        {
            var pass = passes[i];
            var descriptor = SystemRenderPasses.GetSubpass(pass);
            var last = clearOnSuccess && i == passes.Length - 1;
            graph.AddResourceAction($"{namePrefix} {descriptor.Name}", () =>
            {
                try
                {
                    ExecuteSubpass(pass, contextFactory());
                    if (last)
                        clearContext();
                }
                catch
                {
                    clearContext();
                    throw;
                }
            }, descriptor.Reads, descriptor.Writes, descriptor.OptionalReads,
                SystemRenderResource.None, checked(priorityBase + i));
        }
        return checked(priorityBase + passes.Length - 1);
    }

    private void ExecuteSubpass(SystemRenderSubpass pass, PostProcessContext context)
    {
        var graphics = context.Graphics;
        var previous = CaptureState(graphics);
        var viewportPushed = false;
        var scissorPushed = false;
        var offsetViewportPushed = false;
        var offsetScissorPushed = false;
        context.GpuSubpassMarker?.Invoke(pass, SystemRenderSubpassEvent.Begin);
        var succeeded = false;
        try
        {
            graphics.PushViewport(0, 0, width, height);
            viewportPushed = true;
            scissorPushed = graphics.PushScissor(new(0, 0, width, height), false);
            var level = (uint)(mode - 1);
            var rtMetrics = new Vector4(1.0f / width, 1.0f / height, width, height);
            graphics.Cull = false;
            graphics.BlendMode = BlendMode.Opaque;
            graphics.Samplers[0] = new(TextureFiltering.Linear, WrapMode.ClampToEdge, WrapMode.ClampToEdge);
            graphics.Samplers[1] = new(TextureFiltering.Linear, WrapMode.ClampToEdge, WrapMode.ClampToEdge);
            graphics.Samplers[2] = new(TextureFiltering.Linear, WrapMode.ClampToEdge, WrapMode.ClampToEdge);

            switch (pass)
            {
                case SystemRenderSubpass.SmaaEdgeDetection:
                    DrawEdges(graphics, context.Source, level, ref rtMetrics);
                    break;
                case SystemRenderSubpass.SmaaBlendWeights:
                    DrawWeights(graphics, level, ref rtMetrics);
                    break;
                case SystemRenderSubpass.SmaaNeighborhoodBlend:
                    DrawNeighborhood(graphics, context.Source, context.Target, context.Offset,
                        level, ref rtMetrics, ref offsetViewportPushed, ref offsetScissorPushed);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(pass), pass, "Unknown SMAA subpass.");
            }
            succeeded = true;
        }
        finally
        {
            try
            {
                if (offsetScissorPushed) graphics.PopScissor();
                if (offsetViewportPushed) graphics.PopViewport();
                if (scissorPushed) graphics.PopScissor();
                if (viewportPushed) graphics.PopViewport();
                RestoreState(graphics, previous);
            }
            finally
            {
                context.GpuSubpassMarker?.Invoke(pass,
                    succeeded ? SystemRenderSubpassEvent.End : SystemRenderSubpassEvent.Abort);
            }
        }
    }

    private void DrawEdges(RenderContext graphics, Texture2D sceneColor, uint level, ref Vector4 rtMetrics)
    {
        var shader = graphics.SMAAEdgeDetection.Get(level);
        shader.SetUniformBlock(3, ref rtMetrics);
        var orientation = new Vector4(graphics.ReadbackIsBottomUp ? 0f : 1f, 0f, 0f, 0f);
        shader.SetUniformBlock(4, ref orientation);
        BindSubpassTarget(SystemRenderSubpass.SmaaEdgeDetection, smaaEdges);
        graphics.Textures[0] = sceneColor;
        graphics.BlendMode = BlendMode.Opaque;
        graphics.DepthEnabled = false;
        graphics.DepthWrite = true;
        graphics.ColorWrite = true;
        graphics.Shader = shader;
        graphics.StencilEnabled = true;
        graphics.Stencil = new(StencilFunction.Always, StencilOperation.Replace, StencilOperation.Replace,
            StencilOperation.Replace, 1, 0xFFFFFFFF);
        graphics.ClearDepth();
        graphics.Apply();
        graphics.FullScreenTriangle.Draw(PrimitiveTypes.TriangleList, 1);
    }

    private void DrawWeights(RenderContext graphics, uint level, ref Vector4 rtMetrics)
    {
        var shader = graphics.SMAABlendingWeightCalculation.Get(level);
        shader.SetUniformBlock(3, ref rtMetrics);
        var orientation = new Vector4(graphics.ReadbackIsBottomUp ? 0f : 1f, 0f, 0f, 0f);
        shader.SetUniformBlock(4, ref orientation);
        BindSubpassTarget(SystemRenderSubpass.SmaaBlendWeights, smaaBlend);
        graphics.DepthEnabled = false;
        graphics.DepthWrite = false;
        graphics.ColorWrite = true;
        graphics.ClearColor = Color4.TransparentBlack;
        graphics.ClearColorOnly();
        graphics.Textures[0] = smaaEdges.Texture;
        graphics.Textures[1] = graphics.SMAAAreaTex;
        graphics.Textures[2] = graphics.SMAASearchTex;
        graphics.StencilEnabled = true;
        graphics.Stencil = new(StencilFunction.Equal, StencilOperation.Keep, StencilOperation.Keep,
            StencilOperation.Keep, 1, 0xFFFFFFFF);
        graphics.Shader = shader;
        graphics.Apply();
        graphics.FullScreenTriangle.Draw(PrimitiveTypes.TriangleList, 1);
    }

    private void DrawNeighborhood(RenderContext graphics, Texture2D sceneColor, RenderTarget? target,
        Point offset, uint level, ref Vector4 rtMetrics,
        ref bool offsetViewportPushed, ref bool offsetScissorPushed)
    {
        var shader = graphics.SMAANeighborhoodBlending.Get(level);
        shader.SetUniformBlock(3, ref rtMetrics);
        var orientation = new Vector4(graphics.ReadbackIsBottomUp ? 0f : 1f, 0f, 0f, 0f);
        shader.SetUniformBlock(4, ref orientation);
        BindSubpassTarget(SystemRenderSubpass.SmaaNeighborhoodBlend, target);
        graphics.BlendMode = BlendMode.Opaque;
        graphics.DepthEnabled = false;
        graphics.DepthWrite = false;
        graphics.ColorWrite = true;
        graphics.StencilEnabled = false;
        graphics.Textures[0] = sceneColor;
        graphics.Textures[1] = smaaBlend.Texture;
        graphics.Shader = shader;
        if (offset != Point.Zero)
        {
            graphics.PushViewport(offset.X, offset.Y, width, height);
            offsetViewportPushed = true;
            offsetScissorPushed = graphics.PushScissor(new(offset.X, offset.Y, width, height), false);
        }
        graphics.Apply();
        graphics.FullScreenTriangle.Draw(PrimitiveTypes.TriangleList, 1);
    }

    private readonly record struct RenderStateSnapshot(
        Texture? Texture0, Texture? Texture1, Texture? Texture2,
        SamplerState Sampler0, SamplerState Sampler1, RenderTarget? Target, Shader? Shader,
        ushort Blend, StencilTest Stencil, bool StencilEnabled, bool DepthEnabled,
        bool DepthWrite, bool ColorWrite, Color4 ClearColor, bool Cull);

    private static RenderStateSnapshot CaptureState(RenderContext graphics) => new(
        graphics.Textures[0], graphics.Textures[1], graphics.Textures[2],
        graphics.Samplers[0], graphics.Samplers[1], graphics.RenderTarget, graphics.Shader,
        graphics.BlendMode, graphics.Stencil, graphics.StencilEnabled, graphics.DepthEnabled,
        graphics.DepthWrite, graphics.ColorWrite, graphics.ClearColor, graphics.Cull);

    private static void RestoreState(RenderContext graphics, RenderStateSnapshot state)
    {
        graphics.Textures[0] = state.Texture0;
        graphics.Textures[1] = state.Texture1;
        graphics.Textures[2] = state.Texture2;
        graphics.Samplers[0] = state.Sampler0;
        graphics.Samplers[1] = state.Sampler1;
        graphics.RenderTarget = state.Target;
        graphics.Shader = state.Shader;
        graphics.BlendMode = state.Blend;
        graphics.Stencil = state.Stencil;
        graphics.StencilEnabled = state.StencilEnabled;
        graphics.DepthEnabled = state.DepthEnabled;
        graphics.DepthWrite = state.DepthWrite;
        graphics.ColorWrite = state.ColorWrite;
        graphics.ClearColor = state.ClearColor;
        graphics.Cull = state.Cull;
    }

    private void BindSubpassTarget(SystemRenderSubpass pass, RenderTarget? target)
    {
        var descriptor = SystemRenderPasses.GetSubpass(pass);
        var expectedTarget = descriptor.Target switch
        {
            SystemRenderTargetRole.SmaaEdges => smaaEdges,
            SystemRenderTargetRole.SmaaBlendWeights => smaaBlend,
            SystemRenderTargetRole.Presentation => target,
            _ => null
        };
        if (!ReferenceEquals(target, expectedTarget))
            throw new InvalidOperationException(
                $"SMAA subpass '{descriptor.Name}' was bound to an unexpected target.");
        if (descriptor.Target is SystemRenderTargetRole.SmaaEdges or
            SystemRenderTargetRole.SmaaBlendWeights && target is not RenderTarget2D)
            throw new InvalidOperationException(
                $"SMAA subpass '{descriptor.Name}' requires a 2D render target.");
        if (descriptor.Stencil.HasValue &&
            (target is not RenderTarget2D target2D || target2D.DepthBuffer?.HasStencil != true))
            throw new InvalidOperationException(
                $"SMAA subpass '{descriptor.Name}' requires its declared depth/stencil attachment.");
        renderContext.RenderTarget = target;
    }

    public void Dispose() { }
}
