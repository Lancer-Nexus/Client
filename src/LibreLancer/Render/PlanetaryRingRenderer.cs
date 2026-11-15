// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.Collections.Generic;
using System.Numerics;
using LibreLancer.Data;
using LibreLancer.Data.GameData.World;
using LibreLancer.Graphics;
using LibreLancer.Graphics.Vertices;
using LibreLancer.Resources;
using LibreLancer.Shaders;
using LibreLancer.Utf.Mat;

namespace LibreLancer.Render;

/// <summary>Renders the configured planetary ring exterior, detail and cloud layer.</summary>
public sealed unsafe class PlanetaryRingRenderer : ObjectRenderer, IDisposable
{
    private readonly int segments;
    private readonly Zone zone;
    private readonly VertexBuffer exteriorVertices;
    private readonly VertexBuffer? detailVertices;
    private readonly RingMaterial exteriorMaterial;
    private readonly RingMaterial? detailMaterial;
    private readonly RectangleF exteriorUv;
    private readonly RectangleF detailUv;
    private readonly float innerRadius;
    private readonly float outerRadius;
    private readonly float innerEdge;
    private readonly float outerEdge;
    private readonly Color4 ringColor;
    private readonly float opacity;
    private readonly float detailOpacity;
    private readonly Vector2 detailTile;
    private readonly int puffMaxDistance;
    private readonly float puffMaxAlpha;
    private readonly Vector2 puffNearFade;
    private readonly float puffDrift;
    private readonly RingPuff[] puffs;
    private readonly Billboards billboards;
    private double elapsed;
    private bool disposed;

    public PlanetaryRingRenderer(SystemRenderer system, Zone zone, SystemObject ringObject)
    {
        this.zone = zone;
        segments = Math.Clamp(ringObject.RingSegments, 16, 256);
        outerRadius = Math.Max(1, zone.Size.X);
        innerRadius = Math.Clamp(zone.Size.Z, 0, outerRadius - 1);
        innerEdge = Math.Clamp(ringObject.RingInnerEdge, 0, 1);
        outerEdge = Math.Clamp(ringObject.RingOuterEdge, 0, 1);
        opacity = Math.Clamp(ringObject.RingOpacity, 0, 1);
        ringColor = ringObject.RingColor;
        RingFadeRange = ringObject.RingFadeRange;
        transitionDistance = Math.Max(0, ringObject.RingTransitionDistance);
        detailOpacity = opacity;
        detailTile = new Vector2(Math.Clamp(ringObject.RingDetailTile.X, 1, 128),
            Math.Clamp(ringObject.RingDetailTile.Y, 1, 128));

        foreach (var library in ringObject.RingTextureLibraries)
            system.ResourceManager.LoadResourceFile(library);

        var exteriorTexture = ResolveTexture(system.ResourceManager, ringObject.RingTextureShape,
            out exteriorUv);
        exteriorMaterial = new RingMaterial(exteriorTexture);
        if (ringObject.RingDetailTextureShape is { } detailShape)
        {
            var texture = ResolveTexture(system.ResourceManager, detailShape, out detailUv);
            detailMaterial = new RingMaterial(texture);
            detailVertices = new VertexBuffer(system.RenderContext, typeof(VertexPositionColorTexture),
                (int)(detailTile.X * detailTile.Y) * 6, true);
        }

        exteriorVertices = new VertexBuffer(system.RenderContext, typeof(VertexPositionColorTexture),
            segments * 3 * 6, true);
        billboards = system.Billboards;
        puffMaxDistance = ringObject.RingPuffMaxDistance;
        puffMaxAlpha = Math.Clamp(ringObject.RingPuffMaxAlpha, 0, 1);
        puffNearFade = ringObject.RingPuffNearFade;
        puffDrift = float.IsFinite(ringObject.RingPuffDrift) ? Math.Max(0, ringObject.RingPuffDrift) : 0;
        puffs = CreatePuffs(system.ResourceManager, zone, ringObject);
        LitAmbient = false;
        LitDynamic = false;
        NoFog = true;
        InheritCull = false;
    }

    private static Texture2D ResolveTexture(ResourceManager resources, TextureShape? shape, out RectangleF uv)
    {
        uv = new RectangleF(0, 0, 1, 1);
        if (shape is not { } textureShape)
            return resources.WhiteTexture;
        var texture = resources.FindTexture(textureShape.Texture) as Texture2D;
        if (texture == null)
            return resources.WhiteTexture;
        if (texture.Width > 1 && texture.Height > 1)
            uv = new RectangleF(textureShape.Dimensions.X / texture.Width,
                textureShape.Dimensions.Y / texture.Height,
                textureShape.Dimensions.Width / texture.Width,
                textureShape.Dimensions.Height / texture.Height);
        return texture;
    }

    private static RingPuff[] CreatePuffs(ResourceManager resources, Zone zone, SystemObject data)
    {
        var count = Math.Clamp(data.RingPuffCount, 0, 2048);
        if (count == 0 || data.RingPuffRadius <= 0 || data.RingPuffShapes.Count == 0)
            return [];

        var seed = 2166136261u;
        foreach (var c in zone.Nickname)
            seed = (seed ^ char.ToUpperInvariant(c)) * 16777619;
        var random = new Random(unchecked((int)seed));
        var weights = data.RingPuffWeights;
        var totalWeight = 0;
        for (var i = 0; i < data.RingPuffShapes.Count; i++)
            totalWeight += i < weights.Length ? Math.Max(0, weights[i]) : 1;
        if (totalWeight <= 0)
            totalWeight = data.RingPuffShapes.Count;

        var result = new List<RingPuff>(count);
        var radialRange = Math.Max(0, zone.Size.X - zone.Size.Z);
        for (var i = 0; i < count; i++)
        {
            var choice = random.Next(totalWeight);
            var selected = 0;
            for (var j = 0; j < data.RingPuffShapes.Count; j++)
            {
                var weight = j < weights.Length ? Math.Max(0, weights[j]) : 1;
                if (weight == 0 && weights.Length < data.RingPuffShapes.Count) weight = 1;
                if (choice < weight) { selected = j; break; }
                choice -= weight;
            }
            var name = data.RingPuffShapes[selected];
            if (!data.RingTextureShapes.TryGetValue(name, out var shape) ||
                resources.FindTexture(shape.Texture) is not Texture2D texture)
                continue;
            var uv = texture.Width > 1 && texture.Height > 1
                ? new RectangleF(shape.Dimensions.X, shape.Dimensions.Y, shape.Dimensions.Width, shape.Dimensions.Height)
                : new RectangleF(0, 0, 1, 1);
            var minRadius = Math.Max(0, zone.Size.Z);
            var maxRadius = Math.Max(minRadius, zone.Size.X);
            var radius = MathF.Sqrt(minRadius * minRadius + random.NextSingle() *
                (maxRadius * maxRadius - minRadius * minRadius));
            var colorAmount = random.NextSingle();
            var ca = data.RingPuffColorA;
            var cb = data.RingPuffColorB;
            var color = new Color4(ca.R + (cb.R - ca.R) * colorAmount,
                ca.G + (cb.G - ca.G) * colorAmount, ca.B + (cb.B - ca.B) * colorAmount,
                Math.Clamp(data.RingPuffMaxAlpha, 0, 1));
            result.Add(new RingPuff(texture, uv, radius,
                random.NextSingle() * MathF.Tau,
                (random.NextSingle() - 0.5f) * zone.Size.Y,
                Math.Max(1, data.RingPuffRadius) * 2f, color));
        }
        return result.ToArray();
    }

    public override void Update(double time, Transform3D transform)
    {
        if (double.IsFinite(time) && time > 0)
            elapsed += time;
    }

    public override bool PrepareRender(ICamera camera, NebulaRenderer? nr, SystemRenderer sys, bool forceCull)
    {
        if (disposed)
            return false;
        sys.AddObject(this);
        return true;
    }

    public override void Draw(ICamera camera, CommandBuffer commands, SystemLighting lights, NebulaRenderer nr)
    {
        if (disposed) return;
        var cameraDistance = Vector3.Distance(camera.Position, zone.Position);
        var fade = ExteriorFade(cameraDistance);
        DrawExterior(camera, commands, fade);
        if (detailVertices != null && detailMaterial != null)
            DrawDetail(camera, commands, fade);
        DrawClouds(camera, cameraDistance);
    }

    private float ExteriorFade(float distance)
    {
        if (zone is null) return 1;
        var start = 0f;
        var end = 0f;
        // Retail fade_range pairs are stored in either order across the authored ring INIs.
        if (RingFadeRange.HasValue)
        {
            start = Math.Min(RingFadeRange.Value.X, RingFadeRange.Value.Y);
            end = Math.Max(RingFadeRange.Value.X, RingFadeRange.Value.Y);
        }
        else if (transitionDistance > 0)
        {
            end = transitionDistance;
        }
        if (end <= start) return 1;
        return Math.Clamp((distance - start) / (end - start), 0, 1);
    }

    private readonly Vector2? RingFadeRange;
    private readonly float transitionDistance;

    private void DrawExterior(ICamera camera, CommandBuffer commands, float fade)
    {
        var verts = (VertexPositionColorTexture*)exteriorVertices.BeginStreaming();
        var count = 0;
        var width = outerRadius - innerRadius;
        var radial = new[]
        {
            innerRadius,
            innerRadius + width * innerEdge,
            outerRadius - width * outerEdge,
            outerRadius
        };
        var alpha = new[] { 0f, 1f, 1f, 0f };
        for (var i = 0; i < segments; i++)
        {
            var a0 = MathF.Tau * i / segments;
            var a1 = MathF.Tau * (i + 1) / segments;
            var c0 = new Vector2(MathF.Cos(a0), MathF.Sin(a0));
            var c1 = new Vector2(MathF.Cos(a1), MathF.Sin(a1));
            for (var band = 0; band < radial.Length - 1; band++)
            {
                var p00 = Point(c0, radial[band], 0);
                var p10 = Point(c1, radial[band], 0);
                var p01 = Point(c0, radial[band + 1], 0);
                var p11 = Point(c1, radial[band + 1], 0);
                var aInner = alpha[band] * opacity * fade;
                var aOuter = alpha[band + 1] * opacity * fade;
                var col0 = new Color4(ringColor.R, ringColor.G, ringColor.B, aInner);
                var col1 = new Color4(ringColor.R, ringColor.G, ringColor.B, aOuter);
                var u0 = i / (float)segments;
                var u1 = (i + 1) / (float)segments;
                var radialU0 = exteriorUv.X + exteriorUv.Width * band / (radial.Length - 1);
                var radialU1 = exteriorUv.X + exteriorUv.Width * (band + 1) / (radial.Length - 1);
                var aroundV0 = exteriorUv.Y + exteriorUv.Height * u0;
                var aroundV1 = exteriorUv.Y + exteriorUv.Height * u1;
                AddQuad(verts, ref count, p00, p10, p01, p11, col0, col1,
                    new Vector2(radialU0, aroundV0), new Vector2(radialU0, aroundV1),
                    new Vector2(radialU1, aroundV0), new Vector2(radialU1, aroundV1));
            }
        }
        exteriorVertices.EndStreaming(count);
        var z = RenderHelpers.GetZ(camera.Position, zone.Position);
        commands.AddCommand(exteriorMaterial, null, commands.WorldBuffer.Identity, Lighting.Empty,
            exteriorVertices, 1, PrimitiveTypes.TriangleList, -1, 0, count / 3, SortLayers.OBJECT, z);
    }

    private void DrawDetail(ICamera camera, CommandBuffer commands, float fade)
    {
        var verts = (VertexPositionColorTexture*)detailVertices!.BeginStreaming();
        var count = 0;
        var radialTiles = (int)detailTile.X;
        var angularTiles = (int)detailTile.Y;
        var width = outerRadius - innerRadius;
        for (var radialIndex = 0; radialIndex < radialTiles; radialIndex++)
        for (var angularIndex = 0; angularIndex < angularTiles; angularIndex++)
        {
            var f0 = radialIndex / (float)radialTiles;
            var f1 = (radialIndex + 1) / (float)radialTiles;
            var a0 = MathF.Tau * angularIndex / angularTiles;
            var a1 = MathF.Tau * (angularIndex + 1) / angularTiles;
            var d0 = new Vector2(MathF.Cos(a0), MathF.Sin(a0));
            var d1 = new Vector2(MathF.Cos(a1), MathF.Sin(a1));
            var r0 = innerRadius + width * f0;
            var r1 = innerRadius + width * f1;
            var p00 = Point(d0, r0, 0);
            var p10 = Point(d1, r0, 0);
            var p01 = Point(d0, r1, 0);
            var p11 = Point(d1, r1, 0);
            var innerAlpha = EdgeAlpha(f0) * detailOpacity * fade;
            var outerAlpha = EdgeAlpha(f1) * detailOpacity * fade;
            var col0 = new Color4(ringColor.R, ringColor.G, ringColor.B, innerAlpha);
            var col1 = new Color4(ringColor.R, ringColor.G, ringColor.B, outerAlpha);
            var uv00 = new Vector2(detailUv.X, detailUv.Y);
            var uv10 = new Vector2(detailUv.X, detailUv.Y + detailUv.Height);
            var uv01 = new Vector2(detailUv.X + detailUv.Width, detailUv.Y);
            var uv11 = new Vector2(detailUv.X + detailUv.Width, detailUv.Y + detailUv.Height);
            AddQuad(verts, ref count, p00, p10, p01, p11, col0, col1, uv00, uv10, uv01, uv11);
        }
        detailVertices.EndStreaming(count);
        var z = RenderHelpers.GetZ(camera.Position, zone.Position);
        commands.AddCommand(detailMaterial!, null, commands.WorldBuffer.Identity, Lighting.Empty,
            detailVertices, 1, PrimitiveTypes.TriangleList, -1, 0, count / 3, SortLayers.CORONA, z);
    }

    private float EdgeAlpha(float radialFraction)
    {
        var inner = innerEdge > 0 ? Math.Clamp(radialFraction / innerEdge, 0, 1) : 1;
        var outer = outerEdge > 0 ? Math.Clamp((1 - radialFraction) / outerEdge, 0, 1) : 1;
        return Math.Min(inner, outer);
    }

    private static void AddQuad(VertexPositionColorTexture* verts, ref int count,
        Vector3 p00, Vector3 p10, Vector3 p01, Vector3 p11, Color4 c0, Color4 c1,
        Vector2 uv00, Vector2 uv10, Vector2 uv01, Vector2 uv11)
    {
        verts[count++] = new VertexPositionColorTexture(p00, c0, uv00);
        verts[count++] = new VertexPositionColorTexture(p10, c0, uv10);
        verts[count++] = new VertexPositionColorTexture(p11, c1, uv11);
        verts[count++] = new VertexPositionColorTexture(p00, c0, uv00);
        verts[count++] = new VertexPositionColorTexture(p11, c1, uv11);
        verts[count++] = new VertexPositionColorTexture(p01, c1, uv01);
    }

    private void DrawClouds(ICamera camera, float cameraDistance)
    {
        if (puffs.Length == 0 || (puffMaxDistance > 0 && cameraDistance > puffMaxDistance))
            return;
        foreach (var puff in puffs)
        {
            var angle = puff.Angle + (float)(elapsed * puffDrift / Math.Max(1, puff.Radius));
            var position = Point(new Vector2(MathF.Cos(angle), MathF.Sin(angle)), puff.Radius, puff.Height);
            var distance = Vector3.Distance(camera.Position, position);
            var alpha = puff.Color.A * NearFade(distance);
            if (alpha <= 0) continue;
            var color = puff.Color;
            color.A = alpha;
            var uv = puff.Uv;
            billboards.Draw(puff.Texture, position, new Vector2(puff.Size), color,
                new Vector2(uv.X, uv.Y), new Vector2(uv.X + uv.Width, uv.Y),
                new Vector2(uv.X, uv.Y + uv.Height), new Vector2(uv.X + uv.Width, uv.Y + uv.Height),
                0, SortLayers.OBJECT);
        }
    }

    private float NearFade(float distance)
    {
        var start = Math.Max(0, Math.Min(puffNearFade.X, puffNearFade.Y));
        var end = Math.Max(puffNearFade.X, puffNearFade.Y);
        if (end <= start) return 1;
        return Math.Clamp((distance - start) / (end - start), 0, 1);
    }

    private Vector3 Point(Vector2 direction, float radius, float height)
    {
        var local = new Vector3(direction.X * radius, height, direction.Y * radius);
        return Vector3.Transform(local, zone.RotationMatrix) + zone.Position;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        exteriorVertices.Dispose();
        detailVertices?.Dispose();
    }

    private readonly record struct RingPuff(Texture2D Texture, RectangleF Uv, float Radius,
        float Angle, float Height, float Size, Color4 Color);

    private sealed class RingMaterial(Texture2D texture) : RenderMaterial(null)
    {
        private bool previousDepthWrite;
        public override void Use(RenderContext rstate, IVertexType vertextype, ref Lighting lights, int userData)
        {
            previousDepthWrite = rstate.DepthWrite;
            rstate.DepthWrite = false;
            rstate.Textures[0] = texture;
            rstate.Samplers[0] = new SamplerState(rstate.PreferredFilterLevel, WrapMode.ClampToEdge, WrapMode.ClampToEdge);
            rstate.BlendMode = BlendMode.Normal;
            rstate.Shader = AllShaders.Sprite.Get(0);
        }
        public override void AfterDraw(RenderContext rstate) => rstate.DepthWrite = previousDepthWrite;
        public override bool IsTransparent => true;
        public override bool DisableCull => true;
    }
}
