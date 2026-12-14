using System;
using System.Numerics;

namespace LibreLancer.Render;

internal static class SunLensFlareMath
{
    public static bool TryProject(Vector3 position, ICamera camera, out Vector4 clip, out Vector2 ndc)
    {
        clip = Vector4.Transform(new Vector4(position, 1), camera.ViewProjection);
        ndc = default;
        if (!float.IsFinite(clip.X) || !float.IsFinite(clip.Y) || !float.IsFinite(clip.Z) ||
            !float.IsFinite(clip.W) || clip.W <= 0.0001f)
            return false;

        ndc = new Vector2(clip.X / clip.W, clip.Y / clip.W);
        return float.IsFinite(ndc.X) && float.IsFinite(ndc.Y);
    }

    public static bool TryGetBeadPosition(Vector4 sunClip, float position, ICamera camera, out Vector3 world)
    {
        world = default;
        if (!float.IsFinite(position) || !Matrix4x4.Invert(camera.ViewProjection, out var inverseViewProjection))
            return false;

        var x = sunClip.X / sunClip.W;
        var y = sunClip.Y / sunClip.W;
        var beadClip = new Vector4(
            x * (1 - 3 * position) * sunClip.W,
            y * (1 - 3 * position) * sunClip.W,
            sunClip.Z,
            sunClip.W);
        var projected = Vector4.Transform(beadClip, inverseViewProjection);
        if (!float.IsFinite(projected.W) || Math.Abs(projected.W) <= 0.0001f)
            return false;

        world = new Vector3(projected.X, projected.Y, projected.Z) / projected.W;
        return float.IsFinite(world.X) && float.IsFinite(world.Y) && float.IsFinite(world.Z);
    }

    public static float GetRadiusPixels(float projectedSunRadius, int minRadius, int maxRadius,
        float visibility, float beadRadiusScale, float radiusScale = 1)
    {
        if (!float.IsFinite(projectedSunRadius) || !float.IsFinite(visibility) ||
            !float.IsFinite(beadRadiusScale) || beadRadiusScale <= 0 ||
            !float.IsFinite(radiusScale))
            return 0;

        var min = Math.Max(0, minRadius);
        var max = Math.Max(min, maxRadius);
        var clampedSunRadius = Math.Clamp(projectedSunRadius, min, max);
        var fade = Math.Clamp(visibility, 0, 1);
        var easedVisibility = 1 - (1 - fade) * (1 - fade);
        return clampedSunRadius * easedVisibility * radiusScale * beadRadiusScale;
    }

    public static float QuantizeColorByte(float value)
    {
        if (!float.IsFinite(value))
            return 0;
        return MathF.Round(Math.Clamp(value, 0, 1) * 255) / 255f;
    }

    public static float GetScreenCenterFade(Vector2 ndc, int width, int height)
    {
        if (width <= 0 || height <= 0 || !float.IsFinite(ndc.X) || !float.IsFinite(ndc.Y))
            return 0;

        var x = ndc.X * width * 0.5f;
        var y = ndc.Y * height * 0.5f;
        var threshold = width * 0.1f;
        return Math.Clamp((x * x + y * y) / (threshold * threshold), 0, 1);
    }
}
