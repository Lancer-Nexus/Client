// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.Collections.Generic;
using System.Numerics;
using LibreLancer.Graphics;
using LibreLancer.Render.Materials;

namespace LibreLancer.Render
{
    public class ModelRenderer : ObjectRenderer
    {
        internal static float ScalePartRadius(float radius, float renderScale) =>
            radius * MathF.Abs(renderScale);

        private float GetPartRadius(RigidModelPart part) => ScalePartRadius(part.GetRadius(), RenderScale);

        public Matrix4x4 World { get; private set; }
        public RigidModel? Model { get; private set; }
        public Color4? ColorOverride;
        public string? EnvMapMaterial;
        public float RenderScale = 1f;

        public NebulaRenderer? Nebula;
        private int NebulaVersion = -1;

        private Vector3 pos;
        private bool inited = false;
        private SystemRenderer? sysr;
        private RigidModel? lodCacheModel;
        private float[]? lodCacheRanges;
        private bool lodCacheValid;
        private bool hasCachedMaximumLodDistance;
        private float cachedMaximumLodDistance;
        private bool shadowDepthStationDiagnosticLogged;

        public ModelRenderer(RigidModel model)
        {
            Model = model;
        }

        public float[]? LODRanges;
        public int CurrentLevel = 0;
        public Vector3 Spin = Vector3.Zero;
        internal Vector3 SpinAngles => new((float)spinX, (float)spinY, (float)spinZ);

        private double spinX;
        private double spinY;
        private double spinZ;

        public override void Update(double elapsed, Transform3D transform)
        {
            if (sysr == null)
            {
                return;
            }

            World = transform.Matrix();
            if (RenderScale != 1f)
            {
                World = Matrix4x4.CreateScale(RenderScale) * World;
            }

            if (Spin != Vector3.Zero)
            {
                spinX += elapsed * Spin.X;

                if (spinX > (2 * Math.PI))
                {
                    spinX -= 2 * Math.PI;
                }

                spinY += elapsed * Spin.Y;

                if (spinY > (2 * Math.PI))
                {
                    spinY -= 2 * Math.PI;
                }

                spinZ += elapsed * Spin.Z;

                if (spinZ > (2 * Math.PI))
                {
                    spinZ -= 2 * Math.PI;
                }
            }

            if (NebulaVersion != sysr.ZoneVersion || pos != transform.Position && sysr != null)
            {
                pos = transform.Position;
                Nebula = sysr.ObjectInNebula(pos);
                NebulaVersion = sysr.ZoneVersion;
            }
        }

        private int GetLevel(RigidModelPart file, Vector3 center, Vector3 camera)
        {
            var ranges = SelectLodRanges(LODRanges, file.Mesh?.Switch2);
            if (ranges == null || ranges.Length == 0)
                return 0;

            float dsq = Vector3.DistanceSquared(center, camera);
            float mul = sysr?.Settings.LodMultiplier ?? 1f;
            float mulSq = mul * mul;

            for (int i = ranges.Length - 1; i >= 0; i--)
            {
                float r = ranges[i];
                float rSq = r * r * mulSq;

                if (dsq >= rSq)
                {
                    if (i == ranges.Length - 1)
                        return -1;

                    return i;
                }
            }

            return 0;
        }

        internal static float[]? SelectLodRanges(float[]? modelRanges, float[]? meshRanges)
        {
            return meshRanges is { Length: > 0 } ? meshRanges : modelRanges;
        }

        internal static float MaximumLodDistance(float[]? modelRanges, IEnumerable<float[]?> meshRangeSets)
        {
            float maximum = modelRanges is { Length: > 0 } ? modelRanges[^1] : 0f;
            foreach (var meshRanges in meshRangeSets)
            {
                var ranges = SelectLodRanges(modelRanges, meshRanges);
                if (ranges is { Length: > 0 })
                {
                    maximum = MathF.Max(maximum, ranges[^1]);
                }
            }

            return maximum;
        }

        private bool TryGetMaximumLodDistance(out float maximum)
        {
            if (lodCacheValid && ReferenceEquals(lodCacheModel, Model) &&
                ReferenceEquals(lodCacheRanges, LODRanges))
            {
                maximum = cachedMaximumLodDistance;
                return hasCachedMaximumLodDistance;
            }

            var hasRanges = LODRanges is { Length: > 0 };
            maximum = hasRanges ? LODRanges![^1] : 0f;
            if (Model != null)
            {
                foreach (var part in Model.AllParts)
                {
                    if (part.Mesh?.Switch2 is not { Length: > 0 } meshRanges)
                        continue;

                    if (!hasRanges)
                    {
                        maximum = meshRanges[^1];
                        hasRanges = true;
                    }
                    else
                    {
                        maximum = MathF.Max(maximum, meshRanges[^1]);
                    }
                }
            }

            lodCacheModel = Model;
            lodCacheRanges = LODRanges;
            hasCachedMaximumLodDistance = hasRanges;
            cachedMaximumLodDistance = maximum;
            lodCacheValid = true;
            return hasRanges;
        }

        public override bool OutOfView(ICamera camera)
        {
            if (Model == null)
            {
                return true; // not visible
            }

            foreach (var part in Model.AllParts)
            {
                if (!part.Active)
                {
                    continue;
                }

                if (part.Mesh == null)
                {
                    continue;
                }

                var center = Vector3.Transform(part.Mesh.Center, part.LocalTransform.Matrix() * World);
                var lvl = GetLevel(part, center, camera.Position);

                if (lvl != -1)
                {
                    var bsphere = new BoundingSphere(center, GetPartRadius(part));

                    if (camera.FrustumCheck(bsphere))
                    {
                        return false; // visible
                    }
                }
            }

            return true; // not visible
        }

        public override void DepthPrepass(ICamera camera, CommandBuffer commands, SystemLighting lights, NebulaRenderer nr)
        {
            if (Model == null || sysr == null)
                return;

            Model.Update(sysr.Game.TotalTime);
            for (var i = 0; i < Model.AllParts.Length; i++)
            {
                if (!visibleParts[i])
                    continue;

                var part = Model.AllParts[i];
                var world = part.LocalTransform.Matrix() * _worldSph;
                var center = Vector3.Transform(part.Mesh!.Center, world);
                var level = GetLevel(part, center, camera.Position);
                if (level == -1)
                    continue;

                var partRadius = GetPartRadius(part);
                var lighting = RenderHelpers.ApplyLights(lights, LightGroup, center, partRadius, nr,
                    LitAmbient, LitDynamic, NoFog);
                var radius = partRadius + lighting.FogRange.Y;
                var canFogCullPart = lighting.FogMode == FogModes.Linear &&
                                     (nr == null || nr.FogTransitionOpacity() >= 1f || Nebula == nr);
                if (canFogCullPart && Vector3.DistanceSquared(camera.Position, center) > radius * radius)
                    continue;

                var userData = ColorOverride is { } color ? BasicMaterial.SetDc(color) : 0;
                part.Mesh.DrawBuffer(level, sysr.ResourceManager, commands, world, ref lighting,
                    Model.MaterialAnims, userData, null, OpacityMultiplier, EnvMapMaterial, opaqueOnly: true);
            }
        }

        public void ShadowDepthPrepass(ICamera shadowCamera, ICamera viewCamera, CommandBuffer commands)
        {
            if (Model == null || sysr == null)
                return;

            Model.Update(sysr.Game.TotalTime);
            for (var i = 0; i < Model.AllParts.Length; i++)
            {
                var part = Model.AllParts[i];
                if (!part.Active || part.Mesh == null)
                    continue;

                var world = part.LocalTransform.Matrix() * _worldSph;
                var center = Vector3.Transform(part.Mesh.Center, world);
                var level = GetLevel(part, center, viewCamera.Position);
                var radius = GetPartRadius(part);
                var shadowVisible = shadowCamera.FrustumCheck(new BoundingSphere(center, radius));
                if (!shadowDepthStationDiagnosticLogged &&
                    Model.Path?.Contains("station_small", StringComparison.OrdinalIgnoreCase) == true)
                {
                    var levels = part.Mesh.Levels;
                    var lodDetails = levels == null ? "<no-levels>" : string.Join(";", 
                        System.Linq.Enumerable.Select(System.Linq.Enumerable.Range(0, levels.Length), lod =>
                        {
                            var meshLevel = levels[lod];
                            if (meshLevel == null)
                                return $"{lod}=<missing>";
                            var materials = System.Linq.Enumerable.Select(meshLevel.Drawcalls, dc =>
                            {
                                var material = dc.GetMaterial(sysr.ResourceManager);
                                return material == null ? $"{dc.MaterialCrc:X8}:<unresolved>" :
                                    $"{material.Name}[{material.DtName ?? "<no-diffuse>"}]";
                            });
                            return $"{lod}=[{string.Join(",", materials)}]";
                        }));
                    FLLog.Info("Graphics", $"Station shadow candidate: {Model.Path}/{part.Name}; " +
                        $"lod={level}, shadowFrustum={shadowVisible}, radius={radius:F1}, " +
                        $"viewDistance={Vector3.Distance(center, viewCamera.Position):F1}, " +
                        $"switch2=[{(part.Mesh.Switch2 == null ? "<model>" : string.Join(",", part.Mesh.Switch2))}], " +
                        $"lodMaterials={lodDetails}");
                    if (i == Model.AllParts.Length - 1)
                        shadowDepthStationDiagnosticLogged = true;
                }
                if (level == -1 || !shadowVisible)
                    continue;

                var lighting = Lighting.Empty;
                var userData = ColorOverride is { } color ? BasicMaterial.SetDc(color) : 0;
                commands.ShadowDepthDiagnosticSource = $"{Model.Path ?? "<unknown>"}/{part.Name}";
                try
                {
                    part.Mesh.DrawBuffer(level, sysr.ResourceManager, commands, world, ref lighting,
                        Model.MaterialAnims, userData, null, OpacityMultiplier, EnvMapMaterial, opaqueOnly: true);
                }
                finally
                {
                    commands.ShadowDepthDiagnosticSource = null;
                }
            }
        }

        private Matrix4x4 _worldSph;
        private BitArray128 visibleParts;

        public override bool PrepareRender(ICamera camera, NebulaRenderer? nr, SystemRenderer sys, bool forceCull)
        {
            _worldSph = World;

            if (Spin != Vector3.Zero)
            {
                _worldSph = (Matrix4x4.CreateRotationX((float) spinX) *
                             Matrix4x4.CreateRotationY((float) spinY) *
                             Matrix4x4.CreateRotationZ((float) spinZ)) * World;
            }

            this.sysr = sys;

            if ((sys.DrawNebulae && nr != null && nr.FogTransitionOpacity() >= 1f && Nebula != nr) ||
                (forceCull && InheritCull))
            {
                return false;
            }

            var dsq = Vector3.DistanceSquared(pos, camera.Position);

            if (TryGetMaximumLodDistance(out var maximumLodDistance))
            {
                var maxd = maximumLodDistance * sysr.Settings.LodMultiplier;
                maxd *= maxd;

                if (dsq > maxd)
                {
                    CurrentLevel = -1;
                    return false;
                }
            }

            var visible = false;

            if (Model != null)
            {
                // Shadow casters are tracked separately from camera-visible drawables.
                // Directional lights can project an off-screen object onto a visible receiver.
                if (sysr.Settings.RenderShadows)
                    sysr.AddShadowCaster(this);
                visibleParts = new BitArray128();

                for (var i = 0; i < Model.AllParts.Length; i++)
                {
                    var part = Model.AllParts[i];

                    if (!part.Active || part.Mesh == null)
                    {
                        continue;
                    }

                    var center = Vector3.Transform(part.Mesh.Center, part.LocalTransform.Matrix() * _worldSph);
                    var lvl = GetLevel(part, center, camera.Position);

                    if (lvl != -1)
                    {
                        var bsphere = new BoundingSphere(center, GetPartRadius(part));

                        if (camera.FrustumCheck(bsphere))
                        {
                            visible = true;
                            visibleParts[i] = true;
                        }
                    }
                }
            }

            if (visible)
            {
                sysr.AddObject(this);
            }

            return visible;
        }

        public override void Draw(ICamera camera, CommandBuffer commands, SystemLighting lights, NebulaRenderer nr)
        {
            if (Model != null)
            {
                Model.Update(sysr!.Game.TotalTime);

                for (var i = 0; i < Model.AllParts.Length; i++)
                {
                    if (!visibleParts[i])
                    {
                        continue;
                    }

                    var part = Model.AllParts[i];
                    var w = part.LocalTransform.Matrix() * _worldSph;
                    var center = Vector3.Transform(part.Mesh!.Center, w);
                    var lvl = GetLevel(part, center, camera.Position);

                    if (lvl == -1)
                    {
                        continue;
                    }

                    var partRadius = GetPartRadius(part);
                    var lighting = RenderHelpers.ApplyLights(lights, LightGroup, center, partRadius, nr,
                        LitAmbient, LitDynamic, NoFog);
                    var canFogCullPart = lighting.FogMode == FogModes.Linear &&
                                         (nr == null || nr.FogTransitionOpacity() >= 1f || Nebula == nr);
                    var r = partRadius + lighting.FogRange.Y;

                    if (!canFogCullPart ||
                        Vector3.DistanceSquared(camera.Position, center) <= (r * r))
                    {
                        var userData = ColorOverride is { } color ? BasicMaterial.SetDc(color) : 0;
                        part.Mesh.DrawBuffer(lvl, sysr.ResourceManager, commands, w, ref lighting, Model.MaterialAnims,
                            userData, null, OpacityMultiplier, EnvMapMaterial);
                    }
                }
            }
        }
    }
}
