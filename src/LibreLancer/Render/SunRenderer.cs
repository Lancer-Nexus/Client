// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.Collections.Generic;
using System.Buffers;
using System.Globalization;
using BepuUtilities.Collections;
using LibreLancer.Client.Components;
using System.Numerics;
using LibreLancer.Data;
using LibreLancer.Data.GameData.Archetypes;
using LibreLancer.Graphics;
using LibreLancer.Graphics.Vertices;
using LibreLancer.Render.Cameras;
using LibreLancer.Render.Materials;
using LibreLancer.Physics;
using LibreLancer.World;

namespace LibreLancer.Render
{
    public class SunRenderer : ObjectRenderer
	{
        internal readonly record struct VertexLayout(int Center, int Glow, int LensGlow, int Spines);
        private readonly record struct LensFlareDrawCall(SunLensFlareMaterial Material, int Index);

        public Sun Sun { get; private set; }
        private Vector3 pos;
        private SystemRenderer? sysr;
        private int ID;
        private VertexBillboardColor2[]? vertices;

        private SunSpineMaterial spineMaterial = null!;
        private SunRadialMaterial centerMaterial = null!;
        private SunRadialMaterial glowMaterial = null!;
        private SunRadialMaterial? lensGlowMaterial;
        private float lensGlowAlpha;
        private float lensGlowTargetAlpha;
        private float lensFlareProbeVisibility = 1f;
        private float lensFlareProbeTargetVisibility = 1f;
        private readonly float[] lensFlareProbeHistory = new float[25];
        private readonly bool[] lensFlareProbeTargets = new bool[25];
        private readonly bool[] lensFlareProbeActive = new bool[25];
        private int lensFlareProbeRayHitCount;
        private int lensFlareProbeFirstHitIndex = -1;
        private string? lensFlareProbeFirstHitObject;
        private int lensFlareProbeFirstExternalHitIndex = -1;
        private string? lensFlareProbeFirstExternalHitObject;
        private float lensFlareZoneFade;
        private float lensFlareZoneTargetFade;
        private readonly Dictionary<string, SunLensFlareMaterial> lensFlareMaterials = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<LensFlareDrawCall> lensFlareDrawCalls = [];

        private Vector3 genPos;
        private int bufferIndex;

        internal static VertexLayout GetVertexLayout(int firstIndex, bool hasCenter, bool hasLensGlow)
        {
            var index = firstIndex;
            var center = -1;
            if (hasCenter)
            {
                center = index;
                index += 6;
            }

            var glow = index;
            index += 6;

            var lensGlow = -1;
            if (hasLensGlow)
            {
                lensGlow = index;
                index += 6;
            }

            return new VertexLayout(center, glow, lensGlow, index);
        }

		public SunRenderer (Sun sun)
		{
			Sun = sun;
            pos = Vector3.Zero;
            Array.Fill(lensFlareProbeHistory, 1f);
        }

        internal string CaptureProbeSummary()
        {
            var activeCount = 0;
            var rayHitCount = 0;
            for (var i = 0; i < lensFlareProbeActive.Length; i++)
            {
                if (!lensFlareProbeActive[i])
                    continue;
                activeCount++;
                if (!lensFlareProbeTargets[i])
                    rayHitCount++;
            }

            static string F(float value) => value.ToString("0.000", CultureInfo.InvariantCulture);
            return $"{Sun.Nickname}:active={activeCount};rayHits={rayHitCount};" +
                   $"lastRayHits={lensFlareProbeRayHitCount};" +
                   $"targetVisibility={F(lensFlareProbeTargetVisibility)};" +
                   $"visibility={F(lensFlareProbeVisibility)};" +
                   $"firstHitProbe={lensFlareProbeFirstHitIndex};" +
                   $"firstHitObject={lensFlareProbeFirstHitObject ?? "none"};" +
                   $"firstExternalHitProbe={lensFlareProbeFirstExternalHitIndex};" +
                   $"firstExternalHitObject={lensFlareProbeFirstExternalHitObject ?? "none"};" +
                   $"zoneFade={F(lensFlareZoneFade)}";
        }

        private static void AddQuad(VertexBillboardColor2[] vx, ref int i, Vector3 pos, Vector2 size, float angle, Color4 c1, Color4 c2)
        {
            vx[i++] = new VertexBillboardColor2(
                pos, -0.5f * size.X, -0.5f * size.Y, angle,
                c1,c2,
                new Vector2(0, 0)
            );
            vx[i++] = new VertexBillboardColor2(
                pos, 0.5f * size.X, -0.5f * size.Y, angle,
                c1,c2,
                new Vector2(1, 0)
            );
            vx[i++] = new VertexBillboardColor2(
                pos, -0.5f * size.X, 0.5f * size.Y, angle,
                c1,c2,
                new Vector2(0, 1)
            );
            vx[i++] = new VertexBillboardColor2(
                pos, 0.5f * size.X, 0.5f * size.Y, angle,
                c1,c2,
                new Vector2(1, 1)
            );
        }

        private static void FillFlareQuad(Span<VertexBillboardColor2> quad, Vector3 pos, Vector2 size, RectangleF uv, Color4 color)
        {
            quad[0] = new VertexBillboardColor2(pos, -0.5f * size.X, -0.5f * size.Y, 0, color, color, new Vector2(uv.X, uv.Y));
            quad[1] = new VertexBillboardColor2(pos,  0.5f * size.X, -0.5f * size.Y, 0, color, color, new Vector2(uv.X + uv.Width, uv.Y));
            quad[2] = new VertexBillboardColor2(pos, -0.5f * size.X,  0.5f * size.Y, 0, color, color, new Vector2(uv.X, uv.Y + uv.Height));
            quad[3] = new VertexBillboardColor2(pos,  0.5f * size.X,  0.5f * size.Y, 0, color, color, new Vector2(uv.X + uv.Width, uv.Y + uv.Height));
        }

        private static bool IsSunZoneOccluded(ICamera camera, Vector3 sunPosition, SystemRenderer sys)
        {
            // Retail FUN_00511b90 passes camera and sun-center positions directly to IZone.
            // Its two-second radius fade is separate from probe-driven flare visibility.
            foreach (var nebula in sys.StarSystem.Nebulae)
            {
                if (nebula.Zone != null &&
                    nebula.Zone.IntersectsSegment(camera.Position, sunPosition, out _))
                    return true;
            }

            foreach (var asteroidField in sys.StarSystem.AsteroidFields)
            {
                if (asteroidField.Zone != null &&
                    asteroidField.Zone.IntersectsSegment(camera.Position, sunPosition, out _))
                    return true;
            }

            return false;
        }

        private void GetProbeVisibility(ICamera camera, SystemRenderer sys,
            Vector4 sunClip, Vector2 sunNdc, float projectedSunRadius, int probeTier,
            bool[] probeTargets, bool[] probeActive)
        {
            Array.Clear(probeTargets);
            Array.Clear(probeActive);
            lensFlareProbeRayHitCount = 0;
            lensFlareProbeFirstHitIndex = -1;
            lensFlareProbeFirstHitObject = null;
            lensFlareProbeFirstExternalHitIndex = -1;
            lensFlareProbeFirstExternalHitObject = null;
            var physics = sys.World.Physics;
            if (physics == null || !Matrix4x4.Invert(camera.ViewProjection, out var inverseViewProjection))
            {
                Array.Fill(probeTargets, true);
                Array.Fill(probeActive, true);
                return;
            }

            const int radialProbeCount = 12;
            var detailTier = Math.Clamp(probeTier, 0, 5);
            var primaryStride = detailTier switch
            {
                0 => radialProbeCount,
                1 => 4,
                2 or 3 => 2,
                _ => 1
            };
            var includeInterpolatedRing = detailTier >= 3;
            var secondaryStride = detailTier is 3 or 4 ? 2 : 1;
            var primaryProbeCount = detailTier > 0 ? radialProbeCount / primaryStride : 0;
            var secondaryProbeCount = includeInterpolatedRing
                ? radialProbeCount / secondaryStride
                : 0;
            var probeCount = 1 + primaryProbeCount +
                             secondaryProbeCount;
            var rays = new QuickList<RayQuery>(probeCount, physics.BufferPool);
            var hitObjects = ArrayPool<PhysicsObject?>.Shared.Rent(probeCount);
            Span<int> rayProbeIndices = stackalloc int[25];
            try
            {
                var probeRadiusNdc = new Vector2(
                    projectedSunRadius * 2f / sys.FrameRenderWidth,
                    projectedSunRadius * 2f / sys.FrameRenderHeight);
                for (var probeIndex = 0; probeIndex < probeCount; probeIndex++)
                {
                    var sampleNdc = sunNdc;
                    if (probeIndex > 0)
                    {
                        var ringIndex = probeIndex - 1;
                        float angle;
                        if (ringIndex < primaryProbeCount)
                        {
                            angle = ringIndex * primaryStride * (MathF.Tau / radialProbeCount);
                        }
                        else
                        {
                            ringIndex -= primaryProbeCount;
                            angle = ringIndex * secondaryStride * (MathF.Tau / radialProbeCount);
                        }
                        // Retail's secondary ring interpolates halfway from the
                        // center to the primary ring (FUN_0050d930).
                        var ringScale = probeIndex > primaryProbeCount ? 0.5f : 1f;
                        sampleNdc += new Vector2(
                            MathF.Cos(angle) * probeRadiusNdc.X * ringScale,
                            MathF.Sin(angle) * probeRadiusNdc.Y * ringScale);
                    }
                    if (sampleNdc.X < -1 || sampleNdc.X > 1 || sampleNdc.Y < -1 || sampleNdc.Y > 1)
                        continue;

                    var sampleClip = new Vector4(sampleNdc * sunClip.W, sunClip.Z, sunClip.W);
                    var sampleWorldH = Vector4.Transform(sampleClip, inverseViewProjection);
                    if (!float.IsFinite(sampleWorldH.W) || Math.Abs(sampleWorldH.W) <= 0.0001f)
                        continue;

                    var sampleWorld = new Vector3(sampleWorldH.X, sampleWorldH.Y, sampleWorldH.Z) / sampleWorldH.W;
                    var toSample = sampleWorld - camera.Position;
                    var distance = toSample.Length();
                    if (!float.IsFinite(distance) || distance <= 0.001f)
                        continue;

                    var rayIndex = rays.Count;
                    rayProbeIndices[rayIndex] = probeIndex;
                    rays.AllocateUnsafely() = new RayQuery(camera.Position, toSample / distance, distance);
                    probeActive[probeIndex] = true;
                }

                if (rays.Count == 0)
                {
                    Array.Fill(probeTargets, true);
                    Array.Fill(probeActive, true);
                    return;
                }

                PhysicsObject? ignoredBody = null;
                foreach (var obj in sys.World.Objects)
                {
                    if (obj.TryGetComponent<CLocalPlayerComponent>(out _))
                    {
                        ignoredBody = obj.PhysicsComponent?.Body;
                        break;
                    }
                }

                physics.BatchedRaycast(ignoredBody, false, rays, hitObjects);
                for (var i = 0; i < rays.Count; i++)
                {
                    var probeIndex = rayProbeIndices[i];
                    var hitOwnSun = hitObjects[i]?.Tag is GameObject ownSunObject &&
                                    ownSunObject.RenderComponent is SunRenderer ownSunRenderer &&
                                    ReferenceEquals(ownSunRenderer, this);
                    probeTargets[probeIndex] = !rays[i].Hit || hitOwnSun;
                    if (rays[i].Hit)
                    {
                        lensFlareProbeRayHitCount++;
                        if (lensFlareProbeFirstHitIndex < 0)
                        {
                            lensFlareProbeFirstHitIndex = probeIndex;
                            lensFlareProbeFirstHitObject = hitObjects[i]?.Tag is GameObject firstHitObject
                                ? firstHitObject.Nickname ?? firstHitObject.Kind.ToString()
                                : hitObjects[i]?.GetType().Name;
                        }

                        if (lensFlareProbeFirstExternalHitIndex < 0 &&
                            hitObjects[i]?.Tag is GameObject hitObject)
                        {
                            var hitSun = hitObject.RenderComponent as SunRenderer;
                            if (hitSun == null || !ReferenceEquals(hitSun.Sun, Sun))
                            {
                                lensFlareProbeFirstExternalHitIndex = probeIndex;
                                lensFlareProbeFirstExternalHitObject = hitObject.Nickname ?? hitObject.Kind.ToString();
                            }
                        }
                    }
                }
            }
            finally
            {
                rays.Dispose(physics.BufferPool);
                ArrayPool<PhysicsObject?>.Shared.Return(hitObjects, clearArray: true);
            }
        }

        public override void Update(double elapsed, Transform3D transform)
        {
            pos = transform.Position;

            var elapsedSecondsForProbes = double.IsFinite(elapsed) ? Math.Max(0, elapsed) : 0;
            for (var i = 0; i < lensFlareProbeHistory.Length; i++)
            {
                if (!lensFlareProbeActive[i])
                    continue;

                var target = lensFlareProbeTargets[i] ? 1f : 0f;
                var sampleFadeSeconds = target > lensFlareProbeHistory[i]
                    ? Sun.LensGlowFadeInSeconds
                    : Sun.LensGlowFadeOutSeconds;
                if (!float.IsFinite(sampleFadeSeconds) || sampleFadeSeconds <= 0)
                {
                    lensFlareProbeHistory[i] = target;
                    continue;
                }

                var step = (float)(elapsedSecondsForProbes / sampleFadeSeconds);
                lensFlareProbeHistory[i] = target > lensFlareProbeHistory[i]
                    ? Math.Min(lensFlareProbeHistory[i] + step, target)
                    : Math.Max(lensFlareProbeHistory[i] - step, target);
            }

            var activeProbeCount = 0;
            var probeVisibility = 0f;
            for (var i = 0; i < lensFlareProbeHistory.Length; i++)
            {
                if (!lensFlareProbeActive[i])
                    continue;
                probeVisibility += lensFlareProbeHistory[i];
                activeProbeCount++;
            }
            lensFlareProbeTargetVisibility = activeProbeCount > 0
                ? probeVisibility / activeProbeCount
                : 1f;

            var fadeSeconds = lensGlowTargetAlpha > lensGlowAlpha
                ? Sun.LensGlowFadeInSeconds
                : Sun.LensGlowFadeOutSeconds;
            if (!float.IsFinite(fadeSeconds) || fadeSeconds <= 0)
            {
                lensGlowAlpha = lensGlowTargetAlpha;
            }
            else
            {
                var elapsedSeconds = double.IsFinite(elapsed) ? Math.Max(0, elapsed) : 0;
                var step = (float)(elapsedSeconds / fadeSeconds);
                lensGlowAlpha = lensGlowTargetAlpha > lensGlowAlpha
                    ? Math.Min(lensGlowAlpha + step, lensGlowTargetAlpha)
                    : Math.Max(lensGlowAlpha - step, lensGlowTargetAlpha);
            }

            var probeFadeSeconds = lensFlareProbeTargetVisibility > lensFlareProbeVisibility
                ? Sun.LensFlareVisibilityFadeInSeconds
                : Sun.LensFlareVisibilityFadeOutSeconds;
            if (!float.IsFinite(probeFadeSeconds) || probeFadeSeconds <= 0)
            {
                lensFlareProbeVisibility = lensFlareProbeTargetVisibility;
            }
            else
            {
                var elapsedForProbes = double.IsFinite(elapsed) ? Math.Max(0, elapsed) : 0;
                var probeStep = (float)(elapsedForProbes / probeFadeSeconds);
                lensFlareProbeVisibility = lensFlareProbeTargetVisibility > lensFlareProbeVisibility
                    ? Math.Min(lensFlareProbeVisibility + probeStep, lensFlareProbeTargetVisibility)
                    : Math.Max(lensFlareProbeVisibility - probeStep, lensFlareProbeTargetVisibility);
            }

            var zoneFadeSeconds = lensFlareZoneTargetFade > lensFlareZoneFade
                ? Sun.LensFlareZoneFadeInSeconds
                : Sun.LensFlareZoneFadeOutSeconds;
            if (!float.IsFinite(zoneFadeSeconds) || zoneFadeSeconds <= 0)
            {
                lensFlareZoneFade = lensFlareZoneTargetFade;
            }
            else
            {
                var elapsedSecondsForOcclusion = double.IsFinite(elapsed) ? Math.Max(0, elapsed) : 0;
                var occlusionStep = (float)(elapsedSecondsForOcclusion / zoneFadeSeconds);
                lensFlareZoneFade = lensFlareZoneTargetFade > lensFlareZoneFade
                    ? Math.Min(lensFlareZoneFade + occlusionStep, lensFlareZoneTargetFade)
                    : Math.Max(lensFlareZoneFade - occlusionStep, lensFlareZoneTargetFade);
            }
        }

        public static int GetVertexCount(Sun sun)
        {
            var count = 4; // glow quad
            if (sun.CenterSprite != null)
                count += 4; // center quad
            if (sun.LensGlowSprite != null)
                count += 4; // lens glow quad
            if (sun.SpinesSprite != null)
                count += sun.Spines!.Count * 4;
            return count;
        }

        public static void CreateVertices(VertexBillboardColor2[] vx, Vector3 pos, Sun sun)
        {
            var idx = 0;
            // center
            if (sun.CenterSprite != null)
                AddQuad(vx, ref idx, pos, new Vector2(sun.Radius * sun.CenterScale), 0,
                    new Color4(sun.CenterColorInner, 1),
                    new Color4(sun.CenterColorOuter, 1));
            // glow
            AddQuad(vx, ref idx, pos, new Vector2(sun.Radius * sun.GlowScale), 0,
                new Color4(sun.GlowColorInner, 1),
                new Color4(sun.GlowColorOuter, 1));

            // lens glow
            if (sun.LensGlowSprite != null)
                AddQuad(vx, ref idx, pos, new Vector2(sun.Radius * sun.LensGlowRadiusScale), 0,
                    new Color4(sun.LensGlowColorInner, 1),
                    new Color4(sun.LensGlowColorOuter, 1));

            // spines
            if (sun.SpinesSprite != null)
            {
                double current_angle = 0;
                var delta_angle = (2 * Math.PI) / sun.Spines!.Count;
                for (var i = 0; i < sun.Spines.Count; i++)
                {
                    current_angle += delta_angle;
                    var s = sun.Spines[i];
                    AddQuad(vx,
                        ref idx,
                        pos,
                        new Vector2(sun.Radius) * sun.SpinesScale * new Vector2(s.WidthScale / s.LengthScale, s.LengthScale),
                        (float)current_angle,
                        new Color4(s.InnerColor, s.Alpha),
                        new Color4(s.OuterColor, s.Alpha)
                    );
                }
            }
        }

        public override bool PrepareRender(ICamera camera, NebulaRenderer nr, SystemRenderer sys, bool forceCull)
        {
            var sunRadius = float.IsFinite(Sun.Radius) ? Math.Max(Sun.Radius, 0) : 0;
            var glowRadius = float.IsFinite(Sun.LensGlowRadiusScale)
                ? Math.Abs(sunRadius * Sun.LensGlowRadiusScale)
                : sunRadius;
            var lensGlowBounds = Math.Max(sunRadius, glowRadius);
            lensGlowTargetAlpha = Sun.LensGlowSprite != null &&
                                 camera.FrustumCheck(new BoundingSphere(pos, lensGlowBounds))
                ? 1f
                : 0f;

            if (sysr == null)
            {
                spineMaterial = new SunSpineMaterial(sys.ResourceManager, Sun.SpinesSprite!, Vector2.One);

                centerMaterial = new SunRadialMaterial(sys.ResourceManager)
                {
                    Texture = Sun.CenterSprite!,
                    Additive = true
                };

                glowMaterial = new SunRadialMaterial(sys.ResourceManager)
                {
                    Texture = Sun.GlowSprite!
                };

                if (Sun.LensGlowSprite != null)
                {
                    lensGlowMaterial = new SunRadialMaterial(sys.ResourceManager)
                    {
                        Texture = Sun.LensGlowSprite,
                        Additive = true
                    };
                }
            }

            sysr = sys;
            sys.AddObject(this);
            if (vertices == null || pos != genPos)
            {
                 vertices = new VertexBillboardColor2[GetVertexCount(Sun)];
                 CreateVertices(vertices, pos, Sun);
                 genPos = pos;
            }

            bufferIndex = vertices != null ? sys.QuadBuffer.DoVertices(vertices) : -1;
            lensFlareDrawCalls.Clear();
            lensFlareZoneTargetFade = 0;
            Array.Fill(lensFlareProbeTargets, true);
            Array.Fill(lensFlareProbeActive, true);
            if (bufferIndex != -1 && sys.Settings.RenderSunLensFlare &&
                Sun.LensFlareBeads.Count > 0 &&
                sys.FrameRenderWidth > 0 && sys.FrameRenderHeight > 0 &&
                SunLensFlareMath.TryProject(pos, camera, out var sunClip, out var sunNdc) &&
                sunNdc.X is >= -1 and <= 1 && sunNdc.Y is >= -1 and <= 1)
            {
                lensFlareZoneTargetFade = IsSunZoneOccluded(camera, pos, sys) ? 1f : 0f;
                var clipW = Math.Abs(sunClip.W);
                var radiusScale = (nr != null ? nr.Nebula.SunBurnthroughScale : 1f) *
                                  (1f - lensFlareZoneFade);
                var projection = camera.Projection;
                var projectedSunRadius = Sun.Radius * Math.Abs(projection.M22) *
                                         sys.FrameRenderHeight / (2 * clipW);
                // Retail classifies the camera detail field against these thresholds
                // before applying its separate minimum-50 bounds margin. Until the
                // native camera field is mapped, use a projected-sun-radius proxy.
                var detailMeasure = projectedSunRadius * 4f;
                var probeTier = detailMeasure >= 60 ? 5 : detailMeasure >= 40 ? 4 :
                    detailMeasure >= 25 ? 3 : detailMeasure >= 15 ? 2 : detailMeasure >= 8 ? 1 : 0;
                GetProbeVisibility(
                    camera, sys, sunClip, sunNdc, projectedSunRadius, probeTier,
                    lensFlareProbeTargets, lensFlareProbeActive);
                var worldPerPixelX = 2 * clipW /
                                     (Math.Abs(projection.M11) * sys.FrameRenderWidth);
                var worldPerPixelY = 2 * clipW /
                                     (Math.Abs(projection.M22) * sys.FrameRenderHeight);
                var screenFade = SunLensFlareMath.GetScreenCenterFade(
                    sunNdc, sys.FrameRenderWidth, sys.FrameRenderHeight);

                if (float.IsFinite(worldPerPixelX) && worldPerPixelX > 0 &&
                    float.IsFinite(worldPerPixelY) && worldPerPixelY > 0)
                {
                    Span<VertexBillboardColor2> flareQuad = stackalloc VertexBillboardColor2[4];
                    foreach (var bead in Sun.LensFlareBeads)
                    {
                        if (!SunLensFlareMath.TryGetBeadPosition(sunClip, bead.Position, camera, out var beadPosition) ||
                            !sys.ResourceManager.TryGetShape(Sun.LensFlareShape, out var flareShape) ||
                            flareShape is null)
                            continue;

                        var shape = flareShape.Value;
                        if (string.IsNullOrWhiteSpace(shape.Texture))
                            continue;

                        var radiusPixels = SunLensFlareMath.GetRadiusPixels(
                            projectedSunRadius,
                            Sun.LensFlareMinRadius,
                            Sun.LensFlareMaxRadius,
                            lensFlareProbeVisibility,
                            bead.RadiusScale,
                            radiusScale);
                        if (radiusPixels <= 0)
                            continue;

                        var texture = shape.Texture;
                        if (!lensFlareMaterials.TryGetValue(texture, out var flareMaterial))
                        {
                            flareMaterial = new SunLensFlareMaterial(sys.ResourceManager, texture);
                            lensFlareMaterials.Add(texture, flareMaterial);
                        }

                        var alpha = Math.Clamp(bead.Alpha * screenFade, 0, 1);
                        if (alpha <= 0)
                            continue;

                        var color = new Color4(
                            SunLensFlareMath.QuantizeColorByte(bead.Red),
                            SunLensFlareMath.QuantizeColorByte(bead.Green),
                            SunLensFlareMath.QuantizeColorByte(bead.Blue),
                            SunLensFlareMath.QuantizeColorByte(alpha));
                        FillFlareQuad(flareQuad, beadPosition,
                            new Vector2(2 * radiusPixels * worldPerPixelX, 2 * radiusPixels * worldPerPixelY),
                            shape.Dimensions, color);
                        var flareIndex = sys.QuadBuffer.DoVertices(flareQuad);
                        if (flareIndex != -1)
                            lensFlareDrawCalls.Add(new LensFlareDrawCall(flareMaterial, flareIndex));
                    }
                }
            }
            return true;
        }

        public override void Draw(ICamera camera, CommandBuffer commands, SystemLighting lights, NebulaRenderer? nr)
        {
            if (sysr == null || vertices == null || bufferIndex == -1)
            {
                return;
            }

            var z = RenderHelpers.GetZ(Matrix4x4.Identity, camera.Position, pos);
            if (z > 900000) // Reduce artefacts from fast Z-sort calculation. This'll probably cause issues somewhere else
            {
                z = 900000;
            }

            var distScale = nr != null ? nr.Nebula.SunBurnthroughScale : 1;
            var alpha = nr != null ? nr.Nebula.SunBurnthroughIntensity : 1;
            var layout = GetVertexLayout(bufferIndex, Sun.CenterSprite != null, Sun.LensGlowSprite != null);
            // draw center
            if (Sun.CenterSprite != null)
            {
                centerMaterial.SizeMultiplier = new Vector2(distScale);
                centerMaterial.OuterAlpha = alpha;
                commands.AddCommand(centerMaterial, null, commands.WorldBuffer.Identity,
                    Lighting.Empty, sysr.QuadBuffer.VertexBuffer, 1.0f, PrimitiveTypes.TriangleList,
                    0, layout.Center, 2, SortLayers.SUN, z);
            }
            // draw glow
            glowMaterial.SizeMultiplier = new Vector2(distScale);
            glowMaterial.OuterAlpha = alpha;
            commands.AddCommand(glowMaterial, null, commands.WorldBuffer.Identity,
                Lighting.Empty, sysr.QuadBuffer.VertexBuffer, 1.0f, PrimitiveTypes.TriangleList,
                0, layout.Glow, 2, SortLayers.SUN, z, null, 1);
            // draw lens glow
            if (Sun.LensGlowSprite != null)
            {
                if (sysr.Settings.RenderSunLensGlow && lensGlowMaterial != null)
                {
                    lensGlowMaterial.SizeMultiplier = new Vector2(distScale);
                    lensGlowMaterial.OuterAlpha = alpha * lensGlowAlpha;
                    commands.AddCommand(lensGlowMaterial, null, commands.WorldBuffer.Identity,
                        Lighting.Empty, sysr.QuadBuffer.VertexBuffer, 1.0f, PrimitiveTypes.TriangleList,
                        0, layout.LensGlow, 2, SortLayers.SUN, z, null, 2);
                }
            }
            // draw spines
            if (Sun is { SpinesSprite: not null, Spines.Count: > 0 } && nr == null)
            {
                commands.AddCommand(spineMaterial, null, commands.WorldBuffer.Identity,
                    Lighting.Empty, sysr.QuadBuffer.VertexBuffer, 1.0f, PrimitiveTypes.TriangleList,
                    0, layout.Spines, 2 * Sun.Spines.Count, SortLayers.SUN, z, null, 2);
            }

            foreach (var flare in lensFlareDrawCalls)
            {
                commands.AddCommand(flare.Material, null, commands.WorldBuffer.Identity,
                    Lighting.Empty, sysr.QuadBuffer.VertexBuffer, 1.0f, PrimitiveTypes.TriangleList,
                    0, flare.Index, 2, SortLayers.SUN, z, null, 2);
            }
        }
    }
}

