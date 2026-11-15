using System;
using LibreLancer.Graphics;

namespace LibreLancer.Render;

internal readonly record struct AntialiasTargetAllocationResult(
    AntialiasTarget? Target,
    bool HdrAllocationFailed,
    bool SsaoAllocationFailed);

/// <summary>Retries optional antialias targets without SSAO and then without HDR.</summary>
internal static class AntialiasTargetFallback
{
    public static AntialiasTargetAllocationResult Create(
        RenderContext context,
        int width,
        int height,
        AntialiasMode mode,
        bool hdrRequested,
        bool ssaoRequested,
        Func<RenderContext, int, int, AntialiasMode, bool, bool, AntialiasTarget> createTarget,
        Action<string, Exception>? logFallback = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(createTarget);

        var hdrFailed = false;
        var ssaoFailed = false;

        bool IsAllocationFailure(Exception exception) => exception is
            InvalidOperationException or NotSupportedException or RenderResourceAllocationException;

        AntialiasTargetAllocationResult Result(AntialiasTarget? target) =>
            new(target, hdrFailed, ssaoFailed);

        AntialiasTarget Create(bool hdr, bool ssao) =>
            createTarget(context, width, height, mode, hdr, ssao);

        try
        {
            return Result(Create(hdrRequested, ssaoRequested));
        }
        catch (Exception exception) when ((hdrRequested || ssaoRequested) && IsAllocationFailure(exception))
        {
            if (ssaoRequested)
            {
                ssaoFailed = true;
                logFallback?.Invoke("SSAO targets are unavailable; continuing without SSAO.", exception);
                if (mode == AntialiasMode.None && !hdrRequested)
                    return Result(null);

                try
                {
                    return Result(Create(hdrRequested, false));
                }
                catch (Exception fallbackException) when (hdrRequested && IsAllocationFailure(fallbackException))
                {
                    hdrFailed = true;
                    logFallback?.Invoke("HDR render targets are unavailable; using the LDR renderer.",
                        fallbackException);
                    return Result(mode == AntialiasMode.None ? null : Create(false, false));
                }
            }

            hdrFailed = true;
            logFallback?.Invoke("HDR render targets are unavailable; using the LDR renderer.", exception);
            return Result(mode == AntialiasMode.None ? null : Create(false, false));
        }
    }
}
