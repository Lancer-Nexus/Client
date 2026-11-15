// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System.Numerics;
using LibreLancer.Data.GameData;
using LibreLancer.Graphics;
using LibreLancer.World;

namespace LibreLancer.Render
{
    // Renders vis_beam
    public class ProjectileRenderer : ObjectRenderer
    {
        public ProjectileManager Projectiles;
        private Projectile[] toRender;
        private int renderCount = 0;
        private BeamsBuffer beams = null!;
        private bool renderBeams;
        private ICamera frameCamera = null!;
        private bool profileProjectileEffectCulling;

        public ProjectileRenderer(ProjectileManager projs)
        {
            Projectiles = projs;
            toRender = new Projectile[Projectiles.Projectiles.Length];
        }

        public override bool PrepareRender(ICamera camera, NebulaRenderer nr, SystemRenderer sys, bool forceCull)
        {
            frameCamera = camera;
            profileProjectileEffectCulling = sys.RenderContext.GpuTimingEnabled;
            beams = sys.Beams;
            renderBeams = sys.Settings.RenderProjectileBeams;
            renderCount = 0;
            foreach (var i in Projectiles.Ids.GetAllocated())
            {
                ref var projectile = ref Projectiles.Projectiles[i];
                if (!projectile.Alive)
                    continue;
                if (projectile.Effect != null)
                {
                    projectile.Effect!.Resources = sys.ResourceManager;
                    projectile.Effect!.Pool = sys.FxPool;
                    if (profileProjectileEffectCulling)
                        GpuPassProfile.RecordProjectileEffectCull(
                            projectile.Effect.HasCullBounds, projectile.Effect.Culled);
                }

                if (sys.Settings.RenderTransientEffectLights &&
                    projectile.Data.TravelFx is
                    {
                        DynamicLightAnimation: { Duration: > 0 }
                    } travelFx &&
                    float.IsFinite(travelFx.LightRadius) && travelFx.LightRadius > 0 &&
                    TryUpdateTravelEffectLight(projectile.TravelEffectLight ??= new DynamicLight(),
                        travelFx, projectile.Time, projectile.Position,
                        projectile.Owner.RenderComponent?.LightGroup ?? 0))
                {
                    sys.SystemLighting.AddFrameLight(projectile.TravelEffectLight!, true);
                }

                toRender[renderCount++] = projectile;
            }

            if (renderCount > 0)
            {
                sys.AddObject(this);
            }

            return true;
        }

        internal static bool TryUpdateTravelEffectLight(DynamicLight light, ResolvedFx? effect,
            float age, Vector3 position, int lightGroup)
        {
            if (effect?.DynamicLightAnimation is not { Duration: > 0 } animation ||
                !float.IsFinite(effect.LightRadius) || effect.LightRadius <= 0)
            {
                light.Active = false;
                return false;
            }

            light.Active = true;
            light.LightGroup = lightGroup;
            light.Light = ParticleEffectRenderer.CreateEffectLight(animation, age,
                effect.LightTimeScale, effect.LightRadius, position);
            return true;
        }
        public override bool OutOfView(ICamera camera)
        {
            return false;
        }
        public override void Update(double time, Transform3D transform)
        {
            for (var i = 0; i < renderCount; i++)
            {
                var p = toRender[i];
                if (p.Effect is { } effect)
                {
                    effect.Update(time, Matrix4x4.CreateTranslation(p.Position), 0);
                    effect.UpdateCull(frameCamera);
                }
            }
        }
        public override void Draw(ICamera camera, CommandBuffer commands, SystemLighting lights, NebulaRenderer nr)
        {
            for (var i = 0; i < renderCount; i++)
            {
                var p = toRender[i];
                if (renderBeams)
                {
                    var currDist = (p.Position - p.Start).Length();
                    if (p.Data.Munition.ConstEffect_Spear != null)
                        beams.AddBeamSpear(p.Position, p.Normal.Normalized(), p.Data.Munition.ConstEffect_Spear, currDist);

                    if (p.Data.Munition.ConstEffect_Bolt != null)
                        beams.AddBeamBolt(p.Position, p.Normal.Normalized(), p.Data.Munition.ConstEffect_Bolt, currDist);
                }

                if (p.Effect is { Culled: false } effect)
                    effect.Draw(Matrix4x4.CreateTranslation(p.Position), 0);
            }
        }
    }
}
