// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using LibreLancer.Data.GameData;
using LibreLancer.Graphics;
using LibreLancer.Graphics.Vertices;
using LibreLancer.Resources;
using LibreLancer.Utf.Cmp;
using LibreLancer.Utf.Mat;

namespace LibreLancer.Render
{
    public abstract class RenderMaterial
    {
        private static int _key = 0;
        private static bool shadowVisibilityDebugLogged;

        public static DynamicLight? ShadowLight;
        public static Texture2D? ShadowDepthTexture;
        public static Matrix4x4 ShadowViewProjection;
        public static Matrix4x4 ShadowFarViewProjection;
        public static Vector3 ShadowCameraPosition;
        public static float ShadowMapTexelSize;
        public static float ShadowCascadeSplit;
        public static float ShadowBias = 0.0015f;
        public static bool VisualizeShadowVisibility =
            Environment.GetEnvironmentVariable("LANCER_VISUALIZE_SHADOW_VISIBILITY") == "1";
        public static bool VisualizeShadowCoordinates =
            Environment.GetEnvironmentVariable("LANCER_VISUALIZE_SHADOW_COORDINATES") == "1";
        public static bool VisualizeShadowReceiverDepth =
            Environment.GetEnvironmentVariable("LANCER_VISUALIZE_SHADOW_RECEIVER_DEPTH") == "1";
        public static bool VisualizeShadowComparison =
            Environment.GetEnvironmentVariable("LANCER_VISUALIZE_SHADOW_COMPARISON") == "1";
        public static Texture2D? ParticleSceneDepthTexture;
        public static float ParticleSoftness;
        public static Vector2 ParticleSceneDepthViewportOrigin;

        public int Key { get; private set; }

        protected RenderMaterial(ResourceManager? library)
        {
            Library = library;
            Key = Interlocked.Increment(ref _key);
        }

        public static bool VertexLighting = false;
        public MaterialAnim? MaterialAnim;
        public WorldMatrixHandle World = new();
        public ResourceManager? Library;
        public bool Fade = false;
        public bool DepthOnlyPass;
        public float FadeNear = 0;
        public float FadeFar = 0;
        public float OpacityMultiplier = 1;

        internal void SetFadeState(bool enabled, float near, float far)
        {
            Fade = enabled;
            FadeNear = enabled ? near : 0;
            FadeFar = enabled ? far : 0;
        }
        public string? EnvMap;
        public StorageBuffer? Bones;
        public int BufferOffset;
        public abstract void Use(RenderContext rstate, IVertexType vertextype, ref Lighting lights, int userData);
        public virtual void AfterDraw(RenderContext rstate) { }
        public abstract bool IsTransparent { get; }

        public virtual bool DisableCull
        {
            get { return false; }
        }

        public bool DoubleSided = false;
        private Texture?[] textures = new Texture?[8];
        private bool[] loaded = new bool[8];

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct PackedLight
        {
            public Vector3 Position;
            public float Type;
            public Color3f Diffuse;
            public float Range;
            public Color3f Ambient;
            private float _padding0;
            public Vector3 Attentuation;
            private float _padding1;
            public Vector3 Direction;
            public float Shadow;
            public float Spotlight;
            public float Falloff;
            public float Theta;
            public float Phi;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct ShaderLighting
        {
            public Vector2 FogRange;
            public float UseLighting;
            public float FogMode;
            public Color3f AmbientColor;
            public float LightCount;
            public Color3f FogColor;
            public float RenderColorSpaceValue;
            public PackedLight Light0;
            public PackedLight Light1;
            public PackedLight Light2;
            public PackedLight Light3;
            public PackedLight Light4;
            public PackedLight Light5;
            public PackedLight Light6;
            public PackedLight Light7;
            public PackedLight Light8;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct WorldBuffer
        {
            public Matrix4x4 WorldMatrix;
            public Matrix4x4 NormalMatrix;
        }

        protected unsafe void SetWorld(Shader shader, Matrix4x4 world, Matrix4x4 normal)
        {
            shader.UniformBlockTag(0) = ulong.MaxValue;
            var b = new WorldBuffer() { WorldMatrix = world, NormalMatrix = normal };
            shader.SetUniformBlock(0, ref b);
        }

        protected unsafe void SetWorld(Shader shader)
        {
            if (World.Source == (Matrix4x4*) 0)
            {
                SetWorld(shader, Matrix4x4.Identity, Matrix4x4.Identity);
            }
            else if (shader.HasUniformBlock(0) &&
                     World.ID == ulong.MaxValue || shader.UniformBlockTag(0) != World.ID)
            {
                shader.SetUniformBlock(0, ref Unsafe.AsRef<WorldBuffer>(World.Source), true);
                shader.UniformBlockTag(0) = World.ID;
            }
        }

        public static unsafe void SetLights(Shader shader, ref Lighting lighting, long frameNumber,
            bool hdrOutputActive)
        {
            var data = new ShaderLighting
            {
                UseLighting = lighting.Enabled ? 1 : 0,
                // fog
                FogMode = (float) lighting.FogMode,
                FogRange = lighting.FogRange,
                FogColor = lighting.FogColor,
                AmbientColor = lighting.Ambient,
                RenderColorSpaceValue = hdrOutputActive ? 1f : 0f
            };

            if (!lighting.Enabled)
            {
                shader.SetUniformBlock<ShaderLighting>(2, ref data, false, 3 * sizeof(Vector4));
                return;
            }

            var lt = 0;
            var lights = new Span<PackedLight>(&data.Light0, 9);

            // Ambient-only lighting (for example with dynamic lighting disabled) has no
            // source-light owner. Keep that valid Lighting state from dereferencing null.
            var sourceLighting = lighting.Lights.SourceLighting;
            if (sourceLighting != null)
            {
                var compactSelection = lighting.Lights.HasCompactSourceLightSelection == 1;
                var selectedCount = compactSelection
                    ? Math.Min(lighting.Lights.SelectedSourceLightCount, lights.Length)
                    : sourceLighting.FrameLights.Count;
                for (var i = 0; i < selectedCount; i++)
                {
                    var sourceIndex = compactSelection
                        ? (int)((lighting.Lights.SelectedSourceLightIndices >> (i * 8)) & 0xFF)
                        : i;
                    if (sourceIndex >= sourceLighting.FrameLights.Count ||
                        (!compactSelection && !lighting.Lights.SourceEnabled[sourceIndex]))
                    {
                        continue;
                    }

                    var source = sourceLighting.FrameLights[sourceIndex];
                    PackLight(ref lights[lt], source.Light, ReferenceEquals(source, ShadowLight));
                    lt++;

                    if (lt >= lights.Length)
                    {
                        break;
                    }
                }
            }

            if (lighting.Lights.NebulaCount > 0 && lt < lights.Length)
                PackLight(ref lights[lt++], lighting.Lights.Nebula0, false);

            data.LightCount = lt;
            var szCount = 3 * sizeof(Vector4) + // header
                          lt * sizeof(PackedLight); // lights
            shader.SetUniformBlock<ShaderLighting>(2, ref data, false, szCount);
        }

        private static void PackLight(ref PackedLight packed, RenderLight src, bool shadow)
        {
            packed = default;
            packed.Position = src.Position;
            packed.Attentuation = src.Attenuation;
            packed.Direction = src.Direction;
            packed.Shadow = shadow ? 1f : 0f;
            packed.Diffuse = src.Color;
            packed.Ambient = src.Ambient;
            packed.Range = src.Range;

            if (src.Kind == LightKind.Spotlight)
            {
                packed.Spotlight = 1;
                packed.Theta = MathF.Cos(MathHelper.DegreesToRadians(src.Theta) * 0.5f);
                packed.Phi = MathF.Cos(MathHelper.DegreesToRadians(src.Phi) * 0.5f);
                packed.Falloff = src.Falloff;
            }

            if (src.Kind is LightKind.Point or LightKind.Spotlight)
                packed.Type = 1;
            else if (src.Kind == LightKind.PointAttenCurve)
                packed.Type = 2;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct ShadowParameters
        {
            public Matrix4x4 ViewProjection;
            public Matrix4x4 FarViewProjection;
            public Vector4 Values;
            public Vector4 CameraAndSplit;
        }

        protected static void SetShadowParameters(Shader shader, RenderContext context, float debugMode = 0f)
        {
            if (ShadowLight == null || ShadowDepthTexture == null)
                return;
            if (VisualizeShadowVisibility && !shadowVisibilityDebugLogged)
            {
                shadowVisibilityDebugLogged = true;
                FLLog.Info("Graphics", "Shadow visibility visualization is active");
            }
            var parameters = new ShadowParameters
            {
                ViewProjection = ShadowViewProjection,
                FarViewProjection = ShadowFarViewProjection,
                Values = new Vector4(ShadowBias, ShadowMapTexelSize,
                    context.HasFeature(GraphicsFeature.ZeroToOneClipDepth) ? 0.0f : 1.0f,
                    debugMode),
                CameraAndSplit = new Vector4(ShadowCameraPosition, ShadowCascadeSplit)
            };
            shader.SetUniformBlock(7, ref parameters);
            context.Textures[6] = ShadowDepthTexture;
            context.Samplers[6] = new SamplerState(TextureFiltering.Nearest,
                WrapMode.ClampToEdge, WrapMode.ClampToEdge);
        }

        protected Texture? GetTexture(int cacheIndex, string? tex, bool bindNull = true)
        {
            if (tex == null || Library is null)
            {
                return bindNull ? Library?.FindTexture(ResourceManager.NullTextureName) : null;
            }

            textures[cacheIndex] ??= Library.FindTexture(tex);
            var texture = textures[cacheIndex];

            if (texture == null)
            {
                return texture;
            }

            if (texture.IsDisposed)
            {
                textures[cacheIndex] = Library.FindTexture(tex);
            }

            return textures[cacheIndex];
        }

        protected void SetTextureCoordinates(Shader shader, SamplerFlags t0, SamplerFlags t1 = 0, SamplerFlags t2 = 0,
            SamplerFlags t3 = 0)
        {
            Vector4i flags = new(
                (t0 & SamplerFlags.SecondUV) == SamplerFlags.SecondUV ? 1 : 0,
                (t1 & SamplerFlags.SecondUV) == SamplerFlags.SecondUV ? 1 : 0,
                (t2 & SamplerFlags.SecondUV) == SamplerFlags.SecondUV ? 1 : 0,
                (t3 & SamplerFlags.SecondUV) == SamplerFlags.SecondUV ? 1 : 0
            );

            if (shader.HasUniformBlock(5))
            {
                shader.SetUniformBlock(5, ref flags);
            }
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct Flags2
        {
            public Vector4i A;
            public Vector4i B;
        }

        protected void SetTextureCoordinates(Shader shader, SamplerFlags t0, SamplerFlags t1, SamplerFlags t2,
            SamplerFlags t3, SamplerFlags t4, SamplerFlags t5 = 0)
        {
            var f2 = new Flags2
            {
                A = new(
                    (t0 & SamplerFlags.SecondUV) == SamplerFlags.SecondUV ? 1 : 0,
                    (t1 & SamplerFlags.SecondUV) == SamplerFlags.SecondUV ? 1 : 0,
                    (t2 & SamplerFlags.SecondUV) == SamplerFlags.SecondUV ? 1 : 0,
                    (t3 & SamplerFlags.SecondUV) == SamplerFlags.SecondUV ? 1 : 0
                ),
                B = new(
                    (t4 & SamplerFlags.SecondUV) == SamplerFlags.SecondUV ? 1 : 0,
                    (t5 & SamplerFlags.SecondUV) == SamplerFlags.SecondUV ? 1 : 0,
                    0, 0
                )
            };

            if (shader.HasUniformBlock(5))
            {
                shader.SetUniformBlock(5, ref f2);
            }
        }

        // Diagnostic only: LANCER_TRACE_GRADIENT_TEXTURES=1 logs gradient texture bindings.
        private static readonly bool BindTextureTrace =
            Environment.GetEnvironmentVariable("LANCER_TRACE_GRADIENT_TEXTURES") == "1";

        protected void BindTexture(RenderContext rstate, int cacheidx, string? tex, int unit, SamplerFlags flags,
            string? nullName = null)
        {
            if (tex == null)
            {
                tex = nullName ?? ResourceManager.NullTextureName;
            }

            if (textures[cacheidx] == null || !loaded[cacheidx])
            {
                var found = Library?.FindTexture(tex);
                if (found is Texture2D texture2D)
                {
                    textures[cacheidx] = texture2D;
                    loaded[cacheidx] = true;
                }
                else
                {
                    textures[cacheidx] = found == null
                        ? null
                        : Library?.FindTexture(ResourceManager.NullTextureName) as Texture2D;
                    loaded[cacheidx] = found != null;
                }
            }

            if (BindTextureTrace && tex.Contains("gradient", StringComparison.OrdinalIgnoreCase))
                Console.WriteLine($"BINDTEXTURE {tex} resolved={textures[cacheidx]?.GetType().Name} format={(textures[cacheidx] as Texture2D)?.Format} disposed={(textures[cacheidx] as Texture2D)?.IsDisposed} unit={unit} flags={flags}");
            if (textures[cacheidx] is Texture2D cachedTexture && cachedTexture.IsDisposed)
            {
                var found = Library?.FindTexture(tex);
                if (found is Texture2D replacement && !replacement.IsDisposed)
                {
                    textures[cacheidx] = replacement;
                    loaded[cacheidx] = true;
                }
                else
                {
                    textures[cacheidx] = found == null
                        ? null
                        : Library?.FindTexture(ResourceManager.NullTextureName) as Texture2D;
                    loaded[cacheidx] = found != null;
                }
            }

            var texture = textures[cacheidx] as Texture2D;
            if (texture == null)
            {
                texture = Library?.FindTexture(ResourceManager.NullTextureName) as Texture2D;
            }

            var wrapS = WrapMode.Repeat;
            var wrapT = WrapMode.Repeat;
            if ((flags & SamplerFlags.ClampToEdgeU) == SamplerFlags.ClampToEdgeU)
            {
                wrapS = WrapMode.ClampToEdge;
            }
            if ((flags & SamplerFlags.ClampToEdgeV) == SamplerFlags.ClampToEdgeV)
            {
                wrapT = WrapMode.ClampToEdge;
            }
            if ((flags & SamplerFlags.MirrorRepeatU) == SamplerFlags.MirrorRepeatU)
            {
                wrapS = WrapMode.MirroredRepeat;
            }
            if ((flags & SamplerFlags.MirrorRepeatV) == SamplerFlags.MirrorRepeatV)
            {
                wrapT = WrapMode.MirroredRepeat;
            }
            rstate.Textures[unit] = texture;
            rstate.Samplers[unit] = new(rstate.PreferredFilterLevel, wrapS, wrapT);
        }
    }
}
