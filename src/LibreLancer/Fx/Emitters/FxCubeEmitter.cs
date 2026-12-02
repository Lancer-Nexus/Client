// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.Numerics;
using LibreLancer.Utf.Ale;

namespace LibreLancer.Fx
{
    public class FxCubeEmitter : FxEmitter
    {
        public AlchemyCurveAnimation Width;
        public AlchemyCurveAnimation Height;
        public AlchemyCurveAnimation Depth;
        public AlchemyCurveAnimation MinSpread;
        public AlchemyCurveAnimation MaxSpread;

        public FxCubeEmitter(AlchemyNode ale) : base(ale)
        {
            Width = ale.GetCurveAnimation(AleProperty.CubeEmitter_Width)!;
            Height = ale.GetCurveAnimation(AleProperty.CubeEmitter_Height)!;
            Depth = ale.GetCurveAnimation(AleProperty.CubeEmitter_Depth)!;
            MinSpread = ale.GetCurveAnimation(AleProperty.CubeEmitter_MinSpread)!;
            MaxSpread = ale.GetCurveAnimation(AleProperty.CubeEmitter_MaxSpread)!;
        }

        public FxCubeEmitter(string name) : base(name)
        {
            Width = new(1);
            Height = new(1);
            Depth = new(1);
            MinSpread = new(0);
            MaxSpread = new(0);
        }

        public override AlchemyNode SerializeNode()
        {
            var n = base.SerializeNode();
            n.Parameters.Add(new(AleProperty.CubeEmitter_Width, Width));
            n.Parameters.Add(new(AleProperty.CubeEmitter_Height, Height));
            n.Parameters.Add(new(AleProperty.CubeEmitter_Depth, Depth));
            n.Parameters.Add(new(AleProperty.CubeEmitter_MinSpread, MinSpread));
            n.Parameters.Add(new(AleProperty.CubeEmitter_MaxSpread, MaxSpread));
            return n;
        }

        protected override void SetParticle(ParticleEffectInstance instance, EmitterReference reference, ref Particle particle, float sparam,
            float globaltime)
        {
            float w = Width.GetValue(sparam, 0) / 2;
            float h = Height.GetValue(sparam, 0) / 2;
            float d = Depth.GetValue(sparam, 0) / 2;
            float s_min = MathHelper.DegreesToRadians(MinSpread.GetValue(sparam, 0));
            float s_max = MathHelper.DegreesToRadians(MaxSpread.GetValue(sparam, 0));

            var pos = new Vector3(
                FxRandom.NextFloat(-w, w),
                FxRandom.NextFloat(-h, h),
                FxRandom.NextFloat(-d, d)
            );
            var n = RandomInCone(s_min, s_max);

            ref Matrix4x4 particleSpawnTransform = ref instance.EmitterParticleSpawnTransforms[reference.EmitterNodeIdx];
            if (!particleSpawnTransform.IsIdentity)
            {
                //TODO: Opimize
                pos=Vector3.Transform(pos, particleSpawnTransform);
                n=Vector3.TransformNormal(n, particleSpawnTransform);
            }

            var pr = pos;
            particle.Normal = n.Normalized();
            particle.Position = pr;
            particle.Velocity = n * Pressure!.GetValue(sparam, 0);
        }

        private static Vector3 RandomInCone(float minspread, float maxspread)
        {
            var angle = FxRandom.NextFloat(minspread, maxspread);
            var azimuth = FxRandom.NextFloat(-MathF.PI, MathF.PI);
            var radial = MathF.Sin(angle);
            return new Vector3(
                radial * MathF.Cos(azimuth),
                MathF.Cos(angle),
                radial * MathF.Sin(azimuth));
        }
    }
}
