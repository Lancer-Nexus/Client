// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.Numerics;
using LibreLancer.Data.GameData;
using LibreLancer.Data.Schema;
using LibreLancer.Fx;
using LibreLancer.World;

namespace LibreLancer.Render
{
	public class ParticleEffectRenderer : ObjectRenderer
	{
		public float SParam = 0f;
		public bool Active = true;
        public bool SimulateWhenCulled { get; set; }
        private SystemRenderer sys = null!;
        private ParticleEffectInstance? fx;
        public bool Finished = false;
        public int Index; // needed to fix fuses spawning multiple fx on top of each-other
        public Hardpoint? Attachment;
        private LightAnim? effectLightAnimation;
        private float effectLightRadius;
        private float effectLightTimeScale = 1f;
        private float effectLightAge;
        private DynamicLight? effectLight;

        private Matrix4x4 tr;
        private Vector3 pos;
        private float dist = float.MaxValue;
        private const float CULL_DISTANCE = 20000;
        private const float CULL = CULL_DISTANCE * CULL_DISTANCE;

        private Vector3 cameraPos;

		public ParticleEffectRenderer(ParticleEffect? effect)
		{
            if (effect == null)
            {
                Finished = true;
                return;
            }

            fx = new ParticleEffectInstance(effect);
		}

        public void Restart()
        {
            if (fx == null)
            {
                Finished = true;
                return;
            }

            fx.Reset();
            Finished = false;
            effectLightAge = 0;
        }

        public void SetEffectLight(LightAnim? animation, float radius, float timeScale = 1f)
        {
            if (animation is not { Duration: > 0 } || !float.IsFinite(radius) || radius <= 0)
                return;

            effectLightAnimation = animation;
            effectLightRadius = radius;
            effectLightTimeScale = float.IsFinite(timeScale) && timeScale > 0 ? timeScale : 1f;
            effectLight = new DynamicLight();
        }

        public override bool PrepareRender(ICamera camera, NebulaRenderer? nr, SystemRenderer sys, bool forceCull)
        {
            if (fx == null)
            {
                return false;
            }

            this.sys = sys;
            cameraPos = camera.Position;
            dist = Vector3.DistanceSquared(pos, camera.Position);
            fx.Resources = sys.ResourceManager;
            var withinDistance = dist < CULL;
            fx.Pool = Active && (withinDistance || SimulateWhenCulled) ? sys.FxPool : null!;
            if (Active && withinDistance && !forceCull)
            {
                sys.AddObject(this);
                fx.UpdateCull(camera);
                PrepareEffectLight(sys);
                return true;
            }

            return false;
        }

		public override void Update(double time, Transform3D transform)
		{
            if (fx == null)
            {
                return;
            }

            if (Attachment != null) {
                transform = Attachment.Transform * transform;
            }
			pos = transform.Position;
            dist = Vector3.DistanceSquared(pos, cameraPos);

            if (!Active || (!(dist < CULL) && !SimulateWhenCulled))
            {
                return;
            }

            tr = transform.Matrix();
            fx.DrawIndex = Index;
            fx.Update(time, tr, SParam);
            if (effectLight != null && double.IsFinite(time) && time > 0)
            {
                var ageDelta = (float)time;
                if (float.IsFinite(ageDelta))
                    effectLightAge = Math.Min(float.MaxValue, effectLightAge + ageDelta);
            }
            if (fx.IsFinished())
            {
                Finished = true;
            }
        }

        private void PrepareEffectLight(SystemRenderer system)
        {
            if (effectLight == null || effectLightAnimation == null ||
                !system.Settings.RenderTransientEffectLights)
                return;

            effectLight.LightGroup = LightGroup;
            effectLight.Active = true;
            effectLight.Light = CreateEffectLight(effectLightAnimation, effectLightAge,
                effectLightTimeScale, effectLightRadius, pos);
            system.SystemLighting.AddFrameLight(effectLight, true);
        }

        internal static RenderLight CreateEffectLight(LightAnim animation, float age,
            float timeScale, float radius, Vector3 position)
        {
            var elapsed = LightAnim.ScalePlaybackTime(age, timeScale);
            var duration = animation.Duration;
            var sampleTime = duration > 0 && float.IsFinite(duration)
                ? elapsed % duration
                : elapsed;
            var sample = animation.Sample(sampleTime);
            return new RenderLight
            {
                Kind = LightKind.PointAttenCurve,
                Position = position,
                Attenuation = new Vector3(0, -1, 1),
                Color = new Color3f(sample.Color) * sample.Intensity,
                Range = radius
            };
        }

		public override void Draw(ICamera camera, CommandBuffer commands, SystemLighting lights, NebulaRenderer nr)
		{
            if (fx == null || !sys.Settings.RenderParticleEffects)
            {
                return;
            }

            if(!fx.Culled)
            {
                fx.Draw(tr,SParam);
            }
        }

        // nice name in debugger window
        public override string ToString()
        {
            return fx == null ? "Null ParticleFx" : $"[{this.GetType().Name}] {fx.Effect.Nickname}";
        }
    }
}
