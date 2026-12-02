using System;

namespace LibreLancer.Graphics;

/// <summary>Stable logical identities for resources used by the system render graph.</summary>
public enum SystemRenderResourceId
{
    SceneColor,
    SceneDepth,
    PresentationColor,
    SmaaEdges,
    SmaaWeights,
    SmaaStencil,
    SmaaLookupTextures,
    SmaaDepth,
    SceneStencil,
    ShadowDepth,
    BloomExtractColor,
    BloomHorizontalColor,
    BloomBlurredColor,
    BloomMediumHorizontalColor,
    BloomMediumBlurredColor,
    BloomWideHorizontalColor,
    BloomWideBlurredColor,
    SampleableSceneDepth,
    FrameState,
    ResolvedSceneColor,
    PostProcessColor,
    SsaoOutputColor,
    AntialiasHdrResolveColor,
    AntialiasLdrResolveColor,
    AntialiasToneMappedLdrColor,
    AntialiasSceneColor,
    AntialiasSceneDepth,
    AntialiasMultisampleSceneColor
}

/// <summary>
/// A set of typed logical resource identities. Legacy flag masks remain available
/// at renderer call sites while allocation metadata migrates to resource IDs.
/// </summary>
public readonly struct SystemRenderResourceSet : IEquatable<SystemRenderResourceSet>
{
    private readonly ulong bits;

    private SystemRenderResourceSet(ulong bits) => this.bits = bits;

    public static SystemRenderResourceSet Empty => default;

    public static SystemRenderResourceSet FromIds(params SystemRenderResourceId[] resources)
    {
        ArgumentNullException.ThrowIfNull(resources);
        var result = Empty;
        foreach (var resource in resources)
            result = result.Add(resource);
        return result;
    }

    public static SystemRenderResourceSet FromMask(SystemRenderResource resources)
    {
        var remaining = (uint)resources;
        var result = Empty;
        foreach (var resource in SystemRenderResourceCatalog.Resources)
        {
            var mask = SystemRenderResourceCatalog.ToMask(resource);
            if ((remaining & (uint)mask) == 0)
                continue;
            result = result.Add(resource);
            remaining &= ~(uint)mask;
        }
        if (remaining != 0)
            throw new ArgumentOutOfRangeException(nameof(resources), resources,
                $"Unknown render-resource mask bits 0x{remaining:x8}.");
        return result;
    }

    public SystemRenderResource ToMask()
    {
        var result = SystemRenderResource.None;
        foreach (var resource in SystemRenderResourceCatalog.Resources)
            if (Contains(resource))
                result |= SystemRenderResourceCatalog.ToMask(resource);
        return result;
    }

    public bool Contains(SystemRenderResourceId resource)
    {
        Validate(resource);
        return (bits & (1UL << (int)resource)) != 0;
    }

    public SystemRenderResourceSet Add(SystemRenderResourceId resource)
    {
        Validate(resource);
        return new SystemRenderResourceSet(bits | (1UL << (int)resource));
    }

    public SystemRenderResourceSet Union(SystemRenderResourceSet other) =>
        new(bits | other.bits);

    public SystemRenderResourceSet Except(SystemRenderResourceSet other) =>
        new(bits & ~other.bits);

    public bool IsSubsetOf(SystemRenderResourceSet other) => (bits & ~other.bits) == 0;

    public bool IsEmpty => bits == 0;

    public bool Equals(SystemRenderResourceSet other) => bits == other.bits;
    public override bool Equals(object? obj) => obj is SystemRenderResourceSet other && Equals(other);
    public override int GetHashCode() => bits.GetHashCode();
    public static bool operator ==(SystemRenderResourceSet left, SystemRenderResourceSet right) => left.Equals(right);
    public static bool operator !=(SystemRenderResourceSet left, SystemRenderResourceSet right) => !left.Equals(right);

    public override string ToString() => ToMask().ToString();

    private static void Validate(SystemRenderResourceId resource)
    {
        if ((uint)resource >= (uint)SystemRenderResourceCatalog.Count)
            throw new ArgumentOutOfRangeException(nameof(resource), resource, "Unknown render-resource ID.");
    }
}

public static class SystemRenderResourceCatalog
{
    private static readonly SystemRenderResourceId[] resources = Enum.GetValues<SystemRenderResourceId>();

    public static ReadOnlySpan<SystemRenderResourceId> Resources => resources;
    public static int Count => resources.Length;

    public static SystemRenderResource ToMask(SystemRenderResourceId resource) => resource switch
    {
        SystemRenderResourceId.SceneColor => SystemRenderResource.SceneColor,
        SystemRenderResourceId.SceneDepth => SystemRenderResource.SceneDepth,
        SystemRenderResourceId.PresentationColor => SystemRenderResource.PresentationColor,
        SystemRenderResourceId.SmaaEdges => SystemRenderResource.SmaaEdges,
        SystemRenderResourceId.SmaaWeights => SystemRenderResource.SmaaWeights,
        SystemRenderResourceId.SmaaStencil => SystemRenderResource.SmaaStencil,
        SystemRenderResourceId.SmaaLookupTextures => SystemRenderResource.SmaaLookupTextures,
        SystemRenderResourceId.SmaaDepth => SystemRenderResource.SmaaDepth,
        SystemRenderResourceId.SceneStencil => SystemRenderResource.SceneStencil,
        SystemRenderResourceId.ShadowDepth => SystemRenderResource.ShadowDepth,
        SystemRenderResourceId.BloomExtractColor => SystemRenderResource.BloomExtractColor,
        SystemRenderResourceId.BloomHorizontalColor => SystemRenderResource.BloomHorizontalColor,
        SystemRenderResourceId.BloomBlurredColor => SystemRenderResource.BloomBlurredColor,
        SystemRenderResourceId.BloomMediumHorizontalColor => SystemRenderResource.BloomMediumHorizontalColor,
        SystemRenderResourceId.BloomMediumBlurredColor => SystemRenderResource.BloomMediumBlurredColor,
        SystemRenderResourceId.BloomWideHorizontalColor => SystemRenderResource.BloomWideHorizontalColor,
        SystemRenderResourceId.BloomWideBlurredColor => SystemRenderResource.BloomWideBlurredColor,
        SystemRenderResourceId.SampleableSceneDepth => SystemRenderResource.SampleableSceneDepth,
        SystemRenderResourceId.FrameState => SystemRenderResource.FrameState,
        SystemRenderResourceId.ResolvedSceneColor => SystemRenderResource.ResolvedSceneColor,
        SystemRenderResourceId.PostProcessColor => SystemRenderResource.PostProcessColor,
        SystemRenderResourceId.SsaoOutputColor => SystemRenderResource.SsaoOutputColor,
        SystemRenderResourceId.AntialiasHdrResolveColor => SystemRenderResource.AntialiasHdrResolveColor,
        SystemRenderResourceId.AntialiasLdrResolveColor => SystemRenderResource.AntialiasLdrResolveColor,
        SystemRenderResourceId.AntialiasToneMappedLdrColor => SystemRenderResource.AntialiasToneMappedLdrColor,
        SystemRenderResourceId.AntialiasSceneColor => SystemRenderResource.AntialiasSceneColor,
        SystemRenderResourceId.AntialiasSceneDepth => SystemRenderResource.AntialiasSceneDepth,
        SystemRenderResourceId.AntialiasMultisampleSceneColor =>
            SystemRenderResource.AntialiasMultisampleSceneColor,
        _ => throw new ArgumentOutOfRangeException(nameof(resource), resource, "Unknown render-resource ID.")
    };
}
