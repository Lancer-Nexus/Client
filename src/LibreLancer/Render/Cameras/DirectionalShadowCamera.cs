// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.Numerics;

namespace LibreLancer.Render.Cameras;

/// <summary>
/// Fits an orthographic camera to the visible camera frustum for a directional
/// light. This provides stable light-space bounds for a shadow-map pass.
/// </summary>
public sealed class DirectionalShadowCamera : ICamera
{
    private Matrix4x4 view;
    private Matrix4x4 projection;
    private Matrix4x4 viewProjection;
    private BoundingFrustum frustum;

    public Matrix4x4 ViewProjection => viewProjection;
    public Matrix4x4 Projection => projection;
    public Matrix4x4 View => view;
    public Vector3 Position { get; private set; }

    /// <summary>
    /// Fits this camera to a distance-limited slice of <paramref name="source"/>.
    /// <paramref name="lightDirection"/> follows the RenderLight convention:
    /// it points from the directional light toward the scene.
    /// </summary>
    public bool Fit(ICamera source, Vector3 lightDirection, float maxDistance,
        int mapResolution, float xyPadding = 0, float depthPadding = 100) =>
        Fit(source, lightDirection, maxDistance, mapResolution, xyPadding, depthPadding, out _);

    public bool Fit(ICamera source, Vector3 lightDirection, float maxDistance,
        int mapResolution, float xyPadding, float depthPadding, out string failureReason)
    {
        failureReason = "invalid fit input";
        if (source == null || !IsFinite(lightDirection) || lightDirection.LengthSquared() < 1e-8f ||
            !float.IsFinite(maxDistance) || maxDistance <= 0 || mapResolution <= 0 ||
            !float.IsFinite(xyPadding) || xyPadding < 0 ||
            !float.IsFinite(depthPadding) || depthPadding < 0)
            return false;

        if (!Matrix4x4.Invert(source.ViewProjection, out var inverseViewProjection))
        {
            failureReason = "source view-projection is not invertible";
            return false;
        }

        Span<Vector3> corners = stackalloc Vector3[8];
        var cornerIndex = 0;
        for (var y = -1; y <= 1; y += 2)
        for (var x = -1; x <= 1; x += 2)
        {
            if (!TryUnproject(new Vector3(x, y, 0), inverseViewProjection, out var near))
            {
                failureReason = $"camera near-plane corner ({x},{y}) cannot be unprojected";
                return false;
            }
            if (!TryUnproject(new Vector3(x, y, 0.5f), inverseViewProjection, out var rayPoint))
            {
                failureReason = $"camera middle-depth corner ({x},{y}) cannot be unprojected";
                return false;
            }

            // The far clip point can have a homogeneous W close to zero for the
            // game's 10,000,000-unit camera range. A middle-depth sample gives a
            // stable ray direction; the far point is used only if it is finite.
            var ray = rayPoint - source.Position;
            var rayLength = ray.Length();
            if (!float.IsFinite(rayLength) || rayLength < 1e-5f)
            {
                failureReason = $"camera frustum corner ({x},{y}) has invalid ray length {rayLength}";
                return false;
            }

            ray /= rayLength;
            var nearDistance = Math.Max(0, Vector3.Dot(near - source.Position, ray));
            var farDistance = maxDistance;
            if (TryUnproject(new Vector3(x, y, 1), inverseViewProjection, out var far))
            {
                var cameraFarDistance = Vector3.Dot(far - source.Position, ray);
                if (float.IsFinite(cameraFarDistance) && cameraFarDistance > nearDistance)
                    farDistance = Math.Min(maxDistance, cameraFarDistance);
            }
            if (farDistance <= nearDistance)
            {
                failureReason = $"camera frustum corner ({x},{y}) has empty distance slice ({nearDistance:F3}..{farDistance:F3})";
                return false;
            }

            corners[cornerIndex++] = source.Position + ray * nearDistance;
            corners[cornerIndex++] = source.Position + ray * farDistance;
        }

        var center = Vector3.Zero;
        foreach (var corner in corners)
            center += corner;
        center /= corners.Length;

        var direction = Vector3.Normalize(lightDirection);
        var radius = 0f;
        foreach (var corner in corners)
            radius = Math.Max(radius, Vector3.Distance(center, corner));
        // Keep the light view's XY origin fixed in world space. Following the
        // camera center here would cancel projection-center texel snapping and
        // make the shadow map slide continuously as the camera moves.
        var centerAlongLight = Vector3.Dot(center, direction);
        var eye = direction * (centerAlongLight - radius - depthPadding - 1);
        var up = Math.Abs(Vector3.Dot(direction, Vector3.UnitY)) > 0.98f
            ? Vector3.UnitZ
            : Vector3.UnitY;
        var nextView = Matrix4x4.CreateLookAt(eye, eye + direction, up);

        var min = new Vector3(float.PositiveInfinity);
        var max = new Vector3(float.NegativeInfinity);
        foreach (var corner in corners)
        {
            var lightSpace = Vector3.Transform(corner, nextView);
            min = Vector3.Min(min, lightSpace);
            max = Vector3.Max(max, lightSpace);
        }

        var width = max.X - min.X + 2 * xyPadding;
        var height = max.Y - min.Y + 2 * xyPadding;
        if (!float.IsFinite(width) || !float.IsFinite(height) || width < 1e-4f || height < 1e-4f)
        {
            failureReason = $"fitted light-space bounds are invalid ({width}x{height})";
            return false;
        }

        // Snapping the projection center can move it by half a texel. Reserve
        // one texel on each side so the fitted corners remain inside the map.
        width *= (float)(mapResolution + 2) / mapResolution;
        height *= (float)(mapResolution + 2) / mapResolution;
        var texelX = width / mapResolution;
        var texelY = height / mapResolution;
        var centerX = (min.X + max.X) * 0.5f;
        var centerY = (min.Y + max.Y) * 0.5f;
        centerX = MathF.Round(centerX / texelX) * texelX;
        centerY = MathF.Round(centerY / texelY) * texelY;

        var nearPlane = Math.Max(0.01f, -max.Z - depthPadding);
        var farPlane = -min.Z + depthPadding;
        if (!float.IsFinite(nearPlane) || !float.IsFinite(farPlane) || farPlane <= nearPlane)
        {
            failureReason = $"fitted light-space depth range is invalid ({nearPlane}..{farPlane})";
            return false;
        }

        var nextProjection = Matrix4x4.CreateOrthographicOffCenter(
            centerX - width * 0.5f, centerX + width * 0.5f,
            centerY - height * 0.5f, centerY + height * 0.5f,
            nearPlane, farPlane);
        var nextViewProjection = nextView * nextProjection;
        var nextFrustum = new BoundingFrustum(nextViewProjection);

        view = nextView;
        projection = nextProjection;
        viewProjection = nextViewProjection;
        frustum = nextFrustum;
        Position = eye;
        failureReason = string.Empty;
        return true;
    }

    public bool FrustumCheck(BoundingSphere sphere) => frustum.Intersects(sphere);
    public bool FrustumCheck(BoundingBox box) => frustum.Intersects(box);

    private static bool TryUnproject(Vector3 clip, Matrix4x4 inverseViewProjection, out Vector3 world)
    {
        var result = Vector4.Transform(new Vector4(clip, 1), inverseViewProjection);
        if (!float.IsFinite(result.W) || Math.Abs(result.W) < 1e-7f)
        {
            world = default;
            return false;
        }

        world = new Vector3(result.X, result.Y, result.Z) / result.W;
        return IsFinite(world);
    }

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}
