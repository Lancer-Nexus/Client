using System;

namespace LibreLancer.Graphics;

/// <summary>One logical resource's inclusive interval in a compiled frame graph.</summary>
public readonly record struct SystemRenderResourceLifetime(
    SystemRenderResourceId Resource,
    int FirstUse,
    int LastUse,
    string FirstNode,
    string LastNode,
    bool IsExternal,
    bool IsConditional,
    SystemRenderResourceDescription Description);

/// <summary>
/// Conservative lifetime analysis for a compiled render graph. It reports
/// safe alias candidates but does not allocate or bind GPU resources.
/// </summary>
public sealed class SystemRenderResourceLifetimePlan
{
    private readonly SystemRenderResourceLifetime[] lifetimes;

    internal SystemRenderResourceLifetimePlan(SystemRenderResourceLifetime[] lifetimes) =>
        this.lifetimes = lifetimes;

    public ReadOnlySpan<SystemRenderResourceLifetime> Lifetimes => lifetimes;

    public bool TryGet(SystemRenderResourceId resource, out SystemRenderResourceLifetime lifetime)
    {
        foreach (var item in lifetimes)
        {
            if (item.Resource != resource)
                continue;
            lifetime = item;
            return true;
        }
        lifetime = default;
        return false;
    }

    /// <summary>Whether a resource is eligible for a renderer-owned transient allocation.</summary>
    public bool CanAllocateTransient(SystemRenderResourceId resource, bool includeConditional = false) =>
        TryGet(resource, out var lifetime) && !lifetime.IsExternal &&
        (includeConditional || !lifetime.IsConditional) &&
        CanBeTransient(lifetime.Description);

    /// <summary>
    /// Returns true only when two distinct, renderer-owned resources have
    /// identical declared allocation requirements and disjoint lifetimes.
    /// </summary>
    public bool CanAlias(SystemRenderResourceId first, SystemRenderResourceId second,
        bool includeConditional = false)
    {
        if (first == second || !TryGet(first, out var a) || !TryGet(second, out var b))
            return false;
        if (!CanAllocateTransient(first, includeConditional) ||
            !CanAllocateTransient(second, includeConditional))
            return false;
        if (!SameAllocationRequirements(a.Description, b.Description))
            return false;
        if (GetAuxiliaryAttachments(first) != GetAuxiliaryAttachments(second))
            return false;
        return a.LastUse < b.FirstUse || b.LastUse < a.FirstUse;
    }

    private static bool CanBeTransient(SystemRenderResourceDescription description)
    {
        if (description.Owner != SystemRenderResourceOwner.Renderer ||
            description.Resolve is not (SystemRenderResourceResolveBehavior.None or
                SystemRenderResourceResolveBehavior.ColorResolveDestination or
                SystemRenderResourceResolveBehavior.ColorResolveSource) ||
            description.BackingCount != 1)
            return false;

        var colorTarget = description.Aspect == SystemRenderResourceAspect.Color &&
            (description.Usage & SystemRenderResourceUsage.ColorAttachment) != 0 &&
            description.Resolve is SystemRenderResourceResolveBehavior.None or
                SystemRenderResourceResolveBehavior.ColorResolveDestination or
                SystemRenderResourceResolveBehavior.ColorResolveSource &&
            description.Extent is SystemRenderResourceExtentKind.Framebuffer or
                SystemRenderResourceExtentKind.BloomQuarter or SystemRenderResourceExtentKind.BloomScaled;
        var sampleableDepthTarget = description.Aspect == SystemRenderResourceAspect.Depth &&
            (description.Usage & (SystemRenderResourceUsage.DepthStencilAttachment |
                                  SystemRenderResourceUsage.Sampled)) ==
            (SystemRenderResourceUsage.DepthStencilAttachment | SystemRenderResourceUsage.Sampled) &&
            description.Format == SystemRenderAttachmentFormat.DepthTexture &&
            description.Extent is SystemRenderResourceExtentKind.Framebuffer or
                SystemRenderResourceExtentKind.ShadowAtlas;
        return colorTarget || sampleableDepthTarget;
    }

    private static bool SameAllocationRequirements(SystemRenderResourceDescription a,
        SystemRenderResourceDescription b) =>
        a.Owner == b.Owner && a.Extent == b.Extent && a.Aspect == b.Aspect &&
        a.Usage == b.Usage && a.Format == b.Format && a.Samples == b.Samples &&
        a.Resolve == b.Resolve && a.ScaleMultiplier == b.ScaleMultiplier &&
        a.BackingCount == b.BackingCount;

    private static (SystemRenderResource Depth, SystemRenderResource Stencil)
        GetAuxiliaryAttachments(SystemRenderResourceId resource)
    {
        var colorMask = SystemRenderResourceCatalog.ToMask(resource);
        var depth = SystemRenderResource.None;
        var stencil = SystemRenderResource.None;
        foreach (var pass in Enum.GetValues<SystemRenderSubpass>())
        {
            var descriptor = SystemRenderPasses.GetSubpass(pass);
            if (descriptor.Color?.Resource != colorMask)
                continue;
            depth |= descriptor.Depth?.Resource ?? SystemRenderResource.None;
            stencil |= descriptor.Stencil?.Resource ?? SystemRenderResource.None;
        }
        return (depth, stencil);
    }
}
