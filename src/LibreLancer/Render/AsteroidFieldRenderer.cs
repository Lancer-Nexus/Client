// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading.Tasks;
using LibreLancer.Data;
using LibreLancer.Data.GameData.World;
using LibreLancer.Graphics;
using LibreLancer.Graphics.Primitives;
using LibreLancer.Render.Materials;
using LibreLancer.Resources;
using LibreLancer.Utf.Cmp;
using LibreLancer.Utf.Mat;
using LibreLancer.Utf.Vms;

namespace LibreLancer.Render
{
    public class AsteroidFieldRenderer : IDisposable
    {
        private const int SIDES = 20;

        private sealed class BandRenderData
        {
            public required AsteroidBand Band;
            public required Zone Zone;
            public required AsteroidBandMaterial Material;
        }

        private AsteroidField field;
        private readonly List<BandRenderData> bands = [];
        private OpenCylinder bandCylinder = null!;
        private Vector3 cameraPos;
        private float renderDistSq;
        private Random rand = new();
        private SystemRenderer sys;
        private AsteroidCubeMesh cubeMesh = null!;

        private TextureShape billboardShape;

        public AsteroidFieldRenderer(AsteroidField field, SystemRenderer sys)
        {
            this.field = field;
            this.sys = sys;
            // Set up renderDistSq
            var rdist = Math.Max(Math.Max(field.Zone!.Size.X, field.Zone.Size.Y), field.Zone.Size.Z);

            if (field.BillboardCount != -1)
            {
                SetBillboardShape();
                billboardCube = new AsteroidBillboard[field.BillboardCount];
                for (var i = 0; i < field.BillboardCount; i++)
                    billboardCube[i].Spawn(this);
                calculatedBillboards = new AsteroidBillboard[field.BillboardCount];
            }

            rdist += field.FillDist;
            renderDistSq = rdist * rdist;
            cubes = new CalculatedCube[4000];

            if (field.Cube!.Count > 0)
            {
                cubeMesh = new AsteroidCubeMeshBuilder().CreateMesh(sys.RenderContext, field, sys.ResourceManager);
            }

            // Set up the main band and any zone-specific exclusion bands.
            AddBand(field.Band, field.Band?.Zone ?? field.Zone);
            foreach (var band in field.ExclusionBands)
                AddBand(band, band.Zone);
            if (bands.Count > 0)
                bandCylinder = sys.ResourceManager.GetOpenCylinder(SIDES);
        }

        private void AddBand(AsteroidBand? band, Zone? zone)
        {
            if (band == null || zone == null ||
                (zone.Shape != ShapeKind.Sphere && zone.Shape != ShapeKind.Ellipsoid))
                return;

            var material = new AsteroidBandMaterial(sys.ResourceManager)
            {
                Texture = band.Shape!,
                ColorShift = band.ColorShift,
                TextureAspect = band.TextureAspect,
                FadeDistances = AsteroidBandFadeMath.ScaleDistances(band.Fade, band.Height)
            };

            bands.Add(new BandRenderData { Band = band, Zone = zone, Material = material });
        }

        private void SetBillboardShape()
        {
            var col = new TexturePanelCollection();

            foreach (var f in field.TexturePanels)
            {
                f.Load(sys.ResourceManager);
                col.AddFile(f);
            }

            billboardShape = col.GetShape(field.BillboardShape);
        }

        public void Dispose()
        {
            cubeMesh?.Dispose();
        }

        private float lastFog = float.MaxValue;
        private ICamera _camera = null!;

        public void Update(ICamera camera)
        {
            // Fixed updates can run more than once before Draw. Complete any cull
            // that still owns the shared result buffers before reusing them.
            asteroidsTask?.GetAwaiter().GetResult();
            billboardTask?.GetAwaiter().GetResult();
            asteroidsTask = null;
            billboardTask = null;

            _camera = camera;
            cameraPos = camera.Position;

            if (Vector3.DistanceSquared(cameraPos, field.Zone!.Position) <= renderDistSq)
            {
                if (field.Cube!.Count > 0)
                {
                    asteroidsTask = Task.Run(() => CalculateAsteroidsTask(camera));
                }

                if (field.BillboardCount != -1)
                {
                    billboardTask = Task.Run(() => CalculateBillboards(camera));
                }
            }
        }

        private struct AsteroidBillboard : IComparable<AsteroidBillboard>
        {
            public Vector3 Position;
            public float Size;
            public int Texture;
            public float Distance;

            public void Spawn(AsteroidFieldRenderer r)
            {
                var p = new Vector3(
                    r.rand.NextFloat(-1, 1),
                    r.rand.NextFloat(-1, 1),
                    r.rand.NextFloat(-1, 1)
                );
                Position = (p * r.field.FillDist);
                Size = r.rand.NextFloat(r.field.BillboardSize.X, r.field.BillboardSize.Y) * 2;
                Texture = r.rand.Next(0, 3);
            }

            public int CompareTo(AsteroidBillboard other) => Distance.CompareTo(other.Distance);
        }

        /*
         * Asteroid billboards are generated in a cube of size fillDist * 2
         * This is up to billboard_count billboards
         * The billboards spawn from 110% of the distance to the center
         */
        private AsteroidBillboard[] billboardCube = null!;
        private AsteroidBillboard[] calculatedBillboards = null!;
        private AsteroidBillboard[] billboardBuffer = new AsteroidBillboard[9000];
        private int billboardCount = 0;
        private Task? billboardTask;
        private bool warnedTooManyBillboards = false;
        private bool warnedMissingBillboardTexture = false;

        private void CalculateBillboards(ICamera camera)
        {
            billboardCount = 0;
            var position = camera.Position;
            var close = AsteroidFieldShared.GetCloseCube(position, (int) (field.FillDist * 2));
            var checkRad = field.FillDist + field.BillboardSize.Y;
            var centerCullDistance = field.FillDist + checkRad;
            var checkCount = 0;

            for (var x = -1; x <= 1; x++)
            {
                for (var y = -1; y <= 1; y++)
                {
                    for (var z = -1; z <= 1; z++)
                    {
                        var center = close + new Vector3(x, y, z) * (field.FillDist * 2);

                        // early bail for billboards too far
                        if (centerCullDistance < 0 ||
                            Vector3.DistanceSquared(position, center) > centerCullDistance * centerCullDistance)
                        {
                            continue;
                        }

                        // bail billboards outside of zone - avoids popping
                        if (field.Zone!.ScaledDistance(center) > 1.1f)
                        {
                            continue;
                        }

                        // rotate
                        var rotation =
                            AsteroidCubeRotation.Default.GetRotation((int) (AsteroidFieldShared.PositionHash(center) *
                                                                            63));

                        for (var i = 0; i < billboardCube.Length; i++)
                        {
                            var spritepos = center + Vector3.Transform(billboardCube[i].Position, rotation);

                            // cull individual billboards too far
                            if (field.FillDist < 0 ||
                                Vector3.DistanceSquared(position, spritepos) > field.FillDist * field.FillDist)
                            {
                                continue;
                            }

                            if (!AsteroidFieldShared.TryGetBillboardDensity(
                                    spritepos,
                                    field.BillboardDensity,
                                    field.ExclusionZones,
                                    out var billboardDensity) ||
                                AsteroidFieldShared.PositionHash(spritepos) >= billboardDensity)
                            {
                                continue;
                            }

                            if (checkCount >= billboardBuffer.Length)
                                Array.Resize(ref billboardBuffer, checked(billboardBuffer.Length * 2));
                            billboardBuffer[checkCount] = billboardCube[i];
                            billboardBuffer[checkCount].Position = spritepos;
                            billboardBuffer[checkCount++].Distance = Vector3.DistanceSquared(center, position);
                        }
                    }
                }
            }

            // Highly unlikely this check will succeed. If it does there's something wrong with the cube code
            if (checkCount > field.BillboardCount)
            {
                if (!warnedTooManyBillboards)
                {
                    warnedTooManyBillboards = true;
                    FLLog.Warning("Asteroids", "Too many billboards in sort task for field " + field.Zone!.Nickname);
                }

                Array.Sort(billboardBuffer, 0, checkCount); // Get closest
                checkCount = field.BillboardCount;
            }

            // Cull ones that aren't on screen
            for (var i = 0; i < checkCount; i++)
            {
                var billboard = billboardBuffer[i];
                var sphere = new BoundingSphere(billboard.Position, billboard.Size * 1.5f);

                if (!camera.FrustumCheck(sphere))
                {
                    continue;
                }

                calculatedBillboards[billboardCount++] = billboard;
            }
        }

        private struct CalculatedCube
        {
            public Vector3 pos;
            public Matrix4x4 tr;

            public CalculatedCube(Vector3 p, Transform3D r)
            {
                pos = p;
                tr = r.Matrix();
            }
        }

        private Task? asteroidsTask;
        private int cubeCount = -1;
        private CalculatedCube[] cubes;

        private void CalculateAsteroidsTask(ICamera cam)
        {
            cubeCount = 0;
            var position = cam.Position;
            var close = AsteroidFieldShared.GetCloseCube(cameraPos, field.CubeSize);
            var amountCubes = (int) Math.Floor((field.FillDist / field.CubeSize)) + 1;

            var maximumCubeDistance = Math.Min(field.FillDist, lastFog) + cubeMesh.Radius;
            var maximumCubeDistanceSquared = maximumCubeDistance * maximumCubeDistance;

            for (var x = -amountCubes; x <= amountCubes; x++)
            {
                for (var y = -amountCubes; y <= amountCubes; y++)
                {
                    for (var z = -amountCubes; z <= amountCubes; z++)
                    {
                        var center = close + new Vector3(x, y, z) * field.CubeSize;
                        if (maximumCubeDistance <= 0 ||
                            Vector3.DistanceSquared(center, position) >= maximumCubeDistanceSquared)
                        {
                            continue;
                        }

                        if (!field.Zone!.ContainsPoint(center))
                        {
                            continue;
                        }

                        if (!AsteroidFieldShared.TryGetCommonAsteroidDensity(
                                center, field.BillboardDensity, field.ExclusionZones, out var commonDensity) ||
                            AsteroidFieldShared.PositionHash(center + new Vector3(0.173f, 0.317f, 0.719f)) >=
                            commonDensity)
                        {
                            continue;
                        }

                        var cubeSphere = new BoundingSphere(center, cubeMesh.Radius);

                        if (!cam.FrustumCheck(cubeSphere))
                        {
                            continue;
                        }

                        if (!AsteroidFieldShared.TryGetEmptyCubeFrequency(
                                center, field.EmptyCubeFrequency, field.ExclusionZones, out var emptyFrequency) ||
                            !AsteroidFieldShared.CubeExists(center, emptyFrequency, out var tval))
                        {
                            continue;
                        }

                        if (cubeCount >= cubes.Length)
                            Array.Resize(ref cubes, checked(cubes.Length * 2));
                        cubes[cubeCount++] =
                            new CalculatedCube(center, new Transform3D(center, field.CubeRotation!.GetRotation(tval)));
                    }
                }
            }
        }

        private Texture2D? billboardTex;

        private static readonly Vector2[][] billboardCoords =
        [
            [new Vector2(0.5f, 0.5f), new Vector2(0, 0), new Vector2(1, 0)],
            [new Vector2(0.5f, 0.5f), new Vector2(0, 0), new Vector2(0, 1)],
            [new Vector2(0.5f, 0.5f), new Vector2(0, 1), new Vector2(1, 1)],
            [new Vector2(0.5f, 0.5f), new Vector2(1, 0), new Vector2(1, 1)]
        ];

        public void Draw(ResourceManager res, SystemLighting lighting, CommandBuffer buffer, NebulaRenderer nr)
        {
            // Asteroids!
            if (Vector3.DistanceSquared(cameraPos, field.Zone!.Position) <= renderDistSq)
            {
                var fadeNear = field.FillDist - 100f;
                var fadeFar = field.FillDist;

                if (field.Cube!.Count > 0)
                {
                    if (cubeCount == -1)
                    {
                        return;
                    }

                    asteroidsTask?.GetAwaiter().GetResult();
                    var lt = RenderHelpers.ApplyLights(lighting, 0, cameraPos, field.FillDist, nr);
                    lt.Ambient += field.AmbientIncrease.Rgb;
                    lt.Ambient *= field.AmbientColor.Rgb;

                    if (lt.FogMode == FogModes.Linear)
                    {
                        lastFog = lt.FogRange.Y;
                    }
                    else
                    {
                        lastFog = float.MaxValue;
                    }

                    foreach (var drawcall in cubeMesh.Drawcalls)
                        drawcall.MaterialAnim?.Update((float) sys.Game.TotalTime);

                    for (var j = 0; j < cubeCount; j++)
                    {
                        var center = cubes[j].pos;
                        var z = RenderHelpers.GetZ(cameraPos, center);
                        var renderOpaque = Vector3.Distance(center, cameraPos) + cubeMesh.Radius < fadeNear;

                        for (var i = 0; i < cubeMesh.Drawcalls.Length; i++)
                        {
                            var dc = cubeMesh.Drawcalls[i];
                            var mat = res.FindMaterial(dc.MaterialCrc);

                            if (renderOpaque)
                            {
                                buffer.AddCommand(
                                    mat!.Render,
                                    dc.MaterialAnim,
                                    buffer.WorldBuffer.SubmitMatrix(ref cubes[j].tr),
                                    lt,
                                    cubeMesh.VertexBuffer,
                                    1.0f,
                                    PrimitiveTypes.TriangleList,
                                    dc.BaseVertex,
                                    dc.StartIndex,
                                    dc.Count / 3,
                                    SortLayers.OBJECT,
                                    0, null, 0, BasicMaterial.SetDc(field.DiffuseColor)
                                );
                            }
                            else
                            {
                                buffer.AddCommandFade(
                                    mat!.Render,
                                    buffer.WorldBuffer.SubmitMatrix(ref cubes[j].tr),
                                    lt,
                                    cubeMesh.VertexBuffer,
                                    PrimitiveTypes.TriangleList,
                                    dc.BaseVertex,
                                    dc.StartIndex,
                                    dc.Count / 3,
                                    SortLayers.OBJECT,
                                    new Vector2(fadeNear, fadeFar),
                                    z, 0, BasicMaterial.SetDc(field.DiffuseColor), dc.MaterialAnim
                                );
                            }
                        }
                    }
                }

                if (field.BillboardCount != -1)
                {
                    var cameraLights = RenderHelpers.ApplyLights(lighting, 0, cameraPos, 1, nr);

                    billboardTask?.GetAwaiter().GetResult();

                    if (billboardTex == null || billboardTex.IsDisposed)
                    {
                        billboardTex = (Texture2D?) res.FindTexture(billboardShape.Texture);
                    }

                    if (billboardTex == null || billboardTex.IsDisposed)
                    {
                        if (!warnedMissingBillboardTexture)
                        {
                            warnedMissingBillboardTexture = true;
                            FLLog.Warning("Asteroids", $"Billboard texture '{billboardShape.Texture}' is unavailable for field {field.Zone!.Nickname}; skipping billboards.");
                        }
                    }
                    else
                    {
                        for (var i = 0; i < billboardCount; i++)
                        {
                            var alpha = BillboardAlpha(Vector3.Distance(calculatedBillboards[i].Position, cameraPos));

                            if (alpha <= 0)
                            {
                                continue;
                            }

                            var coords = billboardCoords[calculatedBillboards[i].Texture];
                            sys.Billboards.DrawTri(
                                billboardTex,
                                calculatedBillboards[i].Position,
                                calculatedBillboards[i].Size,
                                new Color4(field.BillboardTint * cameraLights.Ambient, alpha),
                                coords[0], coords[2], coords[1],
                                0,
                                SortLayers.OBJECT
                            );
                        }
                    }
                }

            }

            // Bands are last
            foreach (var band in bands)
                DrawBand(band, lighting, buffer, nr);
        }

        private void DrawBand(BandRenderData bandData, SystemLighting lighting, CommandBuffer buffer,
            NebulaRenderer nr)
        {
            var band = bandData.Band;
            var zone = bandData.Zone;
            var transform = CalculateBandTransform(band, zone, out var lightingRadius);
            if (!_camera.FrustumCheck(new BoundingSphere(zone.Position, lightingRadius)))
                return;

            var bandHandle = buffer.WorldBuffer.SubmitMatrix(ref transform);
            var partCount = Math.Clamp(band.RenderParts, 1, SIDES / 2);
            for (var part = 0; part < partCount; part++)
            {
                var firstSide = part * SIDES / partCount;
                var endSide = (part + 1) * SIDES / partCount;
                var middleSide = firstSide + (endSide - firstSide) / 2;
                var p = bandCylinder.GetSidePosition(middleSide);
                var zcoord = RenderHelpers.GetZ(transform, cameraPos, p);
                p = Vector3.Transform(p, transform);
                var lt = RenderHelpers.ApplyLights(lighting, 0, p, lightingRadius, nr);

                var canFogCullBand = lt.FogMode == FogModes.Linear &&
                                     (nr == null || nr.FogTransitionOpacity() >= 1f);

                var visible = !canFogCullBand;
                var maximumFogDistance = lightingRadius + lt.FogRange.Y;
                for (var side = firstSide; canFogCullBand && side < endSide && !visible; side++)
                {
                    var sidePosition = Vector3.Transform(bandCylinder.GetSidePosition(side), transform);
                    visible = Vector3.DistanceSquared(cameraPos, sidePosition) <=
                              maximumFogDistance * maximumFogDistance;
                }

                if (visible)
                    buffer.AddCommand(bandData.Material, null, bandHandle, lt, bandCylinder.VertexBuffer, 1.0f,
                        PrimitiveTypes.TriangleList, 0, firstSide * 6, (endSide - firstSide) * 2,
                        SortLayers.OBJECT, zcoord);
            }
        }

        private static Matrix4x4 CalculateBandTransform(AsteroidBand band, Zone zone,
            out float lightingRadius)
        {
            Vector3 sz;
            if (zone.Shape == ShapeKind.Sphere)
            {
                sz = new Vector3(zone.Size.X);
            }
            else
                sz = zone.Size;

            sz.X -= band.OffsetDistance;
            sz.Z -= band.OffsetDistance;
            lightingRadius = Math.Max(sz.X, sz.Z);
            return Matrix4x4.CreateScale(sz.X, band.Height, sz.Z) *
                   zone.RotationMatrix *
                   Matrix4x4.CreateTranslation(zone.Position);
        }

        private float BillboardAlpha(float dist)
        {
            if (!float.IsFinite(dist) || !float.IsFinite(field.FillDist) ||
                !float.IsFinite(field.BillboardDistance) || !float.IsFinite(field.BillboardFadePercentage))
                return 0;

            if (dist >= field.BillboardDistance)
            {
                // Fade out from billboard_distance to filldist
                var fadeWidth = field.FillDist - field.BillboardDistance;
                if (fadeWidth <= 0)
                    return dist < field.FillDist ? 1 : 0;
                return Math.Clamp((field.FillDist - dist) / fadeWidth, 0, 1);
            }

            // visible from start_dist - start_dist * fade percentage
            var fadeNear = field.BillboardDistance - (field.BillboardDistance * field.BillboardFadePercentage);
            var fadeWidthNear = field.BillboardDistance * field.BillboardFadePercentage;
            if (fadeWidthNear <= 0)
                return dist < field.BillboardDistance ? 1 : 0;

            if (dist >= fadeNear)
            {
                return Math.Clamp((dist - fadeNear) / fadeWidthNear, 0, 1);
            }

            // Too close to the camera: invisible
            return 0;
        }
    }
}
