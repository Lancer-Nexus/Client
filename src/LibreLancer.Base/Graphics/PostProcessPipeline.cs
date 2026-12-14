using System;
using System.Collections.Generic;
using System.Numerics;

namespace LibreLancer.Graphics;

/// <summary>Per-frame inputs and outputs shared by executable post-process passes.</summary>
internal struct PostProcessContext
{
    public PostProcessResource AvailableResources;
    public RenderContext Graphics;
    public Texture2D Source;
    public RenderTarget? Target;
    public RenderTarget2D? ToneMapIntermediateTarget;
    public int Width;
    public int Height;
    public Point Offset;
    public bool BloomEnabled;
    public float HdrExposure;
    public float BloomThreshold;
    public float BloomStrength;
    public float BloomRadius;
    public float BloomResolutionScale;
    public int BloomKernelPairs;
    public Texture2D? BloomTexture;
    public Texture2D? BloomMediumTexture;
    public Texture2D? BloomWideTexture;
    public float BloomMediumWeight;
    public float BloomWideWeight;
    public Texture2D? SceneDepth;
    public Matrix4x4 SsaoInverseProjection;
    public float SsaoProjectionY;
    public float SsaoRadius;
    public float SsaoStrength;
    public float SsaoBias;
    public Action<SystemRenderSubpass, SystemRenderSubpassEvent>? GpuSubpassMarker;
}

/// <summary>A stage in the executable post-process chain.</summary>
internal interface IPostProcessPass : IDisposable
{
    long EstimatedMemoryBytes { get; }
    void Execute(ref PostProcessContext context);
}

/// <summary>A post-process pass whose GPU operations can be scheduled as frame-graph nodes.</summary>
internal interface IFrameGraphPostProcessPass
{
    int AddToFrameGraph(SystemRenderPassGraph graph, Func<PostProcessContext> contextFactory,
        Action<PostProcessContext> updateContext, Action clearContext, bool clearOnSuccess,
        int priorityBase, string namePrefix);
}

/// <summary>Runs enabled scene post-processing and final antialiasing stages in dependency order.</summary>
internal sealed class PostProcessPipeline : IDisposable
{
    private readonly PostProcessExecutionPlan executionPlan;
    private readonly BloomPass? bloomPass;
    private readonly ScreenSpaceAmbientOcclusionPass? ssaoPass;

    public long BloomMemoryBytes => bloomPass?.EstimatedMemoryBytes ?? 0;
    internal bool HasPresentationOutputStage =>
        (executionPlan.WrittenResources & PostProcessResource.PresentationColor) != 0;

    public long EstimatedMemoryBytes
    {
        get
        {
            return executionPlan.EstimatedMemoryBytes;
        }
    }

    public PostProcessPipeline(RenderContext graphics, bool hdrOutput, IPostProcessPass? antialiasPass,
        bool ssaoEnabled = false, Texture2D? sceneDepth = null, SurfaceFormat sceneFormat = SurfaceFormat.Bgra8)
    {
        if (ssaoEnabled && sceneDepth == null)
            throw new ArgumentException("SSAO requires a scene depth texture.", nameof(sceneDepth));
        var stages = new List<PostProcessStage>();
        var available = PostProcessResource.CurrentColor;
        try
        {
            if (ssaoEnabled && sceneDepth != null)
            {
                ssaoPass = new ScreenSpaceAmbientOcclusionPass(graphics, sceneDepth, sceneFormat,
                    hdrOutput || antialiasPass != null);
                stages.Add(new("SSAO", ssaoPass,
                    PostProcessResource.CurrentColor | PostProcessResource.SceneDepth,
                    PostProcessResource.CurrentColor));
                available |= PostProcessResource.SceneDepth;
            }
            if (hdrOutput)
            {
                bloomPass = new BloomPass(graphics);
                stages.Add(new("Bloom", bloomPass, PostProcessResource.CurrentColor,
                    PostProcessResource.BloomBase | PostProcessResource.BloomMedium |
                    PostProcessResource.BloomWide, OptionalWrites:
                    PostProcessResource.BloomBase | PostProcessResource.BloomMedium |
                    PostProcessResource.BloomWide));
                stages.Add(new("Tone map", new ToneMapPostProcessPass(),
                    PostProcessResource.CurrentColor | PostProcessResource.BloomBase |
                    PostProcessResource.BloomMedium | PostProcessResource.BloomWide,
                    PostProcessResource.CurrentColor,
                    PostProcessResource.BloomBase | PostProcessResource.BloomMedium |
                    PostProcessResource.BloomWide));
            }
            if (antialiasPass != null)
                stages.Add(new("Antialias", antialiasPass, PostProcessResource.CurrentColor,
                    PostProcessResource.PresentationColor));
            executionPlan = PostProcessExecutionPlan.Compile(stages, available);
        }
        catch (Exception constructionError)
        {
            List<Exception>? disposalErrors = null;
            for (var i = stages.Count - 1; i >= 0; i--)
            {
                try
                {
                    stages[i].Pass.Dispose();
                }
                catch (Exception disposalError)
                {
                    (disposalErrors ??= []).Add(disposalError);
                }
            }

            if (disposalErrors is { Count: > 0 })
            {
                disposalErrors.Insert(0, constructionError);
                throw new AggregateException(
                    "Post-process pipeline construction failed and pass cleanup was incomplete.",
                    disposalErrors);
            }
            throw;
        }
    }

    public long SsaoMemoryBytes => ssaoPass?.EstimatedMemoryBytes ?? 0;

    public void Execute(ref PostProcessContext context)
    {
        executionPlan.Execute(ref context);
    }

    internal void AddToFrameGraph(SystemRenderPassGraph graph, Func<PostProcessContext> contextFactory,
        SystemRenderResource inputColor, int priorityBase, string namePrefix) =>
        executionPlan.AddToFrameGraph(graph, contextFactory, inputColor, priorityBase, namePrefix);

    public void Dispose() => executionPlan.Dispose();
}

internal sealed class ToneMapPostProcessPass : IPostProcessPass
{
    public long EstimatedMemoryBytes => 0;

    public void Execute(ref PostProcessContext context)
    {
        context.GpuSubpassMarker?.Invoke(SystemRenderSubpass.ToneMap, SystemRenderSubpassEvent.Begin);
        var succeeded = false;
        try
        {
            var target = context.ToneMapIntermediateTarget ?? context.Target;
            var offset = context.ToneMapIntermediateTarget != null ? Point.Zero : context.Offset;
            TonemapPass.Draw(context.Graphics, context.Source, target,
                context.Width, context.Height, offset, context.BloomTexture,
                context.BloomTexture != null ? context.BloomStrength : 0f,
                context.HdrExposure, context.BloomMediumTexture, context.BloomWideTexture,
                context.BloomMediumWeight, context.BloomWideWeight);
            if (context.ToneMapIntermediateTarget != null)
                context.Source = context.ToneMapIntermediateTarget.Texture;
            succeeded = true;
        }
        finally
        {
            context.GpuSubpassMarker?.Invoke(SystemRenderSubpass.ToneMap,
                succeeded ? SystemRenderSubpassEvent.End : SystemRenderSubpassEvent.Abort);
        }
    }

    public void Dispose() { }
}
