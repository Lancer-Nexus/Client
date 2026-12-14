using System;

namespace LibreLancer.Graphics;

public enum SystemRenderResourceOwner
{
    None,
    FrameTargetProvider,
    Renderer,
    AssetManager
}

public enum SystemRenderResourceExtentKind
{
    None,
    Framebuffer,
    Presentation,
    ShadowAtlas,
    BloomQuarter,
    BloomScaled,
    AssetDefined
}

public enum SystemRenderResourceAspect
{
    None,
    Color,
    Depth,
    Stencil
}

[Flags]
public enum SystemRenderResourceUsage
{
    None = 0,
    ColorAttachment = 1 << 0,
    DepthStencilAttachment = 1 << 1,
    Sampled = 1 << 2,
    ResolveSource = 1 << 3,
    ResolveDestination = 1 << 4,
    PresentationOutput = 1 << 5
}

public enum SystemRenderResourceResolveBehavior
{
    None,
    ConfigurationDependent,
    ColorResolveSource,
    ColorResolveDestination
}

/// <summary>
/// Declarative requirements for one logical resource. Extents and formats can
/// remain mode-dependent until a renderer backend resolves the active targets.
/// </summary>
public readonly record struct SystemRenderResourceDescription(
    SystemRenderResourceId Id,
    SystemRenderResourceOwner Owner,
    SystemRenderResourceExtentKind Extent,
    SystemRenderResourceAspect Aspect,
    SystemRenderResourceUsage Usage,
    SystemRenderAttachmentFormat? Format,
    SystemRenderSampleCount? Samples,
    SystemRenderResourceResolveBehavior Resolve,
    float ScaleMultiplier = 1f,
    int BackingCount = 1);

/// <summary>Source-verified, backend-neutral resource requirements for the forward renderer.</summary>
public static class SystemRenderResourceMetadata
{
    private static readonly SystemRenderResourceDescription[] descriptions =
    [
        Describe(SystemRenderResourceId.SceneColor, SystemRenderResourceOwner.FrameTargetProvider,
            SystemRenderResourceExtentKind.Framebuffer, SystemRenderResourceAspect.Color,
            SystemRenderResourceUsage.ColorAttachment | SystemRenderResourceUsage.Sampled |
            SystemRenderResourceUsage.ResolveSource, SystemRenderAttachmentFormat.ActiveTarget,
            SystemRenderSampleCount.ModeSelected, SystemRenderResourceResolveBehavior.ConfigurationDependent),
        Describe(SystemRenderResourceId.SceneDepth, SystemRenderResourceOwner.FrameTargetProvider,
            SystemRenderResourceExtentKind.Framebuffer, SystemRenderResourceAspect.Depth,
            SystemRenderResourceUsage.DepthStencilAttachment, SystemRenderAttachmentFormat.ActiveTarget,
            SystemRenderSampleCount.ModeSelected),
        Describe(SystemRenderResourceId.PresentationColor, SystemRenderResourceOwner.FrameTargetProvider,
            SystemRenderResourceExtentKind.Presentation, SystemRenderResourceAspect.Color,
            SystemRenderResourceUsage.ColorAttachment | SystemRenderResourceUsage.ResolveDestination |
            SystemRenderResourceUsage.PresentationOutput, SystemRenderAttachmentFormat.CallerDefined,
            SystemRenderSampleCount.Single, SystemRenderResourceResolveBehavior.ColorResolveDestination),
        Describe(SystemRenderResourceId.SmaaEdges, SystemRenderResourceOwner.Renderer,
            SystemRenderResourceExtentKind.Framebuffer, SystemRenderResourceAspect.Color,
            SystemRenderResourceUsage.ColorAttachment | SystemRenderResourceUsage.Sampled,
            SystemRenderAttachmentFormat.Bgra8, SystemRenderSampleCount.Single),
        Describe(SystemRenderResourceId.SmaaWeights, SystemRenderResourceOwner.Renderer,
            SystemRenderResourceExtentKind.Framebuffer, SystemRenderResourceAspect.Color,
            SystemRenderResourceUsage.ColorAttachment | SystemRenderResourceUsage.Sampled,
            SystemRenderAttachmentFormat.Bgra8, SystemRenderSampleCount.Single),
        Describe(SystemRenderResourceId.SmaaStencil, SystemRenderResourceOwner.Renderer,
            SystemRenderResourceExtentKind.Framebuffer, SystemRenderResourceAspect.Stencil,
            SystemRenderResourceUsage.DepthStencilAttachment,
            SystemRenderAttachmentFormat.Depth24Stencil8, SystemRenderSampleCount.Single),
        Describe(SystemRenderResourceId.SmaaLookupTextures, SystemRenderResourceOwner.AssetManager,
            SystemRenderResourceExtentKind.AssetDefined, SystemRenderResourceAspect.Color,
            SystemRenderResourceUsage.Sampled, null, SystemRenderSampleCount.Single,
            backingCount: 2),
        Describe(SystemRenderResourceId.SmaaDepth, SystemRenderResourceOwner.Renderer,
            SystemRenderResourceExtentKind.Framebuffer, SystemRenderResourceAspect.Depth,
            SystemRenderResourceUsage.DepthStencilAttachment,
            SystemRenderAttachmentFormat.Depth24Stencil8, SystemRenderSampleCount.Single),
        Describe(SystemRenderResourceId.SceneStencil, SystemRenderResourceOwner.FrameTargetProvider,
            SystemRenderResourceExtentKind.Framebuffer, SystemRenderResourceAspect.Stencil,
            SystemRenderResourceUsage.DepthStencilAttachment,
            SystemRenderAttachmentFormat.ActiveTarget, SystemRenderSampleCount.ModeSelected),
        Describe(SystemRenderResourceId.ShadowDepth, SystemRenderResourceOwner.Renderer,
            SystemRenderResourceExtentKind.ShadowAtlas, SystemRenderResourceAspect.Depth,
            SystemRenderResourceUsage.DepthStencilAttachment | SystemRenderResourceUsage.Sampled,
            SystemRenderAttachmentFormat.DepthTexture, SystemRenderSampleCount.Single),
        Describe(SystemRenderResourceId.BloomExtractColor, SystemRenderResourceOwner.Renderer,
            SystemRenderResourceExtentKind.BloomQuarter, SystemRenderResourceAspect.Color,
            SystemRenderResourceUsage.ColorAttachment | SystemRenderResourceUsage.Sampled,
            SystemRenderAttachmentFormat.HdrBlendable, SystemRenderSampleCount.Single),
        Describe(SystemRenderResourceId.BloomHorizontalColor, SystemRenderResourceOwner.Renderer,
            SystemRenderResourceExtentKind.BloomScaled, SystemRenderResourceAspect.Color,
            SystemRenderResourceUsage.ColorAttachment | SystemRenderResourceUsage.Sampled,
            SystemRenderAttachmentFormat.HdrBlendable, SystemRenderSampleCount.Single),
        Describe(SystemRenderResourceId.BloomBlurredColor, SystemRenderResourceOwner.Renderer,
            SystemRenderResourceExtentKind.BloomScaled, SystemRenderResourceAspect.Color,
            SystemRenderResourceUsage.ColorAttachment | SystemRenderResourceUsage.Sampled,
            SystemRenderAttachmentFormat.HdrBlendable, SystemRenderSampleCount.Single),
        Describe(SystemRenderResourceId.BloomMediumHorizontalColor, SystemRenderResourceOwner.Renderer,
            SystemRenderResourceExtentKind.BloomScaled, SystemRenderResourceAspect.Color,
            SystemRenderResourceUsage.ColorAttachment | SystemRenderResourceUsage.Sampled,
            SystemRenderAttachmentFormat.HdrBlendable, SystemRenderSampleCount.Single,
            scaleMultiplier: 0.5f),
        Describe(SystemRenderResourceId.BloomMediumBlurredColor, SystemRenderResourceOwner.Renderer,
            SystemRenderResourceExtentKind.BloomScaled, SystemRenderResourceAspect.Color,
            SystemRenderResourceUsage.ColorAttachment | SystemRenderResourceUsage.Sampled,
            SystemRenderAttachmentFormat.HdrBlendable, SystemRenderSampleCount.Single,
            scaleMultiplier: 0.5f),
        Describe(SystemRenderResourceId.BloomWideHorizontalColor, SystemRenderResourceOwner.Renderer,
            SystemRenderResourceExtentKind.BloomScaled, SystemRenderResourceAspect.Color,
            SystemRenderResourceUsage.ColorAttachment | SystemRenderResourceUsage.Sampled,
            SystemRenderAttachmentFormat.HdrBlendable, SystemRenderSampleCount.Single,
            scaleMultiplier: 0.25f),
        Describe(SystemRenderResourceId.BloomWideBlurredColor, SystemRenderResourceOwner.Renderer,
            SystemRenderResourceExtentKind.BloomScaled, SystemRenderResourceAspect.Color,
            SystemRenderResourceUsage.ColorAttachment | SystemRenderResourceUsage.Sampled,
            SystemRenderAttachmentFormat.HdrBlendable, SystemRenderSampleCount.Single,
            scaleMultiplier: 0.25f),
        Describe(SystemRenderResourceId.SampleableSceneDepth, SystemRenderResourceOwner.Renderer,
            SystemRenderResourceExtentKind.Framebuffer, SystemRenderResourceAspect.Depth,
            SystemRenderResourceUsage.DepthStencilAttachment | SystemRenderResourceUsage.Sampled,
            SystemRenderAttachmentFormat.DepthTexture, SystemRenderSampleCount.Single),
        new(SystemRenderResourceId.FrameState, SystemRenderResourceOwner.None,
            SystemRenderResourceExtentKind.None, SystemRenderResourceAspect.None,
            SystemRenderResourceUsage.None, null, null, SystemRenderResourceResolveBehavior.None),
        Describe(SystemRenderResourceId.ResolvedSceneColor, SystemRenderResourceOwner.FrameTargetProvider,
            SystemRenderResourceExtentKind.Framebuffer, SystemRenderResourceAspect.Color,
            SystemRenderResourceUsage.ColorAttachment | SystemRenderResourceUsage.Sampled |
            SystemRenderResourceUsage.ResolveDestination, SystemRenderAttachmentFormat.CallerDefined,
            SystemRenderSampleCount.Single, SystemRenderResourceResolveBehavior.ColorResolveDestination),
        Describe(SystemRenderResourceId.PostProcessColor, SystemRenderResourceOwner.FrameTargetProvider,
            SystemRenderResourceExtentKind.Framebuffer, SystemRenderResourceAspect.Color,
            SystemRenderResourceUsage.Sampled | SystemRenderResourceUsage.ColorAttachment,
            SystemRenderAttachmentFormat.ActiveTarget, SystemRenderSampleCount.Single,
            SystemRenderResourceResolveBehavior.ConfigurationDependent),
        Describe(SystemRenderResourceId.SsaoOutputColor, SystemRenderResourceOwner.Renderer,
            SystemRenderResourceExtentKind.Framebuffer, SystemRenderResourceAspect.Color,
            SystemRenderResourceUsage.ColorAttachment | SystemRenderResourceUsage.Sampled,
            SystemRenderAttachmentFormat.SceneCompatibleColor, SystemRenderSampleCount.Single),
        Describe(SystemRenderResourceId.AntialiasHdrResolveColor, SystemRenderResourceOwner.Renderer,
            SystemRenderResourceExtentKind.Framebuffer, SystemRenderResourceAspect.Color,
            SystemRenderResourceUsage.ColorAttachment | SystemRenderResourceUsage.Sampled |
            SystemRenderResourceUsage.ResolveDestination,
            SystemRenderAttachmentFormat.HdrBlendable, SystemRenderSampleCount.Single,
            SystemRenderResourceResolveBehavior.ColorResolveDestination),
        Describe(SystemRenderResourceId.AntialiasLdrResolveColor, SystemRenderResourceOwner.Renderer,
            SystemRenderResourceExtentKind.Framebuffer, SystemRenderResourceAspect.Color,
            SystemRenderResourceUsage.ColorAttachment | SystemRenderResourceUsage.Sampled |
            SystemRenderResourceUsage.ResolveDestination,
            SystemRenderAttachmentFormat.Bgra8, SystemRenderSampleCount.Single,
            SystemRenderResourceResolveBehavior.ColorResolveDestination),
        Describe(SystemRenderResourceId.AntialiasToneMappedLdrColor, SystemRenderResourceOwner.Renderer,
            SystemRenderResourceExtentKind.Framebuffer, SystemRenderResourceAspect.Color,
            SystemRenderResourceUsage.ColorAttachment | SystemRenderResourceUsage.Sampled,
            SystemRenderAttachmentFormat.Bgra8, SystemRenderSampleCount.Single),
        Describe(SystemRenderResourceId.AntialiasSceneColor, SystemRenderResourceOwner.Renderer,
            SystemRenderResourceExtentKind.Framebuffer, SystemRenderResourceAspect.Color,
            SystemRenderResourceUsage.ColorAttachment | SystemRenderResourceUsage.Sampled,
            SystemRenderAttachmentFormat.SceneCompatibleColor, SystemRenderSampleCount.Single),
        Describe(SystemRenderResourceId.AntialiasSceneDepth, SystemRenderResourceOwner.Renderer,
            SystemRenderResourceExtentKind.Framebuffer, SystemRenderResourceAspect.Depth,
            SystemRenderResourceUsage.DepthStencilAttachment,
            SystemRenderAttachmentFormat.Depth24, SystemRenderSampleCount.Single),
        Describe(SystemRenderResourceId.AntialiasMultisampleSceneColor, SystemRenderResourceOwner.Renderer,
            SystemRenderResourceExtentKind.Framebuffer, SystemRenderResourceAspect.Color,
            SystemRenderResourceUsage.ColorAttachment | SystemRenderResourceUsage.ResolveSource,
            SystemRenderAttachmentFormat.MultisampleColor, SystemRenderSampleCount.ModeSelected,
            SystemRenderResourceResolveBehavior.ColorResolveSource)
    ];

    static SystemRenderResourceMetadata()
    {
        if (descriptions.Length != SystemRenderResourceCatalog.Count)
            throw new InvalidOperationException("Every render resource must have exactly one metadata declaration.");
        for (var i = 0; i < descriptions.Length; i++)
        {
            if ((int)descriptions[i].Id != i)
                throw new InvalidOperationException("Render-resource metadata must match the stable ID order.");
            Validate(descriptions[i]);
        }
    }

    public static ReadOnlySpan<SystemRenderResourceDescription> All => descriptions;

    public static SystemRenderResourceDescription Get(SystemRenderResourceId id)
    {
        if ((uint)id >= (uint)descriptions.Length)
            throw new ArgumentOutOfRangeException(nameof(id), id, "Unknown render-resource ID.");
        return descriptions[(int)id];
    }

    private static SystemRenderResourceDescription Describe(
        SystemRenderResourceId id,
        SystemRenderResourceOwner owner,
        SystemRenderResourceExtentKind extent,
        SystemRenderResourceAspect aspect,
        SystemRenderResourceUsage usage,
        SystemRenderAttachmentFormat? format,
        SystemRenderSampleCount? samples,
        SystemRenderResourceResolveBehavior resolve = SystemRenderResourceResolveBehavior.None,
        float scaleMultiplier = 1f,
        int backingCount = 1) =>
        new(id, owner, extent, aspect, usage, format, samples, resolve, scaleMultiplier, backingCount);

    private static void Validate(SystemRenderResourceDescription description)
    {
        if (description.Id == SystemRenderResourceId.FrameState)
        {
            if (description.Owner != SystemRenderResourceOwner.None ||
                description.Extent != SystemRenderResourceExtentKind.None ||
                description.Aspect != SystemRenderResourceAspect.None ||
                description.Usage != SystemRenderResourceUsage.None ||
                description.Format != null || description.Samples != null ||
                description.Resolve != SystemRenderResourceResolveBehavior.None)
                throw new InvalidOperationException("FrameState is a graph token, not a GPU allocation.");
            return;
        }

        if (description.Owner == SystemRenderResourceOwner.None ||
            description.Extent == SystemRenderResourceExtentKind.None ||
            description.Aspect == SystemRenderResourceAspect.None ||
            description.Usage == SystemRenderResourceUsage.None ||
            description.BackingCount < 1 || !float.IsFinite(description.ScaleMultiplier) ||
            description.ScaleMultiplier <= 0)
            throw new InvalidOperationException($"Render resource '{description.Id}' has incomplete allocation metadata.");

        if (description.Extent == SystemRenderResourceExtentKind.BloomScaled &&
            description.ScaleMultiplier is not (1f or 0.5f or 0.25f))
            throw new InvalidOperationException($"Bloom resource '{description.Id}' has an unsupported scale multiplier.");
        if (description.Extent != SystemRenderResourceExtentKind.BloomScaled &&
            description.ScaleMultiplier != 1f)
            throw new InvalidOperationException($"Render resource '{description.Id}' has an unexpected scale multiplier.");
        if (description.Owner == SystemRenderResourceOwner.AssetManager &&
            description.Extent != SystemRenderResourceExtentKind.AssetDefined)
            throw new InvalidOperationException("Imported render resources must use asset-defined extents.");
        if (description.Owner != SystemRenderResourceOwner.AssetManager && description.Format == null)
            throw new InvalidOperationException($"Owned render resource '{description.Id}' requires a format constraint.");
    }
}
