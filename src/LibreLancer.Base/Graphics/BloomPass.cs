using System;
using System.Numerics;

namespace LibreLancer.Graphics;

internal sealed class BloomPass : IPostProcessPass, IFrameGraphPostProcessPass
{
    private readonly RenderContext context;
    private readonly Func<RenderContext, SystemRenderResourceAllocationPlan,
        SystemRenderResourceExtentContext, SystemRenderResourceTargetSet> createFrameTargets;
    private readonly SeparableGaussianBlurPass blur;
    private readonly SeparableGaussianBlurPass mediumBlur;
    private readonly SeparableGaussianBlurPass wideBlur;
    private SystemRenderResourceTargetSet? frameTargets;
    private int width;
    private int height;
    private float targetResolutionScale = float.NaN;
    private bool failed;
    private Texture2D? frameSource;
    private Texture2D? frameBase;
    private Texture2D? frameMedium;
    private Texture2D? frameWide;
    private float frameRadius;
    private float frameResolutionScale;
    private float frameThreshold;
    private int frameKernelPairs;
    private bool frameEnabled;
    private bool frameExtracted;
    private bool baseHorizontal;
    private bool mediumHorizontal;
    private bool wideHorizontal;
    public Action<SystemRenderSubpass, SystemRenderSubpassEvent>? GpuSubpassMarker { get; set; }
    public long EstimatedMemoryBytes => frameTargets?.EstimatedMemoryBytes ?? 0;

    private readonly record struct BloomLayers(Texture2D Base, Texture2D Medium, Texture2D Wide,
        float MediumWeight, float WideWeight);

    public BloomPass(RenderContext context) : this(context, SystemRenderResourceTargetSet.Create)
    {
    }

    internal BloomPass(RenderContext context, Func<RenderContext, SystemRenderResourceAllocationPlan,
        SystemRenderResourceExtentContext, SystemRenderResourceTargetSet> createFrameTargets)
    {
        this.context = context;
        this.createFrameTargets = createFrameTargets ?? throw new ArgumentNullException(nameof(createFrameTargets));
        blur = new SeparableGaussianBlurPass(context);
        mediumBlur = new SeparableGaussianBlurPass(context);
        wideBlur = new SeparableGaussianBlurPass(context);
    }

    public void Execute(ref PostProcessContext context)
    {
        GpuSubpassMarker = context.GpuSubpassMarker;
        var bloom = context.BloomEnabled
            ? Process(context.Source, context.BloomThreshold, context.BloomRadius,
                context.BloomResolutionScale, context.BloomKernelPairs)
            : null;
        context.BloomTexture = bloom?.Base;
        context.BloomMediumTexture = bloom?.Medium;
        context.BloomWideTexture = bloom?.Wide;
        context.BloomMediumWeight = bloom?.MediumWeight ?? 0f;
        context.BloomWideWeight = bloom?.WideWeight ?? 0f;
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

        Add(SystemRenderSubpass.BloomExtract, Extract, requiredReads: true, offset: 0);
        Add(SystemRenderSubpass.BloomHorizontalBlur, DrawBaseHorizontal, requiredReads: false, offset: 1);
        Add(SystemRenderSubpass.BloomVerticalBlur, DrawBaseVertical, requiredReads: false, offset: 2);
        Add(SystemRenderSubpass.BloomMediumHorizontalBlur, DrawMediumHorizontal, requiredReads: false, offset: 3);
        Add(SystemRenderSubpass.BloomMediumVerticalBlur, DrawMediumVertical, requiredReads: false, offset: 4);
        Add(SystemRenderSubpass.BloomWideHorizontalBlur, DrawWideHorizontal, requiredReads: false, offset: 5);
        Add(SystemRenderSubpass.BloomWideVerticalBlur, DrawWideVertical, requiredReads: false, offset: 6);

        const SystemRenderResource outputReads = SystemRenderResource.BloomBlurredColor |
            SystemRenderResource.BloomMediumBlurredColor | SystemRenderResource.BloomWideBlurredColor;
        var publishName = $"{namePrefix} Bloom output publication";
        graph.AddResourceAction(publishName, () =>
        {
            try
            {
                var value = contextFactory();
                Publish(ref value);
                updateContext(value);
                if (clearOnSuccess)
                    clearContext();
            }
            catch
            {
                clearContext();
                throw;
            }
        }, outputReads, SystemRenderResource.None, outputReads, SystemRenderResource.None,
            checked(priorityBase + 7));
        return checked(priorityBase + 7);

        void Add(SystemRenderSubpass pass, Action<PostProcessContext> execute,
            bool requiredReads, int offset)
        {
            var descriptor = SystemRenderPasses.GetSubpass(pass);
            graph.AddResourceAction($"{namePrefix} {descriptor.Name}", () =>
            {
                try
                {
                    var value = contextFactory();
                    if (pass == SystemRenderSubpass.BloomExtract)
                        BeginFrame(value);
                    execute(value);
                }
                catch
                {
                    clearContext();
                    throw;
                }
            }, descriptor.Reads, descriptor.Writes,
                requiredReads ? SystemRenderResource.None : descriptor.Reads,
                descriptor.Writes, checked(priorityBase + offset));
        }
    }

    private void BeginFrame(PostProcessContext value)
    {
        blur.BeginFrame();
        mediumBlur.BeginFrame();
        wideBlur.BeginFrame();
        GpuSubpassMarker = value.GpuSubpassMarker;
        frameSource = value.Source;
        frameEnabled = value.BloomEnabled;
        frameThreshold = value.BloomThreshold;
        frameRadius = value.BloomRadius;
        frameResolutionScale = value.BloomResolutionScale;
        frameKernelPairs = value.BloomKernelPairs;
        frameBase = frameMedium = frameWide = null;
        frameExtracted = baseHorizontal = mediumHorizontal = wideHorizontal = false;
    }

    private void Extract(PostProcessContext value)
    {
        if (!frameEnabled || frameSource == null)
            return;
        var source = frameSource;
        var targetWidth = CalculateBloomExtractExtent(source.Width);
        var targetHeight = CalculateBloomExtractExtent(source.Height);
        var scale = NormalizeResolutionScale(frameResolutionScale);
        if (failed && (width != targetWidth || height != targetHeight || targetResolutionScale != scale))
            failed = false;
        if (failed)
            return;
        if (!EnsureFrameTargets(source, scale))
            return;

        width = targetWidth;
        height = targetHeight;
        targetResolutionScale = scale;
        blur.BeginFrame();
        mediumBlur.BeginFrame();
        wideBlur.BeginFrame();
        var extractTarget = frameTargets!.GetTarget(SystemRenderResourceId.BloomExtractColor);
        try
        {
            GpuSubpassMarker?.Invoke(SystemRenderSubpass.BloomExtract, SystemRenderSubpassEvent.Begin);
            var succeeded = false;
            try
            {
                Draw(value.Graphics.BloomExtractShader, source, extractTarget, new Vector4(
                    1f / source.Width, 1f / source.Height, frameThreshold, 0.5f));
                succeeded = true;
                frameExtracted = true;
            }
            finally
            {
                GpuSubpassMarker?.Invoke(SystemRenderSubpass.BloomExtract,
                    succeeded ? SystemRenderSubpassEvent.End : SystemRenderSubpassEvent.Abort);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException)
        {
            FailExtraction($"Bloom rendering failed; continuing without bloom. {ex.Message}");
        }
    }

    private void FailExtraction(string message)
    {
        DisposeTargets();
        failed = true;
        FLLog.Warning("Graphics", message);
    }

    private bool EnsureFrameTargets(Texture2D source, float scale)
    {
        if (frameTargets != null && width == CalculateBloomExtractExtent(source.Width) &&
            height == CalculateBloomExtractExtent(source.Height) && targetResolutionScale == scale)
            return true;

        try
        {
            var graph = new SystemRenderPassGraph();
            var passes = new[]
            {
                SystemRenderSubpass.BloomExtract,
                SystemRenderSubpass.BloomHorizontalBlur,
                SystemRenderSubpass.BloomVerticalBlur,
                SystemRenderSubpass.BloomMediumHorizontalBlur,
                SystemRenderSubpass.BloomMediumVerticalBlur,
                SystemRenderSubpass.BloomWideHorizontalBlur,
                SystemRenderSubpass.BloomWideVerticalBlur
            };
            for (var i = 0; i < passes.Length; i++)
            {
                var descriptor = SystemRenderPasses.GetSubpass(passes[i]);
                var optionalReads = passes[i] == SystemRenderSubpass.BloomExtract
                    ? SystemRenderResource.None
                    : descriptor.Reads;
                graph.AddResourceAction(descriptor.Name, () => { }, descriptor.Reads, descriptor.Writes,
                    optionalReads, descriptor.Writes, i);
            }
            var outputReads = SystemRenderResource.BloomBlurredColor |
                              SystemRenderResource.BloomMediumBlurredColor |
                              SystemRenderResource.BloomWideBlurredColor;
            graph.AddResourceAction("Bloom outputs", () => { }, outputReads,
                SystemRenderResource.None, outputReads, SystemRenderResource.None, passes.Length);

            var external = SystemRenderResource.PostProcessColor;
            var lifetimes = graph.AnalyzeResourceLifetimes(external);
            var plan = SystemRenderResourceAllocationPlan.Create(lifetimes, includeConditional: true);
            var extents = new SystemRenderResourceExtentContext(source.Width, source.Height,
                source.Width, source.Height, 1, 1, scale);
            var replacement = createFrameTargets(context, plan, extents);
            var previous = frameTargets;
            frameTargets = replacement;
            if (previous != null)
                context.RetireAfterFrame(previous.Dispose);
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException or ArgumentException
                                   or RenderResourceAllocationException)
        {
            failed = true;
            width = CalculateBloomExtractExtent(source.Width);
            height = CalculateBloomExtractExtent(source.Height);
            targetResolutionScale = scale;
            FLLog.Warning("Graphics", $"Bloom targets are unavailable; continuing without bloom. {ex.Message}");
            return false;
        }
    }

    private static float NormalizeResolutionScale(float scale) => float.IsFinite(scale)
        ? Math.Clamp(scale, 0.03125f, 1f)
        : 1f;

    private void DrawBaseHorizontal(PostProcessContext value)
    {
        if (frameExtracted && frameTargets != null)
            baseHorizontal = blur.DrawHorizontalTo(
                frameTargets.GetTarget(SystemRenderResourceId.BloomExtractColor).Texture,
                frameTargets.GetTarget(SystemRenderResourceId.BloomHorizontalColor),
                frameRadius, frameKernelPairs, GpuSubpassMarker);
    }

    private void DrawBaseVertical(PostProcessContext value)
    {
        if (baseHorizontal && frameTargets != null && blur.DrawVerticalTo(
                frameTargets.GetTarget(SystemRenderResourceId.BloomHorizontalColor).Texture,
                frameTargets.GetTarget(SystemRenderResourceId.BloomBlurredColor),
                frameRadius, frameKernelPairs, GpuSubpassMarker))
            frameBase = frameTargets.GetTarget(SystemRenderResourceId.BloomBlurredColor).Texture;
    }

    private void DrawMediumHorizontal(PostProcessContext value)
    {
        if (frameBase != null && frameExtracted && frameTargets != null)
            mediumHorizontal = mediumBlur.DrawHorizontalTo(
                frameTargets.GetTarget(SystemRenderResourceId.BloomExtractColor).Texture,
                frameTargets.GetTarget(SystemRenderResourceId.BloomMediumHorizontalColor), frameRadius,
                frameKernelPairs, GpuSubpassMarker, SystemRenderSubpass.BloomMediumHorizontalBlur);
    }

    private void DrawMediumVertical(PostProcessContext value)
    {
        if (mediumHorizontal && frameTargets != null && mediumBlur.DrawVerticalTo(
                frameTargets.GetTarget(SystemRenderResourceId.BloomMediumHorizontalColor).Texture,
                frameTargets.GetTarget(SystemRenderResourceId.BloomMediumBlurredColor), frameRadius,
                frameKernelPairs, GpuSubpassMarker, SystemRenderSubpass.BloomMediumVerticalBlur))
            frameMedium = frameTargets.GetTarget(SystemRenderResourceId.BloomMediumBlurredColor).Texture;
    }

    private void DrawWideHorizontal(PostProcessContext value)
    {
        if (frameBase != null && frameExtracted && frameTargets != null)
            wideHorizontal = wideBlur.DrawHorizontalTo(
                frameTargets.GetTarget(SystemRenderResourceId.BloomExtractColor).Texture,
                frameTargets.GetTarget(SystemRenderResourceId.BloomWideHorizontalColor), frameRadius,
                frameKernelPairs, GpuSubpassMarker, SystemRenderSubpass.BloomWideHorizontalBlur);
    }

    private void DrawWideVertical(PostProcessContext value)
    {
        if (wideHorizontal && frameTargets != null && wideBlur.DrawVerticalTo(
                frameTargets.GetTarget(SystemRenderResourceId.BloomWideHorizontalColor).Texture,
                frameTargets.GetTarget(SystemRenderResourceId.BloomWideBlurredColor), frameRadius,
                frameKernelPairs, GpuSubpassMarker, SystemRenderSubpass.BloomWideVerticalBlur))
            frameWide = frameTargets.GetTarget(SystemRenderResourceId.BloomWideBlurredColor).Texture;
    }

    private void Publish(ref PostProcessContext value)
    {
        value.BloomTexture = frameBase;
        value.BloomMediumTexture = frameBase == null ? null : frameMedium ?? frameBase;
        value.BloomWideTexture = frameBase == null ? null : frameWide ?? frameBase;
        value.BloomMediumWeight = frameMedium != null ? (frameWide != null ? 0.30f : 0.40f) : 0f;
        value.BloomWideWeight = frameWide != null ? (frameMedium != null ? 0.20f : 0.25f) : 0f;
        const PostProcessResource bloomResources = PostProcessResource.BloomBase |
            PostProcessResource.BloomMedium | PostProcessResource.BloomWide;
        value.AvailableResources &= ~bloomResources;
        if (frameBase != null)
            value.AvailableResources |= bloomResources;
    }

    private BloomLayers? Process(Texture2D source, float threshold, float radius, float resolutionScale,
        int kernelPairs)
    {
        radius = float.IsFinite(radius) ? System.Math.Clamp(radius, 0.25f, 4f) : 1f;
        var targetWidth = CalculateBloomExtractExtent(source.Width);
        var targetHeight = CalculateBloomExtractExtent(source.Height);
        var scale = NormalizeResolutionScale(resolutionScale);
        if (failed && (width != targetWidth || height != targetHeight || targetResolutionScale != scale))
            failed = false;
        if (failed)
            return null;
        if (!EnsureFrameTargets(source, scale))
            return null;

        width = targetWidth;
        height = targetHeight;
        targetResolutionScale = scale;
        var extractTarget = frameTargets!.GetTarget(SystemRenderResourceId.BloomExtractColor);

        try
        {
            GpuSubpassMarker?.Invoke(SystemRenderSubpass.BloomExtract, SystemRenderSubpassEvent.Begin);
            var extractionSucceeded = false;
            try
            {
                Draw(context.BloomExtractShader, source, extractTarget, new Vector4(
                    1f / source.Width, 1f / source.Height, threshold, 0.5f));
                extractionSucceeded = true;
            }
            finally
            {
                GpuSubpassMarker?.Invoke(SystemRenderSubpass.BloomExtract,
                    extractionSucceeded ? SystemRenderSubpassEvent.End : SystemRenderSubpassEvent.Abort);
            }
        }
        catch (System.Exception ex) when (ex is System.InvalidOperationException or System.NotSupportedException)
        {
            FailExtraction($"Bloom rendering failed; continuing without bloom. {ex.Message}");
            return null;
        }

        var baseHorizontalTarget = frameTargets.GetTarget(SystemRenderResourceId.BloomHorizontalColor);
        var baseOutputTarget = frameTargets.GetTarget(SystemRenderResourceId.BloomBlurredColor);
        if (!blur.DrawHorizontalTo(extractTarget.Texture, baseHorizontalTarget, radius, kernelPairs,
                GpuSubpassMarker) ||
            !blur.DrawVerticalTo(baseHorizontalTarget.Texture, baseOutputTarget, radius, kernelPairs,
                GpuSubpassMarker))
            return null;
        var baseLayer = baseOutputTarget.Texture;

        var mediumHorizontalTarget = frameTargets.GetTarget(SystemRenderResourceId.BloomMediumHorizontalColor);
        var mediumOutputTarget = frameTargets.GetTarget(SystemRenderResourceId.BloomMediumBlurredColor);
        Texture2D? mediumLayer = null;
        if (mediumBlur.DrawHorizontalTo(extractTarget.Texture, mediumHorizontalTarget, radius, kernelPairs,
                GpuSubpassMarker, SystemRenderSubpass.BloomMediumHorizontalBlur) &&
            mediumBlur.DrawVerticalTo(mediumHorizontalTarget.Texture, mediumOutputTarget, radius, kernelPairs,
                GpuSubpassMarker, SystemRenderSubpass.BloomMediumVerticalBlur))
            mediumLayer = mediumOutputTarget.Texture;

        var wideHorizontalTarget = frameTargets.GetTarget(SystemRenderResourceId.BloomWideHorizontalColor);
        var wideOutputTarget = frameTargets.GetTarget(SystemRenderResourceId.BloomWideBlurredColor);
        Texture2D? wideLayer = null;
        if (wideBlur.DrawHorizontalTo(extractTarget.Texture, wideHorizontalTarget, radius, kernelPairs,
                GpuSubpassMarker, SystemRenderSubpass.BloomWideHorizontalBlur) &&
            wideBlur.DrawVerticalTo(wideHorizontalTarget.Texture, wideOutputTarget, radius, kernelPairs,
                GpuSubpassMarker, SystemRenderSubpass.BloomWideVerticalBlur))
            wideLayer = wideOutputTarget.Texture;

        // Keep the remaining pyramid normalized if a smaller target cannot be allocated.
        var mediumWeight = mediumLayer != null ? (wideLayer != null ? 0.30f : 0.40f) : 0f;
        var wideWeight = wideLayer != null ? (mediumLayer != null ? 0.20f : 0.25f) : 0f;
        return new BloomLayers(baseLayer, mediumLayer ?? baseLayer, wideLayer ?? baseLayer,
            mediumWeight, wideWeight);
    }

    internal static int CalculateBloomExtractExtent(int sourceExtent) =>
        System.Math.Max(1, sourceExtent / 4 + (sourceExtent % 4 == 0 ? 0 : 1));

    private void Draw(Shader shader, Texture2D source, RenderTarget2D target, Vector4 parameters)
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
        try
        {
            context.RenderTarget = target;
            context.PushViewport(0, 0, width, height);
            viewportPushed = true;
            scissorPushed = context.PushScissor(new Rectangle(0, 0, width, height), false);
            context.DepthEnabled = false;
            context.DepthWrite = false;
            context.ColorWrite = true;
            context.Cull = false;
            context.StencilEnabled = false;
            context.BlendMode = BlendMode.Opaque;
            context.Textures[0] = source;
            context.Samplers[0] = new SamplerState(TextureFiltering.Linear, WrapMode.ClampToEdge, WrapMode.ClampToEdge);
            shader.SetUniformBlock(3, ref parameters);
            context.Shader = shader;
            context.Apply();
            context.FullScreenTriangle.Draw(PrimitiveTypes.TriangleList, 1);
        }
        finally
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
    }

    private void DisposeTargets()
    {
        var targets = frameTargets;
        frameTargets = null;
        if (targets != null)
            context.RetireAfterFrame(targets.Dispose);
    }

    public void Dispose() => DisposeTargets();
}
