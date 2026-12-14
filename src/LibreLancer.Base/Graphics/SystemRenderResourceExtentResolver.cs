using System;

namespace LibreLancer.Graphics;

/// <summary>Inputs needed to resolve renderer-owned resource dimensions for a frame.</summary>
public readonly record struct SystemRenderResourceExtentContext(
    int FramebufferWidth,
    int FramebufferHeight,
    int PresentationWidth,
    int PresentationHeight,
    int ShadowMapResolution,
    int ShadowCascadeCount,
    float BloomResolutionScale = 1f);

/// <summary>Concrete width and height resolved from a logical resource's extent expression.</summary>
public readonly record struct SystemRenderResourceDimensions(int Width, int Height);

/// <summary>
/// Resolves abstract extent expressions without creating backend resources. Asset-defined
/// resources and non-GPU graph tokens intentionally have no renderer-resolved dimensions.
/// </summary>
public static class SystemRenderResourceExtentResolver
{
    public static bool TryResolve(
        SystemRenderResourceDescription description,
        SystemRenderResourceExtentContext context,
        out SystemRenderResourceDimensions dimensions)
    {
        dimensions = default;
        switch (description.Extent)
        {
            case SystemRenderResourceExtentKind.Framebuffer:
                dimensions = new SystemRenderResourceDimensions(
                    RequirePositive(context.FramebufferWidth, nameof(context.FramebufferWidth)),
                    RequirePositive(context.FramebufferHeight, nameof(context.FramebufferHeight)));
                break;
            case SystemRenderResourceExtentKind.Presentation:
                dimensions = new SystemRenderResourceDimensions(
                    RequirePositive(context.PresentationWidth, nameof(context.PresentationWidth)),
                    RequirePositive(context.PresentationHeight, nameof(context.PresentationHeight)));
                break;
            case SystemRenderResourceExtentKind.ShadowAtlas:
                var resolution = RequirePositive(context.ShadowMapResolution, nameof(context.ShadowMapResolution));
                var cascades = RequirePositive(context.ShadowCascadeCount, nameof(context.ShadowCascadeCount));
                dimensions = new SystemRenderResourceDimensions(resolution, checked(resolution * cascades));
                break;
            case SystemRenderResourceExtentKind.BloomQuarter:
                dimensions = new SystemRenderResourceDimensions(
                    DivideRoundUp(RequirePositive(context.FramebufferWidth, nameof(context.FramebufferWidth)), 4),
                    DivideRoundUp(RequirePositive(context.FramebufferHeight, nameof(context.FramebufferHeight)), 4));
                break;
            case SystemRenderResourceExtentKind.BloomScaled:
                var width = RequirePositive(context.FramebufferWidth, nameof(context.FramebufferWidth));
                var height = RequirePositive(context.FramebufferHeight, nameof(context.FramebufferHeight));
                var bloomScale = float.IsFinite(context.BloomResolutionScale)
                    ? Math.Clamp(context.BloomResolutionScale, 0.03125f, 1f)
                    : 1f;
                bloomScale = Math.Clamp(bloomScale * description.ScaleMultiplier, 0.03125f, 1f);
                var bloomWidth = DivideRoundUp(width, 4);
                var bloomHeight = DivideRoundUp(height, 4);
                dimensions = new SystemRenderResourceDimensions(
                    Scale(bloomWidth, bloomScale),
                    Scale(bloomHeight, bloomScale));
                break;
            case SystemRenderResourceExtentKind.None:
            case SystemRenderResourceExtentKind.AssetDefined:
                return false;
            default:
                throw new ArgumentOutOfRangeException(nameof(description), description.Extent,
                    "Unknown render-resource extent expression.");
        }

        return true;
    }

    private static int RequirePositive(int value, string name) =>
        value > 0 ? value : throw new ArgumentOutOfRangeException(name, value, "Extent inputs must be positive.");

    private static int DivideRoundUp(int value, int divisor) => value / divisor + (value % divisor == 0 ? 0 : 1);

    private static int Scale(int value, float multiplier) =>
        Math.Max(1, (int)MathF.Round(value * multiplier));
}
