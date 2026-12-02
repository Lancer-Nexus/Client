// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.Numerics;
using LibreLancer.Graphics.Backends;

namespace LibreLancer.Graphics;

public class AntialiasTarget : RenderTarget
{
    public int Width { get; private set; }
    public int Height { get; private set; }
    public AntialiasMode Mode { get; private set; }
    public bool HdrOutputEnabled { get; }
    public bool SsaoEnabled { get; }
    public Texture2D? SmaaInputTextureForSmoke => smaa?.Texture;
    internal Texture2D? SmaaEdgesTextureForSmoke => smaaEdges?.Texture;
    internal Texture2D? SmaaBlendTextureForSmoke => smaaBlend?.Texture;
    public RenderTarget2D? SsaoDepthTarget => ssaoDepthTargets?
        .GetTarget(SystemRenderResourceId.SampleableSceneDepth);
    public Matrix4x4 SsaoInverseProjection { get; set; } = Matrix4x4.Identity;
    public float SsaoProjectionY { get; set; } = 1f;
    public float SsaoRadius { get; set; } = 3f;
    public float SsaoStrength { get; set; } = 1.1f;
    public float SsaoBias { get; set; } = 0.025f;
    public float HdrExposure { get; set; }
    public bool BloomEnabled { get; set; }
    public float BloomThreshold { get; set; } = 1f;
    public float BloomStrength { get; set; } = 0.18f;
    public float BloomRadius { get; set; } = 1f;
    public float BloomResolutionScale { get; set; } = 1f;
    public int BloomKernelPairs { get; set; } = 2;
    public Action<SystemRenderSubpass, SystemRenderSubpassEvent>? GpuSubpassMarker { get; set; }
    public int Samples => msaa?.Samples ?? 1;
    public SystemRenderAttachmentFormat MultisampleStorageFormat => msaa?.RequestedColorFormat switch
    {
        MultisampleColorFormat.Rgba8 => SystemRenderAttachmentFormat.Rgba8,
        MultisampleColorFormat.Rgba16Float => SystemRenderAttachmentFormat.Rgba16Float,
        MultisampleColorFormat.RgbaImplementationDefined =>
            SystemRenderAttachmentFormat.RgbaImplementationDefined,
        _ => SystemRenderAttachmentFormat.MultisampleColor
    };
    public long EstimatedMemoryBytes => (msaaTargets?.EstimatedMemoryBytes ?? 0) +
        (postProcess?.EstimatedMemoryBytes ?? 0) +
        (sceneTargets?.EstimatedMemoryBytes ?? 0) +
        (smaaResourceTargets?.EstimatedMemoryBytes ?? 0) +
        (antialiasOutputTargets?.EstimatedMemoryBytes ?? 0) +
        (ssaoDepthTargets?.EstimatedMemoryBytes ?? 0);
    public long EstimatedBloomPassMemoryBytes => postProcess?.BloomMemoryBytes ?? 0;
    public long EstimatedToneMapOutputMemoryBytes => ldrToneMapped?.EstimatedMemoryBytes ?? 0;

    private IMultisampleTarget? msaa;
    private RenderTarget2D? smaa;
    private RenderTarget2D? smaaEdges;
    private RenderTarget2D? smaaBlend;
    private RenderTarget2D? hdrScene;
    private RenderTarget2D? hdrResolve;
    private RenderTarget2D? ldrToneMapped;
    private RenderTarget2D? ldrScene;
    private RenderTarget2D? ldrResolve;
    private SystemRenderResourceTargetSet? ssaoDepthTargets;
    private SystemRenderResourceTargetSet? msaaTargets;
    private SystemRenderResourceTargetSet? antialiasOutputTargets;
    private PostProcessPipeline? postProcess;
    private SystemRenderResourceTargetSet? smaaResourceTargets;
    private DepthBuffer? depthStencil;
    private RenderContext renderContext;
    private readonly RenderResourceScope ownedResources = new();
    private SystemRenderResourceTargetSet? sceneTargets;

    public AntialiasTarget(RenderContext renderContext, int width, int height, AntialiasMode mode,
        bool hdrOutput = false, bool ssao = false)
    {
        this.renderContext = renderContext;
        Width = width;
        Height = height;
        Mode = mode;
        HdrOutputEnabled = hdrOutput;
        SsaoEnabled = ssao;
        try
        {
            if (ssao)
                ssaoDepthTargets = ownedResources.Own(CreateSsaoDepthTargets(renderContext, width, height));
            if (mode == AntialiasMode.None && hdrOutput)
            {
                sceneTargets = ownedResources.Own(CreateAntialiasSceneTarget(
                    renderContext, width, height, SurfaceFormat.HdrBlendable));
                hdrScene = sceneTargets.GetTarget(SystemRenderResourceId.AntialiasSceneColor);
                Target = hdrScene.Target;
            }
            else if (mode >= AntialiasMode.MSAA2x)
            {
                var samples = mode switch
                {
                    AntialiasMode.MSAA4x => 4,
                    AntialiasMode.MSAA8x => 8,
                    _ => 2
                };
                msaaTargets = ownedResources.Own(CreateAntialiasMultisampleTarget(
                    renderContext, width, height, samples,
                    hdrOutput ? SurfaceFormat.HdrBlendable : SurfaceFormat.Bgra8));
                msaa = msaaTargets.GetMultisampleTarget(
                    SystemRenderResourceId.AntialiasMultisampleSceneColor);
                Target = msaa;
            }
            else if (mode == AntialiasMode.None)
            {
                if (!ssao)
                    throw new ArgumentException("An offscreen target is only needed for HDR or SSAO when antialiasing is disabled.", nameof(mode));
                sceneTargets = ownedResources.Own(CreateAntialiasSceneTarget(
                    renderContext, width, height, SurfaceFormat.Bgra8));
                ldrScene = sceneTargets.GetTarget(SystemRenderResourceId.AntialiasSceneColor);
                Target = ldrScene.Target;
            }
            else
            {
                sceneTargets = ownedResources.Own(CreateAntialiasSceneTarget(renderContext, width, height,
                    hdrOutput ? SurfaceFormat.HdrBlendable : SurfaceFormat.Bgra8));
                smaa = sceneTargets.GetTarget(SystemRenderResourceId.AntialiasSceneColor);
                smaaResourceTargets = ownedResources.Own(
                    CreateSmaaResourceTargets(renderContext, width, height));
                smaaEdges = smaaResourceTargets.GetTarget(SystemRenderResourceId.SmaaEdges);
                smaaBlend = smaaResourceTargets.GetTarget(SystemRenderResourceId.SmaaWeights);
                depthStencil = smaaResourceTargets.GetDepthBuffer(SystemRenderResourceId.SmaaDepth);
                Target = smaa.Target;
            }
            var needsHdrResolve = msaa != null && hdrOutput;
            var needsLdrResolve = msaa != null && !hdrOutput && ssao;
            var needsLdrToneMap = mode is >= AntialiasMode.SMAALow and <= AntialiasMode.SMAAUltra && hdrOutput;
            if (needsHdrResolve || needsLdrResolve || needsLdrToneMap)
            {
                antialiasOutputTargets = ownedResources.Own(CreateAntialiasOutputTargets(
                    renderContext, width, height, needsHdrResolve, needsLdrResolve, needsLdrToneMap));
                if (needsHdrResolve)
                    hdrResolve = antialiasOutputTargets.GetTarget(SystemRenderResourceId.AntialiasHdrResolveColor);
                if (needsLdrResolve)
                    ldrResolve = antialiasOutputTargets.GetTarget(SystemRenderResourceId.AntialiasLdrResolveColor);
                if (needsLdrToneMap)
                    ldrToneMapped = antialiasOutputTargets.GetTarget(
                        SystemRenderResourceId.AntialiasToneMappedLdrColor);
            }
            ValidateAttachmentContracts();
            var hasSmaa = mode is >= AntialiasMode.SMAALow and <= AntialiasMode.SMAAUltra;
            if (hdrOutput || hasSmaa || ssao)
            {
                var smaaPass = hasSmaa
                    ? new SmaaPostProcessPass(renderContext, mode, width, height, smaaEdges!, smaaBlend!)
                    : null;
                postProcess = ownedResources.Own(new PostProcessPipeline(renderContext, hdrOutput, smaaPass,
                    ssao, SsaoDepthTarget?.Texture, hdrOutput ? SurfaceFormat.HdrBlendable : SurfaceFormat.Bgra8));
            }
        }
        catch (Exception constructionError)
        {
            try
            {
                Dispose();
            }
            catch (Exception disposalError)
            {
                throw new AggregateException(
                    "Antialias target construction failed and partial resources could not all be released.",
                    constructionError, disposalError);
            }
            throw;
        }
    }

    internal static SystemRenderResourceTargetSet CreateAntialiasSceneTarget(
        RenderContext renderContext, int width, int height, SurfaceFormat sceneFormat)
    {
        var graph = new SystemRenderPassGraph();
        var descriptor = SystemRenderPasses.GetSubpass(SystemRenderSubpass.AntialiasSceneTarget);
        graph.AddResourceAction(descriptor.Name, static () => { }, descriptor.Reads, descriptor.Writes,
            descriptor.OptionalReads, SystemRenderResource.None, 0);
        var allocations = SystemRenderResourceAllocationPlan.Create(graph.AnalyzeResourceLifetimes());
        var extents = new SystemRenderResourceExtentContext(width, height, width, height, 1, 1);
        return SystemRenderResourceTargetSet.Create(renderContext, allocations, extents,
            targetCreated: null, allocationFailure: null,
            formatOverride: id => id == SystemRenderResourceId.AntialiasSceneColor ? sceneFormat : null);
    }

    internal static SystemRenderResourceTargetSet CreateAntialiasMultisampleTarget(
        RenderContext renderContext, int width, int height, int samples, SurfaceFormat sceneFormat)
    {
        var graph = new SystemRenderPassGraph();
        var resource = SystemRenderResource.AntialiasMultisampleSceneColor;
        graph.AddResourceAction("Antialias multisample scene", static () => { },
            SystemRenderResource.None, resource, SystemRenderResource.None,
            SystemRenderResource.None, 0);
        graph.AddResourceAction("Antialias multisample resolve", static () => { }, resource,
            SystemRenderResource.None, SystemRenderResource.None,
            SystemRenderResource.None, 1);
        var allocations = SystemRenderResourceAllocationPlan.Create(graph.AnalyzeResourceLifetimes());
        var extents = new SystemRenderResourceExtentContext(width, height, width, height, 1, 1);
        return SystemRenderResourceTargetSet.Create(renderContext, allocations, extents,
            targetCreated: null, allocationFailure: null,
            formatOverride: id => id == SystemRenderResourceId.AntialiasMultisampleSceneColor
                ? sceneFormat
                : null,
            sampleCountOverride: id => id == SystemRenderResourceId.AntialiasMultisampleSceneColor
                ? samples
                : null);
    }

    internal static SystemRenderResourceTargetSet CreateAntialiasOutputTargets(
        RenderContext renderContext, int width, int height,
        bool hdrResolve, bool ldrResolve, bool ldrToneMap)
    {
        var graph = new SystemRenderPassGraph();
        var priority = 0;
        if (hdrResolve)
            graph.AddResourceAction("HDR MSAA resolve target", static () => { },
                SystemRenderResource.None, SystemRenderResource.AntialiasHdrResolveColor,
                SystemRenderResource.None, SystemRenderResource.None, priority++);
        if (ldrResolve)
            graph.AddResourceAction("LDR MSAA resolve target", static () => { },
                SystemRenderResource.None, SystemRenderResource.AntialiasLdrResolveColor,
                SystemRenderResource.None, SystemRenderResource.None, priority++);
        if (ldrToneMap)
            graph.AddResourceAction("LDR tone-map target", static () => { },
                SystemRenderResource.None, SystemRenderResource.AntialiasToneMappedLdrColor,
                SystemRenderResource.None, SystemRenderResource.None, priority++);
        var retainedOutputs = SystemRenderResource.None;
        if (hdrResolve)
            retainedOutputs |= SystemRenderResource.AntialiasHdrResolveColor;
        if (ldrResolve)
            retainedOutputs |= SystemRenderResource.AntialiasLdrResolveColor;
        if (ldrToneMap)
            retainedOutputs |= SystemRenderResource.AntialiasToneMappedLdrColor;
        if (retainedOutputs != SystemRenderResource.None)
            graph.AddResourceAction("Antialias output target retention", static () => { },
                retainedOutputs, SystemRenderResource.None, SystemRenderResource.None,
                SystemRenderResource.None, priority);
        var allocations = SystemRenderResourceAllocationPlan.Create(
            graph.AnalyzeResourceLifetimes(), includeConditional: true);
        var extents = new SystemRenderResourceExtentContext(width, height, width, height, 1, 1);
        return SystemRenderResourceTargetSet.Create(renderContext, allocations, extents);
    }

    private static SystemRenderResourceTargetSet CreateSmaaResourceTargets(
        RenderContext renderContext, int width, int height)
    {
        var graph = new SystemRenderPassGraph();
        var passes = new[]
        {
            SystemRenderSubpass.SmaaEdgeDetection,
            SystemRenderSubpass.SmaaBlendWeights,
            SystemRenderSubpass.SmaaNeighborhoodBlend
        };
        for (var i = 0; i < passes.Length; i++)
        {
            var descriptor = SystemRenderPasses.GetSubpass(passes[i]);
            graph.AddResourceAction(descriptor.Name, () => { }, descriptor.Reads, descriptor.Writes,
                descriptor.OptionalReads, SystemRenderResource.None, i);
        }
        var external = SystemRenderResource.PostProcessColor | SystemRenderResource.SmaaLookupTextures |
                       SystemRenderResource.PresentationColor;
        var allocations = SystemRenderResourceAllocationPlan.Create(graph.AnalyzeResourceLifetimes(external));
        var extents = new SystemRenderResourceExtentContext(width, height, width, height, 1, 1);
        return SystemRenderResourceTargetSet.Create(renderContext, allocations, extents);
    }

    private static SystemRenderResourceTargetSet CreateSsaoDepthTargets(
        RenderContext renderContext, int width, int height)
    {
        var graph = new SystemRenderPassGraph();
        graph.AddPass(SystemRenderPass.SsaoDepthPrepass, static () => { });
        var allocations = SystemRenderResourceAllocationPlan.Create(
            graph.AnalyzeResourceLifetimes(), includeConditional: true);
        var extents = new SystemRenderResourceExtentContext(width, height, width, height, 1, 1);
        return SystemRenderResourceTargetSet.Create(renderContext, allocations, extents);
    }

    private void ValidateAttachmentContracts()
    {
        var expectedSceneFormat = HdrOutputEnabled ? SurfaceFormat.HdrBlendable : SurfaceFormat.Bgra8;
        if (Mode == AntialiasMode.None)
        {
            if (msaa != null || (HdrOutputEnabled && hdrScene?.Texture.Format != SurfaceFormat.HdrBlendable) ||
                (!HdrOutputEnabled && (!SsaoEnabled || ldrScene?.Texture.Format != SurfaceFormat.Bgra8)) ||
                !ActiveTargetMatches(expectedSceneFormat))
                throw new InvalidOperationException("HDR scene target does not satisfy its attachment contract.");
            return;
        }
        if (msaa != null)
        {
            var resolve = SystemRenderPasses.GetSubpass(SystemRenderSubpass.MsaaColorResolve);
            var expectedSamples = Mode switch
            {
                AntialiasMode.MSAA4x => 4,
                AntialiasMode.MSAA8x => 8,
                _ => 2
            };
            var sourceColor = resolve.SourceColor;
            var storageFormat = MultisampleStorageFormat;
            var supportedStorageFormat = storageFormat is
                SystemRenderAttachmentFormat.MultisampleColor or
                SystemRenderAttachmentFormat.Rgba8 or
                SystemRenderAttachmentFormat.Rgba16Float or
                SystemRenderAttachmentFormat.RgbaImplementationDefined;
            if (resolve.Color?.Format != SystemRenderAttachmentFormat.CallerDefined ||
                sourceColor?.Format != SystemRenderAttachmentFormat.MultisampleColor ||
                sourceColor?.Samples != SystemRenderSampleCount.ModeSelected ||
                resolve.SourceDepth != null || !supportedStorageFormat ||
                (HdrOutputEnabled != (storageFormat == SystemRenderAttachmentFormat.Rgba16Float)) ||
                (HdrOutputEnabled && hdrResolve?.Texture.Format != SurfaceFormat.HdrBlendable) ||
                (SsaoEnabled && (SsaoDepthTarget?.Texture.Format != SurfaceFormat.Depth ||
                    (!HdrOutputEnabled && ldrResolve?.Texture.Format != SurfaceFormat.Bgra8))) ||
                !msaa.HasColor || !msaa.HasDepth ||
                (msaa.ColorFormat is { } actualMsaaFormat && actualMsaaFormat != expectedSceneFormat) ||
                !ActiveTargetMatches(expectedSceneFormat) ||
                msaa.RequestedDepthBits != 24 ||
                msaa.Samples != expectedSamples || msaa.Width != Width || msaa.Height != Height ||
                msaa.HasStencil)
                throw new InvalidOperationException("MSAA target does not satisfy its resolve contract.");
            return;
        }

        var edges = SystemRenderPasses.GetSubpass(SystemRenderSubpass.SmaaEdgeDetection);
        var weights = SystemRenderPasses.GetSubpass(SystemRenderSubpass.SmaaBlendWeights);
        if (smaa == null || smaaEdges == null || smaaBlend == null || depthStencil == null ||
            (SsaoEnabled && SsaoDepthTarget?.Texture.Format != SurfaceFormat.Depth) ||
            edges.Color?.Format != SystemRenderAttachmentFormat.Bgra8 ||
            weights.Color?.Format != SystemRenderAttachmentFormat.Bgra8 ||
            edges.Stencil?.Format != SystemRenderAttachmentFormat.Depth24Stencil8 ||
            weights.Stencil?.Format != SystemRenderAttachmentFormat.Depth24Stencil8 ||
            smaaEdges.Texture.Format != SurfaceFormat.Bgra8 ||
            smaaBlend.Texture.Format != SurfaceFormat.Bgra8 ||
            smaa.Texture.Format != (HdrOutputEnabled ? SurfaceFormat.HdrBlendable : SurfaceFormat.Bgra8) ||
            !smaaEdges.HasColor || !smaaEdges.HasDepth || !smaaEdges.HasStencil ||
            !smaaBlend.HasColor || !smaaBlend.HasDepth || !smaaBlend.HasStencil ||
            !ActiveTargetMatches(expectedSceneFormat) ||
            (HdrOutputEnabled && ldrToneMapped?.Texture.Format != SurfaceFormat.Bgra8) ||
            smaaEdges.Width != Width || smaaEdges.Height != Height ||
            smaaBlend.Width != Width || smaaBlend.Height != Height ||
            !ReferenceEquals(smaaEdges.DepthBuffer, depthStencil) ||
            !ReferenceEquals(smaaBlend.DepthBuffer, depthStencil) || !depthStencil.HasStencil)
            throw new InvalidOperationException("SMAA targets do not satisfy their attachment contracts.");
    }

    private bool ActiveTargetMatches(SurfaceFormat expectedColorFormat) =>
        Target is { HasColor: true, HasDepth: true } activeTarget &&
        (activeTarget.ColorFormat == null || activeTarget.ColorFormat == expectedColorFormat);

    private void BeginGpuSubpass(SystemRenderSubpass pass) =>
        GpuSubpassMarker?.Invoke(pass, SystemRenderSubpassEvent.Begin);
    private void EndGpuSubpass(SystemRenderSubpass pass, bool succeeded) =>
        GpuSubpassMarker?.Invoke(pass, succeeded ? SystemRenderSubpassEvent.End : SystemRenderSubpassEvent.Abort);

    /// <summary>
    /// Adds resolve and post-process work to the SystemRenderer frame graph so its
    /// scheduler orders these actions together with the scene passes.
    /// </summary>
    public void AddFrameGraphActions(SystemRenderPassGraph graph, RenderTarget? outputTarget,
        Func<Point> outputOffset, Action restoreAaViewport, int priorityBase)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(outputOffset);
        ArgumentNullException.ThrowIfNull(restoreAaViewport);

        var hasPostProcess = postProcess != null;
        var resolveName = "MSAA resolve output";
        if (msaa != null)
        {
            var resolveWrites = SystemRenderResource.ResolvedSceneColor;
            if (!hasPostProcess)
                resolveWrites |= SystemRenderResource.PresentationColor;
            graph.AddResourceAction(resolveName, () =>
            {
                restoreAaViewport();
                BeginGpuSubpass(SystemRenderSubpass.MsaaColorResolve);
                var succeeded = false;
                try
                {
                    if (hasPostProcess)
                    {
                        if (HdrOutputEnabled)
                            msaa.BlitToRenderTarget(hdrResolve!.Backing);
                        else
                            msaa.BlitToRenderTarget(ldrResolve!.Backing);
                    }
                    else if (outputTarget == null)
                    {
                        msaa.BlitToScreen(outputOffset());
                    }
                    else
                    {
                        msaa.BlitToRenderTarget(((RenderTarget2D)outputTarget).Backing);
                    }
                    succeeded = true;
                }
                finally
                {
                    EndGpuSubpass(SystemRenderSubpass.MsaaColorResolve, succeeded);
                }
            }, reads: SystemRenderResource.SceneColor,
                writes: resolveWrites,
                optionalReads: SystemRenderResource.None,
                optionalWrites: SystemRenderResource.None,
                priority: priorityBase);
        }

        if (postProcess != null)
        {
            Texture2D source = msaa != null
                ? HdrOutputEnabled ? hdrResolve!.Texture : ldrResolve!.Texture
                : Mode == AntialiasMode.None
                    ? ldrScene?.Texture ?? hdrScene?.Texture ?? throw new InvalidOperationException(
                        "The offscreen scene texture is unavailable for post-processing.")
                    : smaa!.Texture;
            var inputResource = msaa != null
                ? SystemRenderResource.ResolvedSceneColor
                : SystemRenderResource.SceneColor;
            postProcess.AddToFrameGraph(graph,
                () =>
                {
                    if (msaa == null)
                        restoreAaViewport();
                    return CreatePostProcessContext(source, outputTarget, Width, Height, outputOffset());
                },
                inputResource,
                checked(priorityBase + (msaa != null ? 1 : 0)),
                "Post-process");

            if (!postProcess.HasPresentationOutputStage)
            {
                graph.AddResourceAction("Post-process output publish", () => { },
                    reads: SystemRenderResource.PostProcessColor,
                    writes: SystemRenderResource.PresentationColor,
                    optionalReads: SystemRenderResource.None,
                    optionalWrites: SystemRenderResource.None,
                    priority: checked(priorityBase + 90));
            }
        }

        graph.AddResourceAction("Antialias output restore", () => renderContext.RenderTarget = outputTarget,
            reads: SystemRenderResource.PresentationColor,
            writes: SystemRenderResource.None,
            optionalReads: SystemRenderResource.None,
            optionalWrites: SystemRenderResource.None,
            priority: checked(priorityBase + 100));
    }

    public void BlitToScreen(Point offset)
    {
        if (Mode == AntialiasMode.None && ldrScene != null)
        {
            RunPostProcess(ldrScene.Texture, null, Width, Height, offset);
            return;
        }
        if (Mode == AntialiasMode.None && hdrScene != null)
        {
            RunPostProcess(hdrScene.Texture, null, Width, Height, offset);
            return;
        }
        if (msaa != null)
        {
            BeginGpuSubpass(SystemRenderSubpass.MsaaColorResolve);
            var succeeded = false;
            try
            {
                if (HdrOutputEnabled)
                    msaa.BlitToRenderTarget(hdrResolve!.Backing);
                else if (SsaoEnabled)
                    msaa.BlitToRenderTarget(ldrResolve!.Backing);
                else
                    msaa.BlitToScreen(offset);
                succeeded = true;
            }
            finally { EndGpuSubpass(SystemRenderSubpass.MsaaColorResolve, succeeded); }
            if (HdrOutputEnabled)
                RunPostProcess(hdrResolve!.Texture, null, Width, Height, offset);
            else if (SsaoEnabled)
                RunPostProcess(ldrResolve!.Texture, null, Width, Height, offset);
        }
        else
        {
            RunPostProcess(smaa!.Texture, null, Width, Height, offset);
        }
    }

    public void BlitToRenderTarget(RenderTarget2D rTarget)
    {
        if (Mode == AntialiasMode.None && ldrScene != null)
        {
            RunPostProcess(ldrScene.Texture, rTarget, Width, Height, Point.Zero);
            return;
        }
        if (Mode == AntialiasMode.None && hdrScene != null)
        {
            RunPostProcess(hdrScene.Texture, rTarget, Width, Height, Point.Zero);
            return;
        }
        if (msaa != null)
        {
            BeginGpuSubpass(SystemRenderSubpass.MsaaColorResolve);
            var succeeded = false;
            try
            {
                if (HdrOutputEnabled)
                    msaa.BlitToRenderTarget(hdrResolve!.Backing);
                else if (SsaoEnabled)
                    msaa.BlitToRenderTarget(ldrResolve!.Backing);
                else
                    msaa.BlitToRenderTarget(rTarget.Backing);
                succeeded = true;
            }
            finally { EndGpuSubpass(SystemRenderSubpass.MsaaColorResolve, succeeded); }
            if (HdrOutputEnabled)
                RunPostProcess(hdrResolve!.Texture, rTarget, Width, Height, Point.Zero);
            else if (SsaoEnabled)
                RunPostProcess(ldrResolve!.Texture, rTarget, Width, Height, Point.Zero);
        }
        else
        {
            RunPostProcess(smaa!.Texture, rTarget, Width, Height, Point.Zero);
        }
    }

    private void RunPostProcess(Texture2D source, RenderTarget? target, int width, int height, Point offset)
    {
        if (postProcess == null)
            throw new InvalidOperationException("Post-processing was not initialized for this target.");
        var context = CreatePostProcessContext(source, target, width, height, offset);
        postProcess.Execute(ref context);
    }

    private PostProcessContext CreatePostProcessContext(Texture2D source, RenderTarget? target,
        int width, int height, Point offset) => new()
        {
            AvailableResources = PostProcessResource.CurrentColor |
                (SsaoDepthTarget?.Texture != null ? PostProcessResource.SceneDepth : PostProcessResource.None),
            Graphics = renderContext,
            Source = source,
            SceneDepth = SsaoDepthTarget?.Texture,
            SsaoInverseProjection = SsaoInverseProjection,
            SsaoProjectionY = SsaoProjectionY,
            SsaoRadius = SsaoRadius,
            SsaoStrength = SsaoStrength,
            SsaoBias = SsaoBias,
            Target = target,
            ToneMapIntermediateTarget = HdrOutputEnabled &&
                Mode is >= AntialiasMode.SMAALow and <= AntialiasMode.SMAAUltra ? ldrToneMapped : null,
            Width = width,
            Height = height,
            Offset = offset,
            BloomEnabled = BloomEnabled,
            HdrExposure = HdrExposure,
            BloomThreshold = BloomThreshold,
            BloomStrength = BloomStrength,
            BloomRadius = BloomRadius,
            BloomResolutionScale = BloomResolutionScale,
            BloomKernelPairs = BloomKernelPairs,
            GpuSubpassMarker = GpuSubpassMarker
        };

    public override void Dispose()
    {
        ownedResources.Dispose();
    }
}
