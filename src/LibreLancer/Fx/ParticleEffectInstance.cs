// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using System.Threading;
using LibreLancer.Data.Schema.Effects;
using LibreLancer.Resources;

namespace LibreLancer.Fx
{
    public static class FxRandom
    {
        private static int seed = Environment.TickCount;
        private static readonly ThreadLocal<Random> random = new(() => new Random(Interlocked.Increment(ref seed)));
        [ThreadStatic] private static Random? instanceRandom;
        private static int captureSeed;
        private static int captureActive;

        public static void BeginDeterministicCapture(int seed)
        {
            Volatile.Write(ref captureSeed, seed);
            Volatile.Write(ref captureActive, 1);
        }

        public static void EndDeterministicCapture() => Volatile.Write(ref captureActive, 0);

        public static Random? CreateInstanceRandom(string nickname, Vector3 position)
        {
            if (Volatile.Read(ref captureActive) == 0)
                return null;

            unchecked
            {
                uint hash = 2166136261;
                void Add(uint value)
                {
                    for (var i = 0; i < 4; i++)
                    {
                        hash = (hash ^ (byte)value) * 16777619;
                        value >>= 8;
                    }
                }

                Add((uint)Volatile.Read(ref captureSeed));
                foreach (var character in nickname.ToUpperInvariant())
                {
                    hash = (hash ^ (byte)character) * 16777619;
                    hash = (hash ^ (byte)(character >> 8)) * 16777619;
                }
                Add((uint)BitConverter.SingleToInt32Bits(position.X));
                Add((uint)BitConverter.SingleToInt32Bits(position.Y));
                Add((uint)BitConverter.SingleToInt32Bits(position.Z));
                return new Random((int)(hash & 0x7FFFFFFF));
            }
        }

        public readonly struct InstanceRandomScope : IDisposable
        {
            private readonly Random? previous;

            internal InstanceRandomScope(Random? current)
            {
                previous = instanceRandom;
                instanceRandom = Volatile.Read(ref captureActive) != 0 ? current : null;
            }

            public void Dispose() => instanceRandom = previous;
        }

        public static InstanceRandomScope UseInstanceRandom(Random? current) => new(current);

        public static float NextFloat(float min, float max) =>
            (instanceRandom ?? random.Value!).NextFloat(min, max);
    }

    public struct EmitterState
    {
        public double NextEmitCount;
        public int Count;
        public bool Initialized;
    }

    public class ParticleEffectInstance
    {
        private static int _id;
        private readonly int id;

        public override string ToString()
        {
            return $"Instance {id:X}";
        }

        public int DrawIndex; // needed to fix multiple fx spawned by fuse

        public ParticleEffectPool Pool = null!;
        public ResourceManager Resources = null!;
        public ParticleEffect Effect;

        public EmitterState[] Emitters;
        private double globaltime = 0;
        public double GlobalTime => globaltime;

        public ParticleBuffer Buffer;
        private readonly Dictionary<(int Appearance, int Particle), ParticleEffectInstance> childEffects = [];
        private HashSet<int>? activeChildParticleScratch;
        private List<(int Appearance, int Particle)>? staleChildEffectScratch;
        private int nextParticleId;
        private Random? captureRandom;

        public Matrix4x4[] NodeTransforms;
        public Matrix4x4[] EmitterParticleSpawnTransforms;

        public int CountAll()
        {
            int total = 0;
            for (var i = 0; i < Effect.Appearances.Count; i++)
            {
                total += Buffer.GetCount(i);
            }
            return total;
        }

        public bool IsFinished()
        {
            for (var i = 0; i < Emitters.Length; i++)
            {
                if (Emitters[i].Count > 0)
                {
                    return false;
                }
            }

            return Effect.Emitters.All(t => !t.Enabled || !(globaltime < t.Emitter.NodeLifeSpan));
        }

        public ParticleEffectInstance(ParticleEffect fx)
        {
            id = Interlocked.Increment(ref _id);
            Emitters = new EmitterState[fx.Emitters.Count];
            Buffer = new ParticleBuffer(fx.ParticleCounts);
            Effect = fx;

            //Code suggested by Callum
            NodeTransforms = new Matrix4x4[fx.NodeCount];
            NodeTransforms.AsSpan().Fill(Matrix4x4.Identity);

            EmitterParticleSpawnTransforms = new Matrix4x4[fx.EmitterNodeCount];
            EmitterParticleSpawnTransforms.AsSpan().Fill(Matrix4x4.Identity);
        }

        public void Reset()
        {
            globaltime = 0;
            captureRandom = null;
            Buffer.Reset();
            Array.Clear(Emitters);
            childEffects.Clear();

            //Code suggested by Callum
            NodeTransforms.AsSpan().Fill(Matrix4x4.Identity);
            EmitterParticleSpawnTransforms.AsSpan().Fill(Matrix4x4.Identity);
        }

        public ParticleEffectInstance GetOrCreateChildEffect(int appearanceIndex, int particleId,
            ParticleEffect effect)
        {
            var key = (appearanceIndex, particleId);
            if (!childEffects.TryGetValue(key, out var child) || child.Effect != effect)
            {
                child = new ParticleEffectInstance(effect);
                childEffects[key] = child;
            }

            child.Pool = Pool;
            child.Resources = Resources;
            child.DrawIndex = DrawIndex;
            return child;
        }

        public bool TryGetChildEffect(int appearanceIndex, int particleId,
            [MaybeNullWhen(false)] out ParticleEffectInstance effect) =>
            childEffects.TryGetValue((appearanceIndex, particleId), out effect);

        internal HashSet<int> BeginChildParticleUpdate()
        {
            var activeParticles = activeChildParticleScratch ??= [];
            activeParticles.Clear();
            return activeParticles;
        }

        public void RemoveUnusedChildEffects(int appearanceIndex, HashSet<int> activeParticles)
        {
            if (childEffects.Count == 0) return;

            var stale = staleChildEffectScratch ??= [];
            stale.Clear();
            foreach (var pair in childEffects)
            {
                if (pair.Key.Appearance == appearanceIndex &&
                    !activeParticles.Contains(pair.Key.Particle))
                    stale.Add(pair.Key);
            }

            foreach (var key in stale)
                childEffects.Remove(key);
        }

        public int AllocateParticleId() => ++nextParticleId;

        public double LastTime => lasttime;

        private double lasttime = 0;
        public Vector3 Position = Vector3.Zero;

        public bool Culled = false;

        public bool HasCullBounds { get; private set; }

        public void UpdateCull(ICamera camera)
        {
            if (!IsFinite(Position) || !TryGetCullRadius(out var radius, 0))
            {
                HasCullBounds = false;
                Culled = false;
                return;
            }

            HasCullBounds = true;
            Culled = !camera.FrustumCheck(new BoundingSphere(Position, radius));
        }

        private bool HasLiveChildEffects()
        {
            for (var i = 0; i < Effect.Appearances.Count; i++)
            {
                if (Effect.Appearances[i].Appearance is FxParticleAppearance { LifeEffect: not null } &&
                    Buffer.GetCount(i) > 0)
                    return true;
            }

            return false;
        }

        private bool TryGetCullRadius(out float radius, int depth)
        {
            radius = 0;
            if (depth > 16 || !IsFinite(Position))
                return false;

            if (!HasLiveChildEffects() && float.IsFinite(Effect.Radius) && Effect.Radius >= 0)
            {
                radius = Effect.Radius;
                return true;
            }

            for (var appearanceIndex = 0; appearanceIndex < Effect.Appearances.Count; appearanceIndex++)
            {
                var appearanceNode = Effect.Appearances[appearanceIndex];
                if (!appearanceNode.Enabled)
                    continue;

                var appearance = appearanceNode.Appearance;
                var count = Buffer.GetCount(appearanceIndex);
                if (appearance is FxParticleAppearance particleAppearance)
                {
                    if (particleAppearance.LifeEffect == null)
                        continue;

                    for (var particleIndex = 0; particleIndex < count; particleIndex++)
                    {
                        ref var particle = ref Buffer[appearanceIndex, particleIndex];
                        if (!TryGetChildEffect(appearanceIndex, particle.Id, out var child))
                            continue;
                        if (!child.TryGetCullRadius(out var childRadius, depth + 1))
                            return false;

                        var childDistance = Vector3.Distance(Position, child.Position);
                        if (!float.IsFinite(childDistance))
                            return false;
                        radius = Math.Max(radius, childDistance + childRadius);
                    }

                    continue;
                }

                // These appearances do not emit geometry in the current runtime.
                if (appearance is FxMeshAppearance || appearance.GetType() == typeof(FxAppearance))
                    continue;

                if (!TryGetParticleExtent(appearance, out var extent))
                    return false;

                var nodeTransform = NodeTransforms[appearanceNode.NodeIdx];
                var nodeOrigin = Vector3.Transform(Vector3.Zero, nodeTransform);
                var nodeOffset = Vector3.Distance(Position, nodeOrigin);
                if (!IsFinite(nodeOrigin) || !float.IsFinite(nodeOffset))
                    return false;

                for (var particleIndex = 0; particleIndex < count; particleIndex++)
                {
                    ref var particle = ref Buffer[appearanceIndex, particleIndex];
                    var particleDistanceSquared = particle.Position.LengthSquared();
                    if (!float.IsFinite(particleDistanceSquared))
                        return false;

                    var distanceLimit = radius - nodeOffset - extent;
                    var motionBlur = appearance is FxBasicAppearance { MotionBlur: true };
                    var velocityLengthSquared = 0f;
                    if (motionBlur)
                    {
                        var velocity = Vector3.TransformNormal(particle.Velocity, nodeTransform);
                        velocityLengthSquared = velocity.LengthSquared();
                        if (!IsFinite(velocity) || !float.IsFinite(velocityLengthSquared))
                            return false;
                    }

                    // Most particles cannot extend the current maximum radius. Reject them
                    // using squared distances before doing any square roots. For motion blur,
                    // Cauchy-Schwarz gives a conservative upper bound for
                    // |position| + 0.03 * |velocity|; overflow simply disables this shortcut.
                    if (distanceLimit >= 0)
                    {
                        var limitSquared = distanceLimit * distanceLimit;
                        if (!motionBlur && particleDistanceSquared <= limitSquared)
                            continue;

                        if (motionBlur)
                        {
                            const float motionBlurDistanceScale = 0.03f;
                            var combinedSquared = (1f + motionBlurDistanceScale * motionBlurDistanceScale) *
                                                  (particleDistanceSquared + velocityLengthSquared);
                            if (float.IsFinite(combinedSquared) && combinedSquared <= limitSquared)
                                continue;
                        }
                    }

                    var particleDistance = MathF.Sqrt(particleDistanceSquared);
                    var particleExtent = extent + (motionBlur
                        ? MathF.Sqrt(velocityLengthSquared) * 0.03f
                        : 0f);
                    if (!float.IsFinite(particleExtent)) return false;
                    radius = Math.Max(radius, nodeOffset + particleDistance + particleExtent);
                }
            }

            return float.IsFinite(radius) && radius >= 0;
        }

        private static bool TryGetParticleExtent(FxAppearance appearance, out float extent)
        {
            switch (appearance)
            {
                case FLBeamAppearance beam:
                    extent = beam.Width.GetMax(true) * 0.5f;
                    break;
                case FxRectAppearance rect:
                {
                    var scale = rect.Scale.GetMax(true);
                    var length = rect.Length.GetMax(true) * scale;
                    var width = rect.Width.GetMax(true) * scale;
                    extent = length + MathF.Sqrt(length * length + width * width);
                    break;
                }
                case FxOrientedAppearance oriented:
                {
                    var width = oriented.Width?.GetMax(true) ?? 1f;
                    var height = oriented.Height?.GetMax(true) ?? 1f;
                    extent = MathF.Sqrt(width * width + height * height);
                    break;
                }
                case FxPerpAppearance perpendicular:
                    extent = perpendicular.Size.GetMax(true);
                    break;
                case FxBasicAppearance basic:
                {
                    var size = basic.Size.GetMax(true);
                    var aspect = basic.HToVAspect?.GetMax(true) ?? 1f;
                    extent = MathF.Sqrt(size * size * aspect * aspect + size * size);
                    break;
                }
                default:
                    extent = 0;
                    return false;
            }

            return float.IsFinite(extent) && extent >= 0;
        }

        private static bool IsFinite(Vector3 value) =>
            float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);

        public void Update(double delta, Matrix4x4 transform, float sparam)
        {
            if ((ParticleEffectPool?)Pool == null)
            {
                return;
            }

            Position = Vector3.Transform(Vector3.Zero, transform);
            captureRandom ??= FxRandom.CreateInstanceRandom(Effect.Nickname, Position);
            using var randomScope = FxRandom.UseInstanceRandom(captureRandom);
            lasttime = globaltime;
            globaltime += delta;

            //Traverses the transformation tree recursively starting from "currentNodeReference" node, updating each transform for every node
            void TraverseTree(Matrix4x4 currentTransform, NodeReference currentNodeReference)
            {
                if (!currentNodeReference.IsAttachmentNode)
                {
                    if(currentNodeReference.Node.Transform.HasTransform)
                    {
                        Matrix4x4 otherTransform=currentNodeReference.Node.Transform.GetTransform(sparam, (float) globaltime);
                        if (!otherTransform.IsIdentity)
                            currentTransform = otherTransform*currentTransform;
                    }
                    NodeTransforms[currentNodeReference.NodeIdx]=currentTransform;
                }

                //Traverse children
                foreach (NodeReference currentChildNodeReference in currentNodeReference.Children)
                {
                    TraverseTree(currentTransform, currentChildNodeReference);
                }
            }

            //Update transformation tree
            foreach (NodeReference currentNodeReference in Effect.Tree)
            {
                Matrix4x4 currentTransform = currentNodeReference.IsAttachmentNode ? transform : Matrix4x4.Identity;
                TraverseTree(currentTransform, currentNodeReference);
            }

            // Update particles
            for (var i = 0; i < Effect.Appearances.Count; i++)
            {
                var app = Effect.Appearances[i];
                for (int j = 0; j < app.Linked.Count; j++)
                {
                   app.Linked[j].Field.Update(this, app.Linked[j], i, transform, sparam, (float)delta);
                }
                var count = Buffer.GetCount(i);
                for (var j = 0; j < count; j++)
                {
                    ref var particle = ref Buffer[i, j];
                    particle.TimeAlive += (float) delta;
                    if (particle.TimeAlive >= particle.LifeSpan)
                    {
                        Emitters[particle.EmitterIndex].Count--;
                        Debug.Assert(Emitters[particle.EmitterIndex].Count >= 0);
                        Buffer.RemoveAt(i, j); // Usually a dequeue, can change with sparam
                        j--;
                        count--;
                    }
                    else
                    {
                        particle.Position += (float) delta * particle.Velocity;
                    }
                }
            }

            // Update emitters
            for (var i = 0; i < Effect.Emitters.Count; i++)
            {
                var r = Effect.Emitters[i];
                if(r.Enabled)
                {
                    if (r.Linked != null)
                    {

                        ref Matrix4x4 linkedAppearanceTransform=ref NodeTransforms[r.Linked.NodeIdx];
                        if(!linkedAppearanceTransform.IsIdentity)
                        {
                            if (Matrix4x4.Invert(linkedAppearanceTransform, out var linkedAppearanceInverseTransform) &&
                                IsFinite(linkedAppearanceInverseTransform))
                            {
                                // To get into the same space as the particle node first go from the emitter node into world space and then back to the particle node space.
                                var spawnTransform = NodeTransforms[r.NodeIdx] * linkedAppearanceInverseTransform;
                                EmitterParticleSpawnTransforms[r.EmitterNodeIdx] = IsFinite(spawnTransform)
                                    ? spawnTransform
                                    : NodeTransforms[r.NodeIdx];
                            }
                            else
                            {
                                // A singular linked appearance transform has no inverse; keep particles in emitter-node space.
                                EmitterParticleSpawnTransforms[r.EmitterNodeIdx] = NodeTransforms[r.NodeIdx];
                            }
                        }
                        else
                            EmitterParticleSpawnTransforms[r.EmitterNodeIdx]= NodeTransforms[r.NodeIdx];
                    }
                    r.Emitter.Update(r, i, this, delta, ref transform, sparam);
                }
            }

            for (var i = 0; i < Effect.Appearances.Count; i++)
            {
                var appearance = Effect.Appearances[i];
                if (appearance.Enabled)
                    appearance.Appearance.Update(this, appearance, i, transform, sparam, delta);
            }
        }

        private static bool IsFinite(Matrix4x4 value) =>
            float.IsFinite(value.M11) && float.IsFinite(value.M12) && float.IsFinite(value.M13) && float.IsFinite(value.M14) &&
            float.IsFinite(value.M21) && float.IsFinite(value.M22) && float.IsFinite(value.M23) && float.IsFinite(value.M24) &&
            float.IsFinite(value.M31) && float.IsFinite(value.M32) && float.IsFinite(value.M33) && float.IsFinite(value.M34) &&
            float.IsFinite(value.M41) && float.IsFinite(value.M42) && float.IsFinite(value.M43) && float.IsFinite(value.M44);

        public void Draw(Matrix4x4 transform, float sparam)
        {
            if ((ParticleEffectPool?)Pool == null)
            {
                return;
            }

            for (var i = 0; i < Effect.Appearances.Count; i++)
            {
                if (!Effect.Appearances[i].Enabled)
                {
                    continue;
                }

                Effect.Appearances[i].Appearance.Debug = Pool.Debug;
                Effect.Appearances[i].Appearance.DrawDebug = Pool.DrawDebug;
                Effect.Appearances[i].Appearance.Draw(this, Effect.Appearances[i], i, transform, sparam);
            }
        }
    }
}
