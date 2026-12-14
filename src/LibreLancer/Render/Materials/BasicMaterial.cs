// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using LibreLancer.Graphics;
using LibreLancer.Graphics.Vertices;
using LibreLancer.Resources;
using LibreLancer.Shaders;
using LibreLancer.Utf.Dfm;
using LibreLancer.Utf.Mat;
using LibreLancer.Utf.Vms;

namespace LibreLancer.Render.Materials
{
    public class BasicMaterial : RenderMaterial
    {
        public const int ForceAlpha = (1 << 31);
        public const int DcSet = (1 << 24);
        private static readonly bool LogShadowReceiverVariants =
            Environment.GetEnvironmentVariable("LANCER_LOG_SHADOW_RECEIVER_VARIANTS") == "1";
        private static readonly HashSet<string> loggedShadowReceiverVariants = new(StringComparer.Ordinal);

        public static int SetDc(Color4 color)
        {
            var x = (VertexDiffuse) color;
            x.A = 1;
            return (int) x.Pixel;
        }

        // Supplemental metadata only; GPU activation requires a tangent-capable mesh and residency.
        public SurfaceMaterialBinding? SurfaceBinding;
        private SurfaceGpuTextureLease? activeSurfaceNormal;
        private SurfaceGpuTextureLease? activeSurfaceRoughness;
        private SurfaceGpuTextureLease? activeSurfaceMetallic;
        private Texture? previousSurfaceTexture;
        private Texture? previousRoughnessTexture;
        private Texture? previousMetallicTexture;
        private SamplerState previousRoughnessSampler;
        private SamplerState previousMetallicSampler;
        private bool surfaceTextureBound;
        private bool roughnessTextureBound;
        private bool metallicTextureBound;
        private bool debugMarkerActive;
        private bool shadowLightingEnabled;
        private Texture? previousShadowTexture;
        private SamplerState previousShadowSampler;
        private bool shadowTextureBound;
        private float activeSurfaceNormalStrength;
        private volatile bool surfaceNormalLoadFailed;
        private readonly SurfaceImageRetryGate normalImageRetry = new();
        private readonly SurfaceImageRetryGate roughnessImageRetry = new();
        private readonly SurfaceImageRetryGate metallicImageRetry = new();
        private volatile bool surfaceRoughnessLoadFailed;
        private volatile bool surfaceMetallicLoadFailed;

        public string Type;

        public Color4 Dc = Color4.White;
        public string DtSampler;
        public SamplerFlags DtFlags;
        public float Oc = 1f;
        public bool OcEnabled = false;
        public bool EtEnabled = false;
        public bool BtEnabled = false;
        public bool AlphaEnabled = false;
        public bool AlphaTest = false;
        public ushort? BlendModeOverride;
        public Color4 Ec = Color4.White;
        public string EtSampler;
        public SamplerFlags EtFlags;
        private float normalStrength = 1;
        public float NormalStrength
        {
            get => normalStrength;
            set {
                if (!float.IsFinite(value) || value < 0 || value > 16) throw new ArgumentOutOfRangeException(nameof(value));
                normalStrength = value;
            }
        }
        public string NmSampler;
        public SamplerFlags NmFlags;
        internal int NormalMapUvChannel => !string.IsNullOrWhiteSpace(NmSampler)
            ? (NmFlags & SamplerFlags.SecondUV) != 0 ? 1 : 0
            : SurfaceBinding?.Normal is not null ? SurfaceBinding.NormalUvChannel : 0;
        internal SamplerFlags GetNormalMapSamplerFlags(bool useSurfaceNormal)
        {
            if (!useSurfaceNormal || !string.IsNullOrWhiteSpace(NmSampler)) return NmFlags;
            return SurfaceBinding?.NormalUvChannel == 1
                ? NmFlags | SamplerFlags.SecondUV
                : NmFlags & ~SamplerFlags.SecondUV;
        }
        public string MtSampler;
        public SamplerFlags MtFlags;
        public string RtSampler;
        public SamplerFlags RtFlags;
        public string BtSampler;
        public SamplerFlags BtFlags;
        public float? Metallic;
        public float? Roughness;
        public bool SecondaryBtEnabled;
        public string? SecondaryBtSampler;
        public SamplerFlags SecondaryBtFlags;
        public bool SecondaryBtMaskSelectEnabled;
        public bool IllumDetailMapEnabled;
        public bool ForcePbr;
        public bool SuppressDxt1AlphaForPbr;
        public bool PbrVertexColorEnabled = true;
        public bool PbrDetailMapMaskByDiffuseAlpha;
        public bool PbrOpaqueOutput;
        public bool DetailMapTilingEnabled;
        public float DetailMapTileRate = 1f;
        public float DetailMapSecondaryTileRate = 1f;
        public float DetailMapFlipU;
        public float DetailMapFlipV;
        public Vector3 PbrAmbientScale = Vector3.One;
        public bool Glass;

        public BasicMaterial(string type, ResourceManager library) : base(library)
        {
            Type = type;
        }

        [Flags]
        private enum PBRFeatures : uint
        {
            NORMALMAP = (1 << 0),
            METALMAP = (1 << 1),
            ROUGHMAP = (1 << 2),
            ET_ENABLED = (1 << 3),
            VERTEX_TEXTURE2 = (1 << 4),
            VERTEX_LIGHTING = (1 << 5),
            ENVMAP = (1 << 6),
            DEPTH_ONLY = (1 << 7),
            SHADOWMAP = (1 << 8),
            PBR_VIEW_VECTOR = (1 << 9)
        }

        private Shader GetPBRShader(IVertexType vertexType, bool useEnvMapping)
        {
            var caps = (PBRFeatures) 0;
            if (!string.IsNullOrEmpty(RtSampler))
                caps |= PBRFeatures.ROUGHMAP;
            if (activeSurfaceRoughness != null)
                caps |= PBRFeatures.ROUGHMAP;
            var hasNormalMapTangents = vertexType is not DfmVertex;
            if (hasNormalMapTangents && (!string.IsNullOrEmpty(NmSampler) || activeSurfaceNormal != null))
                caps |= PBRFeatures.NORMALMAP;
            if (!string.IsNullOrEmpty(MtSampler))
                caps |= PBRFeatures.METALMAP;
            if (activeSurfaceMetallic != null)
                caps |= PBRFeatures.METALMAP;
            if (EtEnabled)
                caps |= PBRFeatures.ET_ENABLED;
            if (DepthOnlyPass)
                caps |= PBRFeatures.DEPTH_ONLY;
            if (shadowLightingEnabled)
                caps |= PBRFeatures.SHADOWMAP;
            caps |= PBRFeatures.PBR_VIEW_VECTOR;
            if (VertexLighting)
                caps |= PBRFeatures.VERTEX_LIGHTING;
            if (useEnvMapping)
                caps |= PBRFeatures.ENVMAP;

            if (vertexType is VertexPositionNormalTextureTangent or DfmVertex or DfmTangentVertex)
            {
                caps |= PBRFeatures.VERTEX_TEXTURE2;
            }
            else if (vertexType is FVFVertex fvf)
            {
                if (fvf.TexCoords == 2 ||
                    fvf.TexCoords == 4)
                {
                    caps |= PBRFeatures.VERTEX_TEXTURE2;
                }
            }

            return Bones != null && vertexType is (DfmVertex or DfmTangentVertex)
                ? AllShaders.PBR_Skinned.Get(caps)
                : AllShaders.PBR.Get(caps);
        }

        [Flags]
        private enum ShaderFeatures : uint
        {
            VERTEX_LIGHTING = (1 << 0),
            ALPHATEST_ENABLED = (1 << 1),
            TEX2_ENABLED = (1 << 2),
            FADE_ENABLED = (1 << 3),
            NORMALMAP = (1 << 4),
            VERTEX_DIFFUSE = (1 << 5),
            VERTEX_TEXTURE2 = (1 << 6),
            ENVMAP = (1 << 7),
            DEPTH_ONLY = (1 << 8),
            SHADOWMAP = (1 << 9),
        }

        private Shader GetRegularShader(IVertexType vertexType, bool useEnvMapping)
        {
            var caps = (ShaderFeatures) 0;
            if (VertexLighting)
                caps |= ShaderFeatures.VERTEX_LIGHTING;
            if (EtEnabled || BtEnabled)
                caps |= ShaderFeatures.TEX2_ENABLED;
            if (Fade)
                caps |= ShaderFeatures.FADE_ENABLED;
            if (useEnvMapping)
                caps |= ShaderFeatures.ENVMAP;
            if (DepthOnlyPass)
                caps |= ShaderFeatures.DEPTH_ONLY;
            if (shadowLightingEnabled)
                caps |= ShaderFeatures.SHADOWMAP;
            // Shitty way of dealing with alpha_mask
            // FL has a lot of DXT1 textures that aren't part of alpha_mask
            // so this brings overall performance down.
            // Don't change any of this stuff unless you can verify it works
            // in all places! (Check Li01 shipyards, Bw10 tradelanes)
            if (AlphaTest || GetDxt1())
                caps |= ShaderFeatures.ALPHATEST_ENABLED;

            if (vertexType is VertexPositionNormalTextureTangent)
            {
                caps |= ShaderFeatures.VERTEX_TEXTURE2;
                if (!string.IsNullOrEmpty(NmSampler) || activeSurfaceNormal != null)
                    caps |= ShaderFeatures.NORMALMAP;
                return AllShaders.Basic_FVF.Get(caps);
            }

            if (vertexType is DfmVertex or DfmTangentVertex)
            {
                caps |= ShaderFeatures.VERTEX_TEXTURE2;
                if (vertexType is DfmTangentVertex && (!string.IsNullOrEmpty(NmSampler) || activeSurfaceNormal != null))
                    caps |= ShaderFeatures.NORMALMAP;
                if (Bones != null)
                {
                    return AllShaders.Basic_Skinned.Get(caps);
                }

                return AllShaders.Basic_FVF.Get(caps);
            }

            if (vertexType is FVFVertex fvf)
            {
                if (fvf.Normal)
                {
                    var normalMap = !string.IsNullOrEmpty(NmSampler) || activeSurfaceNormal != null;

                    if (fvf.Diffuse)
                    {
                        caps |= ShaderFeatures.VERTEX_DIFFUSE; // DIFFUSE
                    }

                    if (fvf.TexCoords is 2 or 4)
                    {
                        caps |= ShaderFeatures.VERTEX_TEXTURE2; // TEXTURE2
                    }

                    if (normalMap && (fvf.TexCoords is 3 or 4))
                    {
                        caps |= ShaderFeatures.NORMALMAP;
                    }

                    return AllShaders.Basic_FVF.Get(caps);
                }

                if (fvf.Diffuse)
                    return AllShaders.Basic_PositionColor.Get(caps);
                return AllShaders.Basic_PositionTexture.Get(caps);
            }

            if (vertexType is VertexPositionNormalTexture ||
                vertexType is VertexPositionNormal)
                return AllShaders.Basic_FVF.Get(caps);
            if (vertexType is VertexPositionNormalDiffuseTexture)
                return AllShaders.Basic_FVF.Get(caps | (ShaderFeatures) (1 << 5));
            if (vertexType is VertexPositionTexture)
                return AllShaders.Basic_PositionTexture.Get(caps);
            if (vertexType is VertexPosition)
                return AllShaders.Basic_PositionTexture.Get(caps);
            return AllShaders.Basic_PositionColor.Get(caps);
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct BasicParameters
        {
            public Color4 Dc;
            public Color4 Ec;
            public Vector2 FadeRange;
            public float Oc;
            public float Tex2Type;
            public float NormalStrength;
            public float EnvMapStrength;
            public Vector2 Padding;
            public Vector4 TexCoordSelectors;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct PBRParameters
        {
            public Color4 Dc;
            public Color4 Ec;
            public float Oc;
            public float Roughness;
            public float Metallic;
            public float NormalStrength;
            public float EnvMipCount;
            public float EnvMapStrength;
            public float EnvPrefiltered;
            public float EnvDiffuseEnabled;
            public float FeatureFlags;
            public Vector3 UniformAlignmentPadding0;
            public Vector3 Padding;
            public float UniformAlignmentPadding1;
            public Vector4 DetailMapParameters;
            public Vector3 AmbientScale;
            public float AmbientPadding;
            public Vector4 TexCoordSelectors1;
            public Vector4 TexCoordSelectors2;
            public Vector2 FadeRange;
            public Vector2 FadePadding;
        }

        private static float UvSelector(SamplerFlags flags) =>
            (flags & SamplerFlags.SecondUV) == SamplerFlags.SecondUV ? 1f : 0f;


        public override void Use(RenderContext rstate, IVertexType vertextype, ref Lighting lights, int userData)
        {
            shadowLightingEnabled = !DepthOnlyPass && ShadowLight != null &&
                                   ShadowDepthTexture != null && lights.Enabled;
            if (!DepthOnlyPass)
            {
                TryAcquireSurfaceNormal(vertextype, rstate);
                TryAcquireSurfacePbrMaps(vertextype, lights.Enabled);
            }
            var pbr = ForcePbr || (!string.IsNullOrWhiteSpace(RtSampler) ||
                       !string.IsNullOrWhiteSpace(MtSampler) || Metallic != null || Roughness != null ||
                       (Library?.SurfacePbrMapsEnabled == true &&
                        (SurfaceBinding?.RoughnessMap != null || SurfaceBinding?.MetallicMap != null ||
                         SurfaceBinding?.Roughness != null || SurfaceBinding?.Metallic != null))) &&
                      lights.Enabled;
            var dxt1 = !SuppressDxt1AlphaForPbr && GetDxt1();
            LogShadowReceiverVariant(pbr, vertextype, ref lights);

            bool envMapping = false;
            bool pbrEnvMapping = false;
            TextureCube? legacyEnvironment = null;
            TextureCube? pbrEnvironment = null;
            TextureCube? pbrDiffuseIrradiance = null;
            bool pbrEnvironmentPrefiltered = false;
            var envMapStrength = 1.0f;
            string? envmaptex = Glass ? "envmapglass" : EnvMap;
            if (!DepthOnlyPass && !pbr && Library?.LegacyEnvironmentMapsEnabled == true)
            {
                legacyEnvironment = Library?.ResolveEnvironmentCube(envmaptex, out envMapStrength);
                envMapping = legacyEnvironment != null;
            }
            else if (!DepthOnlyPass && Library?.PbrEnvironmentMapsEnabled == true)
            {
                pbrEnvironment = Library.ResolveEnvironmentCube(envmaptex, out envMapStrength,
                    out pbrEnvironmentPrefiltered);
                pbrEnvMapping = pbrEnvironment != null;
                if (pbrEnvMapping && Library.PbrDiffuseIblEnabled)
                    pbrDiffuseIrradiance = Library.ResolveEnvironmentIrradiance(envmaptex);
            }


            var shader = pbr ? GetPBRShader(vertextype, pbrEnvMapping) : GetRegularShader(vertextype, envMapping);
            SetWorld(shader);
            if (shadowLightingEnabled)
            {
                previousShadowTexture = rstate.Textures[6];
                previousShadowSampler = rstate.Samplers[6];
                SetShadowParameters(shader, rstate, VisualizeShadowComparison ? 4f :
                    VisualizeShadowReceiverDepth ? 3f :
                    VisualizeShadowCoordinates ? 2f :
                    VisualizeShadowVisibility ? 1f : 0f);
                shadowTextureBound = true;
            }
            // Dt
            BindTexture(rstate, 0, DtSampler, 0, DtFlags, ResourceManager.WhiteTextureName);
            // Dc
            var dcValue = Dc;

            if ((userData & DcSet) == DcSet)
            {
                var d = (VertexDiffuse) (uint) userData;
                d.A = 255;
                dcValue = (Color4) d;
            }

            // Blending
            rstate.BlendMode = DepthOnlyPass ? BlendMode.Opaque : BlendModeOverride ??
                (AlphaEnabled || Fade || OcEnabled || dxt1 || AlphaTest ||
                 (userData & ForceAlpha) == ForceAlpha || OpacityMultiplier < 1.0f
                    ? BlendMode.Normal
                    : BlendMode.Opaque);
            if (Environment.GetEnvironmentVariable("LANCER_TRACE_GRADIENT_TEXTURES") == "1" &&
                DtSampler != null && DtSampler.Contains("gradient", StringComparison.OrdinalIgnoreCase))
                Console.WriteLine($"GRADIENTMAT {DtSampler} vtype={vertextype.GetType().Name} fvf={(vertextype is FVFVertex fv ? fv.FVF.ToString() : "-")} blend={rstate.BlendMode} alpha={AlphaEnabled} oc={OcEnabled} fade={Fade} alphaTest={AlphaTest} opacity={OpacityMultiplier:F3} dc={Dc} depthOnly={DepthOnlyPass}");

            // MaterialAnim
            var ma = new Vector4(0, 0, 1, 1);

            if (MaterialAnim != null)
            {
                ma = new Vector4(
                    MaterialAnim.UOffset,
                    MaterialAnim.VOffset,
                    MaterialAnim.UScale,
                    MaterialAnim.VScale
                );
            }

            shader.SetUniformBlock(4, ref ma);

            if (Bones != null && vertextype is (DfmVertex or DfmTangentVertex))
            {
                Bones.BindTo(9, BufferOffset, 200);
            }

            // Both texture bindings are present in TEX2_ENABLED shader variants. Keep
            // the inactive sampler valid as well because SDL_GPU requires a texture
            // descriptor for every reflected sampler, even when Tex2Type skips it.
            if (!DepthOnlyPass && (EtEnabled || (!pbr && BtEnabled)))
            {
                BindTexture(rstate, 1, EtSampler, 1, EtFlags, ResourceManager.NullTextureName);
                if (!pbr)
                    BindTexture(rstate, 4, BtSampler, 4, BtFlags, ResourceManager.NullTextureName);
            }
            if (!DepthOnlyPass && pbr)
            {
                BindTexture(rstate, 6, BtEnabled ? BtSampler : ResourceManager.WhiteTextureName,
                    8, BtFlags, ResourceManager.WhiteTextureName);
                BindTexture(rstate, 7, SecondaryBtEnabled ? SecondaryBtSampler : ResourceManager.WhiteTextureName,
                    9, SecondaryBtFlags, ResourceManager.WhiteTextureName);
            }

            if (!DepthOnlyPass && !string.IsNullOrEmpty(NmSampler))
            {
                BindTexture(rstate, 2, NmSampler, 2, NmFlags, ResourceManager.NullTextureName);
            }

            if (!DepthOnlyPass && envMapping && legacyEnvironment != null)
            {
                rstate.Textures[3] = legacyEnvironment;
                rstate.Samplers[3] = new(rstate.PreferredFilterLevel, WrapMode.Repeat, WrapMode.Repeat);
            }
            else if (!DepthOnlyPass && pbrEnvMapping && pbrEnvironment != null)
            {
                rstate.Textures[5] = pbrEnvironment;
                rstate.Samplers[5] = new(rstate.PreferredFilterLevel, WrapMode.Repeat, WrapMode.Repeat);
                if (pbrDiffuseIrradiance != null)
                {
                    rstate.Textures[7] = pbrDiffuseIrradiance;
                    rstate.Samplers[7] = new(rstate.PreferredFilterLevel, WrapMode.Repeat, WrapMode.Repeat);
                }
            }

            var normalFlags = GetNormalMapSamplerFlags(activeSurfaceNormal != null);
            if (pbr)
            {
                var surfaceFlags = SurfaceBinding?.PbrUvChannel == 1
                    ? SamplerFlags.Default | SamplerFlags.SecondUV
                    : SamplerFlags.Default & ~SamplerFlags.SecondUV;
                var metallicFlags = string.IsNullOrEmpty(MtSampler) && activeSurfaceMetallic != null
                    ? surfaceFlags
                    : MtFlags;
                var roughnessFlags = string.IsNullOrEmpty(RtSampler) && activeSurfaceRoughness != null
                    ? surfaceFlags
                    : RtFlags;
                var param = new PBRParameters()
                    { Dc = dcValue, Ec = Ec,
                      Metallic = (Library?.SurfacePbrMapsEnabled == true ? SurfaceBinding?.Metallic : null) ?? Metallic ?? ((!string.IsNullOrWhiteSpace(MtSampler) || activeSurfaceMetallic != null || (Library?.SurfacePbrMapsEnabled == true && SurfaceBinding?.MetallicMap != null)) ? 1.0f : 0.0f),
                      Roughness = (Library?.SurfacePbrMapsEnabled == true ? SurfaceBinding?.Roughness : null) ?? Roughness ?? 1.0f,
                      Oc = Oc * OpacityMultiplier, NormalStrength = activeSurfaceNormal != null ? activeSurfaceNormalStrength : NormalStrength,
                      EnvMipCount = pbrEnvironment == null ? 0 : Math.Max(pbrEnvironment.LevelCount - 1, 0),
                      EnvMapStrength = envMapStrength,
                      EnvPrefiltered = pbrEnvironmentPrefiltered ? 1.0f : 0.0f,
                      EnvDiffuseEnabled = pbrDiffuseIrradiance != null ? 1.0f : 0.0f,
                      // Bit 0 selects diffuse IBL; bit 1 enables Bt; bit 2 enables detail UV settings;
                      // bit 3 selects B2 by diffuse alpha; bit 4 blends B2 as the Illum detail layer;
                      // bit 5 enables vertex tint; bit 6 masks Bt by diffuse alpha; bit 7 forces opaque output.
                      FeatureFlags = (Library?.PbrDiffuseIblEnabled == true ? 1u : 0u) |
                                     (BtEnabled ? 2u : 0u) |
                                     (DetailMapTilingEnabled && BtEnabled ? 4u : 0u) |
                                     (SecondaryBtMaskSelectEnabled && SecondaryBtEnabled && BtEnabled ? 8u : 0u) |
                                     (IllumDetailMapEnabled && SecondaryBtEnabled && BtEnabled ? 16u : 0u) |
                                     (PbrVertexColorEnabled ? 32u : 0u) |
                                     (PbrDetailMapMaskByDiffuseAlpha && BtEnabled ? 64u : 0u) |
                                     (PbrOpaqueOutput ? 128u : 0u),
                      Padding = new Vector3(AlphaTest || dxt1 ? 1.0f : 0.0f,
                          pbrEnvironment?.Format == SurfaceFormat.HalfVector4 ? 1.0f : 0.0f,
                          pbrDiffuseIrradiance?.Format == SurfaceFormat.HalfVector4 ? 1.0f : 0.0f),
                      DetailMapParameters = DetailMapTilingEnabled
                          ? new Vector4(DetailMapTileRate, DetailMapFlipU, DetailMapFlipV,
                              SecondaryBtEnabled ? DetailMapSecondaryTileRate : 1f)
                          : Vector4.Zero,
                      AmbientScale = PbrAmbientScale,
                      AmbientPadding = 0,
                      TexCoordSelectors1 = new Vector4(
                          UvSelector(DtFlags), UvSelector(EtFlags), UvSelector(normalFlags), UvSelector(metallicFlags)),
                      TexCoordSelectors2 = new Vector4(
                        UvSelector(roughnessFlags), UvSelector(BtFlags), 0, 0),
                      FadeRange = Fade ? new Vector2(FadeNear, FadeFar) : Vector2.Zero };
                shader.SetUniformBlock(3, ref param);

                if (!string.IsNullOrEmpty(MtSampler))
                {
                    BindTexture(rstate, 3, MtSampler, 3, MtFlags, ResourceManager.WhiteTextureName);
                }

                if (!string.IsNullOrEmpty(RtSampler))
                {
                    BindTexture(rstate, 4, RtSampler, 4, RtFlags, ResourceManager.WhiteTextureName);
                }

                if (activeSurfaceMetallic != null && string.IsNullOrWhiteSpace(MtSampler))
                {
                    previousMetallicTexture = rstate.Textures[3];
                    previousMetallicSampler = rstate.Samplers[3];
                    rstate.Textures[3] = activeSurfaceMetallic.Texture;
                    rstate.Samplers[3] = new(rstate.PreferredFilterLevel, WrapMode.Repeat, WrapMode.Repeat);
                    metallicTextureBound = true;
                }
                if (activeSurfaceRoughness != null && string.IsNullOrWhiteSpace(RtSampler))
                {
                    previousRoughnessTexture = rstate.Textures[4];
                    previousRoughnessSampler = rstate.Samplers[4];
                    rstate.Textures[4] = activeSurfaceRoughness.Texture;
                    rstate.Samplers[4] = new(rstate.PreferredFilterLevel, WrapMode.Repeat, WrapMode.Repeat);
                    roughnessTextureBound = true;
                }

            }
            else
            {
                var param = new BasicParameters()
                {
                    Dc = dcValue, Ec = Ec, FadeRange = new Vector2(FadeNear, FadeFar), Oc = Oc * OpacityMultiplier,
                    // 0 = Et only, 1 = Bt only, 2 = both. Keep this selector
                    // in the existing uniform layout so old material variants remain compatible.
                    Tex2Type = EtEnabled && BtEnabled ? 2 : BtEnabled ? 1 : 0,
                    NormalStrength = activeSurfaceNormal != null ? activeSurfaceNormalStrength : NormalStrength,
                    EnvMapStrength = envMapStrength,
                    Padding = new Vector2(legacyEnvironment?.Format == SurfaceFormat.HalfVector4 ? 1.0f : 0.0f, 0.0f),
                    TexCoordSelectors = new Vector4(
                        UvSelector(DtFlags), UvSelector(EtFlags),
                        UvSelector(normalFlags), UvSelector(BtFlags))
                };
                shader.SetUniformBlock(3, ref param);
            }

            // Set lights
            if (!DepthOnlyPass)
                SetLights(shader, ref lights, rstate.FrameNumber, rstate.HdrOutputActive);
            rstate.Shader = shader;
            if (rstate.RenderDocMaterialMarkersEnabled && !debugMarkerActive)
            {
                rstate.PushRenderDocMaterialMarker(
                    $"BasicMaterial type={Type}; Dt={DtSampler ?? "<white>"}; key={Key}");
                debugMarkerActive = true;
            }
        }

        private enum SurfacePbrMapKind { Roughness, Metallic }

        private void LogShadowReceiverVariant(bool pbr, IVertexType vertexType, ref Lighting lighting)
        {
            if (!LogShadowReceiverVariants || !shadowLightingEnabled)
                return;
            var shaderFamily = pbr ? "PBR" : "Basic";
            var key = $"{shaderFamily}|{Type}|{DtSampler}|{vertexType.GetType().Name}";
            lock (loggedShadowReceiverVariants)
            {
                if (!loggedShadowReceiverVariants.Add(key))
                    return;
            }
            var shadowLightPacked = IsShadowLightInPackedSelection(ref lighting);
            FLLog.Info("Graphics", $"Shadow receiver variant: family={shaderFamily}; material={Type}; " +
                                    $"diffuse={DtSampler}; vertex={vertexType.GetType().Name}; " +
                                    $"vertexLighting={VertexLighting}; " +
                                    $"shadowVisibilityDebug={VisualizeShadowVisibility}; " +
                                    $"shadowComparisonDebug={VisualizeShadowComparison}; " +
                                    $"shadowLightPacked={shadowLightPacked}; " +
                                    $"source={RenderMaterial.ShadowLight?.SourceNickname ?? "<unnamed>"}");
        }

        private static bool IsShadowLightInPackedSelection(ref Lighting lighting)
        {
            var shadowLight = RenderMaterial.ShadowLight;
            var sourceLighting = lighting.Lights.SourceLighting;
            if (shadowLight == null || sourceLighting == null)
                return false;
            var compactSelection = lighting.Lights.HasCompactSourceLightSelection == 1;
            var selectedCount = compactSelection
                ? Math.Min((int)lighting.Lights.SelectedSourceLightCount, Lighting.MAX_LIGHTS)
                : sourceLighting.FrameLights.Count;
            for (var i = 0; i < selectedCount; i++)
            {
                var sourceIndex = compactSelection
                    ? (int)((lighting.Lights.SelectedSourceLightIndices >> (i * 8)) & 0xFF)
                    : i;
                if (sourceIndex >= sourceLighting.FrameLights.Count ||
                    (!compactSelection && !lighting.Lights.SourceEnabled[sourceIndex]))
                    continue;
                if (ReferenceEquals(sourceLighting.FrameLights[sourceIndex], shadowLight))
                    return true;
            }
            return false;
        }

        private void TryAcquireSurfacePbrMaps(IVertexType vertexType, bool lightingEnabled)
        {
            if (activeSurfaceRoughness != null || activeSurfaceMetallic != null)
                throw new InvalidOperationException("Surface PBR map lease was not released after the preceding draw");
            var library = Library;
            if (!lightingEnabled || library == null || !library.SurfacePbrMapsEnabled ||
                library.SurfaceGpuTextures is not { } gpuCache)
                return;
            activeSurfaceRoughness = TryAcquireSurfacePbrMap(library, gpuCache, SurfaceBinding?.RoughnessMap,
                SurfacePbrMapKind.Roughness);
            activeSurfaceMetallic = TryAcquireSurfacePbrMap(library, gpuCache, SurfaceBinding?.MetallicMap,
                SurfacePbrMapKind.Metallic);
        }

        private SurfaceGpuTextureLease? TryAcquireSurfacePbrMap(ResourceManager library,
            SurfaceGpuTextureCache gpuCache, SurfaceTextureReference? reference, SurfacePbrMapKind kind)
        {
            if (reference == null || GetSurfacePbrLoadFailed(kind)) return null;
            try {
                var gpu = gpuCache.TryAcquireResident(reference);
                if (gpu != null) return gpu;
                using var cpuImage = library.SurfaceImages.TryAcquireResident(reference);
                if (cpuImage != null) return gpuCache.TryAcquire(reference, cpuImage);
                QueueSurfacePbrImageLoad(library, reference, kind);
            } catch (Exception ex) when (ex is IOException or InvalidDataException or KeyNotFoundException or NotSupportedException) {
                SetSurfacePbrLoadFailed(kind);
                FLLog.Warning("Surface", $"Unable to load {kind.ToString().ToLowerInvariant()} map for {DtSampler}: {ex.Message}");
            }
            return null;
        }

        private SurfaceImageRetryGate GetSurfacePbrRetryGate(SurfacePbrMapKind kind) =>
            kind == SurfacePbrMapKind.Roughness ? roughnessImageRetry : metallicImageRetry;

        private bool GetSurfacePbrLoadFailed(SurfacePbrMapKind kind) =>
            kind == SurfacePbrMapKind.Roughness ? surfaceRoughnessLoadFailed : surfaceMetallicLoadFailed;

        private void SetSurfacePbrLoadFailed(SurfacePbrMapKind kind)
        {
            if (kind == SurfacePbrMapKind.Roughness) surfaceRoughnessLoadFailed = true;
            else surfaceMetallicLoadFailed = true;
            GetSurfacePbrRetryGate(kind).Failed();
        }

        private void QueueSurfacePbrImageLoad(ResourceManager library, SurfaceTextureReference reference,
            SurfacePbrMapKind kind)
        {
            var retryGate = GetSurfacePbrRetryGate(kind);
            if (!retryGate.TryBegin(Environment.TickCount64)) return;
            _ = Task.Run(() => {
                SurfaceImageLease? image = null;
                try {
                    image = library.SurfaceImages.TryAcquire(reference);
                    if (image == null) {
                        retryGate.RetryAfter(Environment.TickCount64 + 1000);
                    } else {
                        image.Dispose();
                        image = null;
                        retryGate.Loaded();
                    }
                } catch (Exception ex) {
                    SetSurfacePbrLoadFailed(kind);
                    retryGate.Failed();
                    FLLog.Warning("Surface", $"Unable to preload {kind.ToString().ToLowerInvariant()} map for {DtSampler}: {ex.Message}");
                } finally {
                    image?.Dispose();
                }
            });
        }

        private void TryAcquireSurfaceNormal(IVertexType vertexType, RenderContext rstate)
        {
            if (activeSurfaceNormal != null) throw new InvalidOperationException("Surface normal lease was not released after the preceding draw");
            var library = Library;
            var reference = SurfaceBinding?.Normal;
            if (surfaceNormalLoadFailed || library == null || !library.SurfaceNormalMapsEnabled ||
                library.SurfaceGpuTextures is not { } gpuCache || reference == null ||
                !string.IsNullOrWhiteSpace(NmSampler) ||
                (vertexType is VertexPositionNormalTextureTangent && !library.SurfaceGeneratedTangentsEnabled) ||
                vertexType is not (FVFVertex { Normal: true, TexCoords: 3 or 4 } or DfmTangentVertex or
                    VertexPositionNormalTextureTangent))
                return;
            try {
                activeSurfaceNormal = gpuCache.TryAcquireResident(reference);
                if (activeSurfaceNormal == null) {
                    using var cpuImage = library.SurfaceImages.TryAcquireResident(reference);
                    if (cpuImage != null) {
                        activeSurfaceNormal = gpuCache.TryAcquire(reference, cpuImage);
                    } else {
                        normalImageRetry.RetryFromResidentCache();
                        QueueSurfaceImageLoad(library, reference);
                    }
                }
                if (activeSurfaceNormal == null) return;
                activeSurfaceNormalStrength = SurfaceBinding!.NormalStrength;
                previousSurfaceTexture = rstate.Textures[2];
                rstate.Textures[2] = activeSurfaceNormal.Texture;
                surfaceTextureBound = true;
            } catch (Exception ex) when (ex is IOException or InvalidDataException or KeyNotFoundException or NotSupportedException) {
                surfaceNormalLoadFailed = true;
                FLLog.Warning("Surface", $"Unable to load normal map for {DtSampler}: {ex.Message}");
            }
        }

        private void QueueSurfaceImageLoad(ResourceManager library, SurfaceTextureReference reference)
        {
            if (!normalImageRetry.TryBegin(Environment.TickCount64)) return;
            _ = Task.Run(() => {
                SurfaceImageLease? image = null;
                try {
                    image = library.SurfaceImages.TryAcquire(reference);
                    if (image == null) {
                        normalImageRetry.RetryAfter(Environment.TickCount64 + 1000);
                    } else {
                        image.Dispose();
                        image = null;
                        normalImageRetry.Loaded();
                    }
                } catch (Exception ex) {
                    surfaceNormalLoadFailed = true;
                    normalImageRetry.Failed();
                    FLLog.Warning("Surface", $"Unable to preload normal map for {DtSampler}: {ex.Message}");
                } finally {
                    image?.Dispose();
                }
            });
        }

        public override void AfterDraw(RenderContext rstate)
        {
            try {
                if (surfaceTextureBound) rstate.Textures[2] = RestoreTexture(previousSurfaceTexture);
                if (metallicTextureBound) rstate.Textures[3] = RestoreTexture(previousMetallicTexture);
                if (roughnessTextureBound) rstate.Textures[4] = RestoreTexture(previousRoughnessTexture);
                if (metallicTextureBound) rstate.Samplers[3] = previousMetallicSampler;
                if (roughnessTextureBound) rstate.Samplers[4] = previousRoughnessSampler;
                if (shadowTextureBound)
                {
                    rstate.Textures[6] = RestoreTexture(previousShadowTexture);
                    rstate.Samplers[6] = previousShadowSampler;
                }
            } finally {
                surfaceTextureBound = false;
                previousSurfaceTexture = null;
                metallicTextureBound = false;
                roughnessTextureBound = false;
                previousMetallicTexture = previousRoughnessTexture = null;
                shadowTextureBound = false;
                shadowLightingEnabled = false;
                previousShadowTexture = null;
                activeSurfaceNormal?.Dispose();
                activeSurfaceRoughness?.Dispose();
                activeSurfaceMetallic?.Dispose();
                activeSurfaceNormal = activeSurfaceRoughness = activeSurfaceMetallic = null;
                if (debugMarkerActive) {
                    debugMarkerActive = false;
                    rstate.PopRenderDocMaterialMarker();
                }
            }
        }

        private static Texture? RestoreTexture(Texture? texture) =>
            texture?.IsDisposed == true ? null : texture;

        private bool GetDxt1()
        {
            var tex = GetTexture(0, DtSampler);
            return tex is Texture2D { Dxt1: true };
        }

        public override bool IsTransparent =>
            (OcEnabled && Oc * OpacityMultiplier < 1.0f) ||
            (AlphaEnabled && !GetDxt1());

        internal bool CanCastShadow =>
            OpacityMultiplier >= 1.0f &&
            !(OcEnabled && Oc * OpacityMultiplier < 1.0f) &&
            (!IsTransparent || AlphaTest);
    }
}
