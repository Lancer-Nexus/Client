// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.Numerics;
using LibreLancer.Data;
using LibreLancer.Data.GameData;
using LibreLancer.Data.GameData.Items;
using LibreLancer.Graphics;
using LibreLancer.Resources;
using LibreLancer.World;

namespace LibreLancer.Render
{
    public class LightEquipRenderer : ObjectRenderer
    {
        private const float BASE_SIZE = 10f;
        private Vector3 pos;
        private Vector3 forward = Vector3.UnitZ;

        private SystemRenderer? sys;
        private LightEquipment equip;
        private readonly DynamicLight emittedLight = new();
        internal GameObject? OcclusionOwner { get; set; }
        public bool LightOn = true;
        private static Random rnd = new();

        public bool IsDockingLight => equip.DockingLight;

        public LightEquipRenderer(LightEquipment e)
        {
            equip = e;
            colorBulb = equip.Color;
            colorGlow = equip.GlowColor;
        }

        public void SetDockingLight(bool active)
        {
            if (LightOn == active)
                return;

            LightOn = active;
            if (active)
            {
                timer = 0;
                lt_on = true;
                colorBulb = equip.Color;
                colorGlow = equip.GlowColor;
            }
        }

        private static TextureShape bulbshape = new(ResourceManager.NullTextureName, "", new RectangleF(0, 0, 1, 1));
        private static Texture2D? bulbtex = null;
        private static TextureShape shineshape = new(ResourceManager.NullTextureName, "", new RectangleF(0, 0, 1, 1));
        private static Texture2D? shinetex = null;
        private static bool frameStart = false;

        public static void FrameStart()
        {
            frameStart = true;
        }

        private const float CULL_DISTANCE = 20000;
        private const float CULL = CULL_DISTANCE * CULL_DISTANCE;

        void DrawShine(float alpha)
        {
            sys!.Billboards.Draw(
                shinetex!,
                pos,
                new Vector2(equip.GlowSize) * 2,
                new Color4(colorGlow, alpha),
                new Vector2(shineshape.Dimensions.X, shineshape.Dimensions.Y),
                new Vector2(shineshape.Dimensions.X + shineshape.Dimensions.Width, shineshape.Dimensions.Y),
                new Vector2(shineshape.Dimensions.X, shineshape.Dimensions.Y + shineshape.Dimensions.Height),
                new Vector2(shineshape.Dimensions.X + shineshape.Dimensions.Width,
                    shineshape.Dimensions.Y + shineshape.Dimensions.Height),
                0,
                SortLayers.CORONA,
                BlendMode.Additive,
                depthTest: true
            );
        }

        public override void Draw(ICamera camera, CommandBuffer commands, SystemLighting lights, NebulaRenderer nr)
        {
            if (frameStart)
            {
                if (sys!.ResourceManager.TryGetShape("bulb", out var newBulbShape))
                {
                    bulbshape = newBulbShape!.Value;
                    bulbtex = (Texture2D?) sys.ResourceManager.FindTexture(bulbshape.Texture);
                }
                else
                {
                    bulbtex = null;
                }

                if (sys.ResourceManager.TryGetShape("shine", out var shineShape))
                {
                    shineshape = shineShape!.Value;
                    shinetex = (Texture2D?) sys.ResourceManager.FindTexture(shineshape.Texture);
                }
                else
                {
                    shinetex = null;
                }

                frameStart = false;
            }

            if (bulbtex == null || shinetex == null)
                return;

            var fade = GetViewConeFade(forward, sys!.Camera.Position - pos, equip.FlareCone);
            if (fade <= 0)
                return;

            DrawShine(fade);

            sys.Billboards.Draw(
                bulbtex,
                pos,
                new Vector2(equip.BulbSize) * 2,
                new Color4(colorBulb, fade),
                new Vector2(bulbshape.Dimensions.X, bulbshape.Dimensions.Y),
                new Vector2(bulbshape.Dimensions.X + bulbshape.Dimensions.Width, bulbshape.Dimensions.Y),
                new Vector2(bulbshape.Dimensions.X, bulbshape.Dimensions.Y + bulbshape.Dimensions.Height),
                new Vector2(bulbshape.Dimensions.X + bulbshape.Dimensions.Width,
                    bulbshape.Dimensions.Y + bulbshape.Dimensions.Height),
                0,
                SortLayers.CORONA,
                BlendMode.Additive,
                depthTest: true
            );

        }

        internal static float GetViewConeFade(Vector3 lightForward, Vector3 cameraDirection,
            Vector2? flareCone)
        {
            if (flareCone == null)
                return 1f;

            if (lightForward.LengthSquared() < 1e-8f || cameraDirection.LengthSquared() < 1e-8f)
                return 1f;

            var cosAngle = Vector3.Dot(Vector3.Normalize(lightForward), Vector3.Normalize(cameraDirection));
            // Freelancer stores the flare cone as outer, inner angles.
            var cosStart = MathF.Cos(flareCone.Value.Y * MathF.PI / 180f);
            var cosEnd = MathF.Cos(flareCone.Value.X * MathF.PI / 180f);
            if (MathF.Abs(cosStart - cosEnd) < 1e-6f)
                return cosAngle >= cosStart ? 1f : 0f;

            return MathHelper.Clamp((cosAngle - cosEnd) / (cosStart - cosEnd), 0f, 1f);
        }

        private double timer = 0;
        private bool lt_on = true;
        private Color3f colorBulb;
        private Color3f colorGlow;

        public void SetTransform(Transform3D transform)
        {
            pos = transform.Position;
            if (equip.FlareCone != null)
                forward = Vector3.Transform(new(0,0,-1), transform.Orientation);
        }

        public override void Update(double time, Transform3D transform)
        {
            if (!LightOn || sys == null)
                return;

            if (equip.Animated)
            {
                timer -= time;

                if (timer < 0)
                {
                    if (lt_on)
                    {
                        timer = equip.BlinkDuration;
                        colorBulb = equip.Color;
                        colorGlow = equip.GlowColor;
                    }
                    else
                    {
                        timer = equip.AvgDelay + rnd.NextFloat(-(equip.AvgDelay / 2f), +(equip.AvgDelay / 2f));
                        colorBulb = equip.MinColor;
                        colorGlow = equip.MinColor;
                    }

                    lt_on = !lt_on;
                }
            }
        }

        internal static bool ShouldEmitRangeLight(bool forceCull, bool lightOn, bool showLight,
            float emitRange, bool rangeIntersectsView, bool emitterOccluded = false) =>
            !forceCull && lightOn && showLight && float.IsFinite(emitRange) && emitRange > 0 &&
            rangeIntersectsView && !emitterOccluded;

        public override bool PrepareRender(ICamera camera, NebulaRenderer? nr, SystemRenderer sys, bool forceCull)
        {
            this.sys = sys;
            var showLight = !equip.Animated || !lt_on;
            var emitRange = equip.EmitRange;
            var rangeIntersectsView = float.IsFinite(emitRange) && emitRange > 0 &&
                                      camera.FrustumCheck(new BoundingSphere(pos, emitRange));
            var emitRangeCandidate = ShouldEmitRangeLight(forceCull, LightOn, showLight, emitRange,
                rangeIntersectsView);

            var visible = (
                !forceCull &&
                LightOn &&
                Vector3.DistanceSquared(camera.Position, pos) < CULL &&
                camera.FrustumCheck(new BoundingSphere(pos, equip.BulbSize * 3)) &&
                GetViewConeFade(forward, camera.Position - pos, equip.FlareCone) > 0
            );

            var checkOcclusion = visible || emitRangeCandidate;
            var emitterOccluded = false;
            if (checkOcclusion && sys.World.Physics is { } physics)
            {
                var toLight = pos - camera.Position;
                var distance = toLight.Length();
                if (distance > 0.01f && physics.PointRaycast(
                        OcclusionOwner?.PhysicsComponent?.Body,
                        camera.Position,
                        toLight / distance,
                        Math.Max(0, distance - Math.Max(0.1f, equip.BulbSize)),
                        allowDynAsteroids: true,
                        out _, out _, out _))
                {
                    emitterOccluded = true;
                }
            }

            if (ShouldEmitRangeLight(forceCull, LightOn, showLight, emitRange, rangeIntersectsView,
                    emitterOccluded))
            {
                emittedLight.LightGroup = OcclusionOwner?.RenderComponent?.LightGroup ?? 0;
                emittedLight.Active = true;
                emittedLight.Light = new RenderLight
                {
                    Kind = LightKind.Point,
                    Position = pos,
                    Attenuation = equip.EmitAttenuation,
                    Color = colorGlow,
                    Range = emitRange
                };
                sys.SystemLighting.AddFrameLight(emittedLight, true);
            }

            visible &= !emitterOccluded;

            if (visible)
            {
                sys.AddObject(this);
                return true;
            }
            else
            {
                return false;
            }

        }
    }
}
