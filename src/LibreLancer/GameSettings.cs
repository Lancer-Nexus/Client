// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using LibreLancer.Data.Schema;
using System.IO;
using LibreLancer.Data.Ini;
using LibreLancer.Graphics;
using LibreLancer.Render;
using WattleScript.Interpreter;

namespace LibreLancer
{
    [WattleScriptUserData]
    [ParsedSection]
    public partial class GameSettings : IRendererSettings
    {
        [Entry("master_volume")]
        public float MasterVolume = 1.0f;
        [Entry("sfx_volume")]
        public float SfxVolume = 1.0f;
        [Entry("voice_volume")]
        public float VoiceVolume = 1.0f;
        [Entry("interface_volume")]
        public float InterfaceVolume = 1.0f;
        [Entry("music_volume")]
        public float MusicVolume = 1.0f;

        [Entry("fullscreen")]
        public bool FullScreen = true;

        [Entry("vsync")]
        public bool VSync = true;
        [Entry("anisotropy")]
        public int Anisotropy = 0;
        [Entry("antialias")]
        public int Antialias = 0;
        [Entry("lod_multiplier")]
        public float LodMultiplier = 1.3f;
        [Entry("debug")]
        public bool Debug = false;
        public bool RenderProfileCapture = false;
        public bool RenderProfileCaptureManualStart = false;
        [Entry("per_pixel_lighting")]
        public bool PerPixelLighting = true;
        [Entry("dynamic_lighting")]
        public bool DynamicLighting = true;
        [Entry("dynamic_light_budget")]
        public int DynamicLightBudget = 32;
        [Entry("transient_effect_light_budget")]
        public int TransientEffectLightBudget = 128;
        [Entry("render_nebulae")]
        public bool RenderNebulae = true;
        [Entry("render_starsphere")]
        public bool RenderStarsphere = true;
        [Entry("render_sun_lens_glow")]
        public bool RenderSunLensGlow = true;
        [Entry("render_sun_lens_flare")]
        public bool RenderSunLensFlare = true;
        [Entry("render_sun_ambient")]
        public bool RenderSunAmbient = false;
        [Entry("render_sun_ambient_strength")]
        public float RenderSunAmbientStrength = 0.25f;
        [Entry("render_hdr")]
        public bool RenderHdr = false;
        [Entry("render_hdr_exposure")]
        public float HdrExposure = 0f;
        [Entry("render_bloom")]
        public bool RenderBloom = false;
        [Entry("render_depth_prepass")]
        public bool RenderDepthPrepass = false;
        [Entry("render_shadows")]
        public bool RenderShadows = false;
        [Entry("render_shadow_source")]
        public string RenderShadowSource = "auto";
        [Entry("render_shadow_bias")]
        public float RenderShadowBias = 0.0015f;
        [Entry("render_ssao")]
        public bool RenderSsao = false;
        [Entry("render_soft_particles")]
        public bool RenderSoftParticles = false;
        [Entry("render_soft_particle_distance")]
        public float SoftParticleDistance = 2f;
        [Entry("render_ssao_radius")]
        public float SsaoRadius = 3f;
        [Entry("render_ssao_strength")]
        public float SsaoStrength = 1.1f;
        [Entry("render_ssao_bias")]
        public float SsaoBias = 0.025f;
        [Entry("render_bloom_threshold")]
        public float BloomThreshold = 1f;
        [Entry("render_bloom_strength")]
        public float BloomStrength = 0.18f;
        [Entry("render_bloom_radius")]
        public float BloomRadius = 1f;
        [Entry("render_bloom_resolution_scale")]
        public float BloomResolutionScale = 1f;
        [Entry("render_bloom_kernel_pairs")]
        public int BloomKernelPairs = 2;
        [Entry("render_projectile_beams")]
        public bool RenderProjectileBeams = true;
        [Entry("render_particle_effects")]
        public bool RenderParticleEffects = true;
        [Entry("space_dust_detail")]
        public float SpaceDustDetail = 1f;
        [Entry("render_jump_gate_effects")]
        public bool RenderJumpGateEffects = true;
        [Entry("render_transient_effect_lights")]
        public bool RenderTransientEffectLights = true;
        [Entry("render_weapon_muzzle_lights")]
        public bool RenderWeaponMuzzleLights = true;

        [WattleScriptHidden]
        public SurfaceMapProfile SurfaceProfile = SurfaceMapProfile.Original;

        [Entry("surface_normal_maps")]
        public bool SurfaceNormalMapsEnabled = false;

        [Entry("surface_pbr_maps")]
        public bool SurfacePbrMapsEnabled = false;

        [Entry("pbr_environment_maps")]
        public bool PbrEnvironmentMapsEnabled = false;

        [Entry("render_legacy_environment_maps")]
        public bool RenderLegacyEnvironmentMaps = true;

        [Entry("pbr_diffuse_ibl")]
        public bool PbrDiffuseIblEnabled = true;

        [Entry("surface_generated_tangents")]
        public bool SurfaceGeneratedTangentsEnabled = true;

        [EntryHandler("surface_profile", MinComponents = 1)]
        private void SurfaceProfileEntry(Entry entry)
        {
            var text = entry.Count == 1 ? entry[0].ToString() : "";
            if (!int.TryParse(text, out _) && Enum.TryParse<SurfaceMapProfile>(text, true, out var profile) && Enum.IsDefined(profile))
                SurfaceProfile = profile;
            else {
                SurfaceProfile = SurfaceMapProfile.Original;
                FLLog.Warning("Config", "Invalid surface_profile; using Original");
            }
        }

        public int GetSurfaceProfileIndex() => (int)SurfaceProfile;
        public void SetSurfaceProfileIndex(int value)
        {
            if (!Enum.IsDefined((SurfaceMapProfile)value)) throw new ArgumentOutOfRangeException(nameof(value));
            SurfaceProfile = (SurfaceMapProfile)value;
        }

        private static readonly Dictionary<string, FieldInfo> FreelancerRendererFields =
            typeof(GameSettings).GetFields(BindingFlags.Instance | BindingFlags.Public)
                .SelectMany(field => field.GetCustomAttributes<EntryAttribute>()
                    .Where(attribute => IsFreelancerRendererOption(attribute.Name))
                    .Select(attribute => (attribute.Name, Field: field)))
                .ToDictionary(item => item.Name, item => item.Field, StringComparer.OrdinalIgnoreCase);

        private static bool IsFreelancerRendererOption(string name) =>
            name.StartsWith("render_", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("surface_", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("pbr_", StringComparison.OrdinalIgnoreCase) ||
            name is "anisotropy" or "antialias" or "lod_multiplier" or "per_pixel_lighting" or
                "dynamic_lighting" or "dynamic_light_budget" or "transient_effect_light_budget" or
                "space_dust_detail";

        public void ApplyFreelancerRendererOptions(Section section, ISet<string>? explicitLocalSettings = null)
        {
            if (!TryParse(section, out var parsed) || parsed == null)
                return;

            foreach (var entry in section)
            {
                if (explicitLocalSettings?.Contains(entry.Name) == true)
                    continue;

                if (string.Equals(entry.Name, "surface_profile", StringComparison.OrdinalIgnoreCase))
                {
                    SurfaceProfile = parsed.SurfaceProfile;
                    continue;
                }

                if (FreelancerRendererFields.TryGetValue(entry.Name, out var field))
                    field.SetValue(this, field.GetValue(parsed));
            }
        }

        float IRendererSettings.LodMultiplier => LodMultiplier;
        bool IRendererSettings.PerPixelLighting => PerPixelLighting;
        bool IRendererSettings.DynamicLighting => DynamicLighting;
        int IRendererSettings.DynamicLightBudget => DynamicLightBudget;
        int IRendererSettings.TransientEffectLightBudget => TransientEffectLightBudget;
        bool IRendererSettings.RenderNebulae => RenderNebulae;
        bool IRendererSettings.RenderStarsphere => RenderStarsphere;
        bool IRendererSettings.RenderSunLensGlow => RenderSunLensGlow;
        bool IRendererSettings.RenderSunLensFlare => RenderSunLensFlare;
        bool IRendererSettings.RenderSunAmbient => RenderSunAmbient;
        float IRendererSettings.RenderSunAmbientStrength => RenderSunAmbientStrength;
        bool IRendererSettings.RenderHdr => RenderHdr;
        float IRendererSettings.HdrExposure => HdrExposure;
        bool IRendererSettings.RenderBloom => RenderBloom;
        bool IRendererSettings.RenderDepthPrepass => RenderDepthPrepass;
        bool IRendererSettings.RenderShadows => RenderShadows;
        string IRendererSettings.RenderShadowSource => RenderShadowSource;
        float IRendererSettings.RenderShadowBias => RenderShadowBias;
        bool IRendererSettings.RenderSsao => RenderSsao;
        bool IRendererSettings.RenderSoftParticles => RenderSoftParticles;
        float IRendererSettings.SoftParticleDistance => SoftParticleDistance;
        float IRendererSettings.SsaoRadius => SsaoRadius;
        float IRendererSettings.SsaoStrength => SsaoStrength;
        float IRendererSettings.SsaoBias => SsaoBias;
        float IRendererSettings.BloomThreshold => BloomThreshold;
        float IRendererSettings.BloomStrength => BloomStrength;
        float IRendererSettings.BloomRadius => BloomRadius;
        float IRendererSettings.BloomResolutionScale => BloomResolutionScale;
        int IRendererSettings.BloomKernelPairs => BloomKernelPairs;
        bool IRendererSettings.RenderProjectileBeams => RenderProjectileBeams;
        bool IRendererSettings.RenderParticleEffects => RenderParticleEffects;
        float IRendererSettings.SpaceDustDetail => SpaceDustDetail;
        bool IRendererSettings.RenderTransientEffectLights => RenderTransientEffectLights;
        bool IRendererSettings.RenderWeaponMuzzleLights => RenderWeaponMuzzleLights;

        int IRendererSettings.SelectedAnisotropy => Anisotropy;
        TextureFiltering IRendererSettings.SelectedFiltering =>
            Anisotropy == 0 ? TextureFiltering.Trilinear : TextureFiltering.Anisotropic;

        AntialiasMode IRendererSettings.SelectedAA => (AntialiasMode)Antialias;

        public int[]? AnisotropyLevels() => RenderContext.GetAnisotropyLevels();
        public int MaxAALevel() => (int)RenderContext.MaxAntialias;

        [WattleScriptHidden]
        public void Write(TextWriter writer)
        {
            static string Fmt(float f) => f.ToString("F3", CultureInfo.InvariantCulture);
            writer.WriteLine("[Settings]");
            writer.WriteLine($"surface_profile = {SurfaceProfile.ToString().ToLowerInvariant()}");
            writer.WriteLine($"surface_normal_maps = {SurfaceNormalMapsEnabled.ToString().ToLowerInvariant()}");
            writer.WriteLine($"surface_pbr_maps = {SurfacePbrMapsEnabled.ToString().ToLowerInvariant()}");
            writer.WriteLine($"pbr_environment_maps = {PbrEnvironmentMapsEnabled.ToString().ToLowerInvariant()}");
            writer.WriteLine($"render_legacy_environment_maps = {RenderLegacyEnvironmentMaps.ToString().ToLowerInvariant()}");
            writer.WriteLine($"pbr_diffuse_ibl = {PbrDiffuseIblEnabled.ToString().ToLowerInvariant()}");
            writer.WriteLine($"surface_generated_tangents = {SurfaceGeneratedTangentsEnabled.ToString().ToLowerInvariant()}");
            writer.WriteLine($"master_volume = {Fmt(MasterVolume)}");
            writer.WriteLine($"sfx_volume = {Fmt(SfxVolume)}");
            writer.WriteLine($"voice_volume = {Fmt(VoiceVolume)}");
            writer.WriteLine($"interface_volume = {Fmt(InterfaceVolume)}");
            writer.WriteLine($"music_volume = {Fmt(MusicVolume)}");

            writer.WriteLine($"fullscreen = {(FullScreen ? "true" : "false")}");

            writer.WriteLine($"vsync = {(VSync ? "true" : "false")}");
            writer.WriteLine($"anisotropy = {Anisotropy}");
            writer.WriteLine($"antialias = {Antialias}");
            writer.WriteLine($"lod_multiplier = {Fmt(LodMultiplier)}");
            writer.WriteLine($"debug = {(Debug ? "true" : "false")}");
            writer.WriteLine($"per_pixel_lighting = {(PerPixelLighting ? "true" : "false")}");
            writer.WriteLine($"dynamic_lighting = {(DynamicLighting ? "true" : "false")}");
            writer.WriteLine($"dynamic_light_budget = {DynamicLightBudget}");
            writer.WriteLine($"transient_effect_light_budget = {TransientEffectLightBudget}");
            writer.WriteLine($"render_nebulae = {(RenderNebulae ? "true" : "false")}");
            writer.WriteLine($"render_starsphere = {(RenderStarsphere ? "true" : "false")}");
            writer.WriteLine($"render_sun_lens_glow = {RenderSunLensGlow.ToString().ToLowerInvariant()}");
            writer.WriteLine($"render_sun_lens_flare = {RenderSunLensFlare.ToString().ToLowerInvariant()}");
            writer.WriteLine($"render_sun_ambient = {RenderSunAmbient.ToString().ToLowerInvariant()}");
            writer.WriteLine($"render_sun_ambient_strength = {Fmt(RenderSunAmbientStrength)}");
            writer.WriteLine($"render_hdr = {RenderHdr.ToString().ToLowerInvariant()}");
            writer.WriteLine($"render_hdr_exposure = {Fmt(HdrExposure)}");
            writer.WriteLine($"render_bloom = {RenderBloom.ToString().ToLowerInvariant()}");
            writer.WriteLine($"render_depth_prepass = {RenderDepthPrepass.ToString().ToLowerInvariant()}");
            writer.WriteLine($"render_shadows = {RenderShadows.ToString().ToLowerInvariant()}");
            writer.WriteLine($"render_shadow_source = {RenderShadowSource}");
            writer.WriteLine($"render_shadow_bias = {RenderShadowBias.ToString("G9", CultureInfo.InvariantCulture)}");
            writer.WriteLine($"render_ssao = {RenderSsao.ToString().ToLowerInvariant()}");
            writer.WriteLine($"render_soft_particles = {RenderSoftParticles.ToString().ToLowerInvariant()}");
            writer.WriteLine($"render_soft_particle_distance = {Fmt(SoftParticleDistance)}");
            writer.WriteLine($"render_ssao_radius = {Fmt(SsaoRadius)}");
            writer.WriteLine($"render_ssao_strength = {Fmt(SsaoStrength)}");
            writer.WriteLine($"render_ssao_bias = {Fmt(SsaoBias)}");
            writer.WriteLine($"render_bloom_threshold = {Fmt(BloomThreshold)}");
            writer.WriteLine($"render_bloom_strength = {Fmt(BloomStrength)}");
            writer.WriteLine($"render_bloom_radius = {Fmt(BloomRadius)}");
            writer.WriteLine($"render_bloom_resolution_scale = {Fmt(BloomResolutionScale)}");
            writer.WriteLine($"render_bloom_kernel_pairs = {BloomKernelPairs}");
            writer.WriteLine($"render_projectile_beams = {RenderProjectileBeams.ToString().ToLowerInvariant()}");
            writer.WriteLine($"render_particle_effects = {RenderParticleEffects.ToString().ToLowerInvariant()}");
            writer.WriteLine($"space_dust_detail = {SpaceDustDetail.ToString("R", CultureInfo.InvariantCulture)}");
            writer.WriteLine($"render_jump_gate_effects = {RenderJumpGateEffects.ToString().ToLowerInvariant()}");
            writer.WriteLine($"render_transient_effect_lights = {RenderTransientEffectLights.ToString().ToLowerInvariant()}");
            writer.WriteLine($"render_weapon_muzzle_lights = {RenderWeaponMuzzleLights.ToString().ToLowerInvariant()}");
        }

        [WattleScriptHidden]
        public RenderContext RenderContext = null!;

        [WattleScriptHidden]
        public GameSettings MakeCopy()
        {
            var gs = new GameSettings
            {
                MasterVolume = MasterVolume,
                SfxVolume = SfxVolume,
                InterfaceVolume = InterfaceVolume,
                VoiceVolume = VoiceVolume,
                MusicVolume = MusicVolume,
                FullScreen = FullScreen,
                VSync = VSync,
                Anisotropy = Anisotropy,
                Antialias = Antialias,
                LodMultiplier = LodMultiplier,
                RenderContext = RenderContext,
                Debug = Debug,
                RenderProfileCapture = RenderProfileCapture,
                RenderProfileCaptureManualStart = RenderProfileCaptureManualStart,
                SurfaceProfile = SurfaceProfile,
                SurfaceNormalMapsEnabled = SurfaceNormalMapsEnabled,
                SurfacePbrMapsEnabled = SurfacePbrMapsEnabled,
                PbrEnvironmentMapsEnabled = PbrEnvironmentMapsEnabled,
                RenderLegacyEnvironmentMaps = RenderLegacyEnvironmentMaps,
                PbrDiffuseIblEnabled = PbrDiffuseIblEnabled,
                SurfaceGeneratedTangentsEnabled = SurfaceGeneratedTangentsEnabled,
                PerPixelLighting = PerPixelLighting,
                DynamicLighting = DynamicLighting,
                DynamicLightBudget = DynamicLightBudget,
                TransientEffectLightBudget = TransientEffectLightBudget,
                RenderNebulae = RenderNebulae,
                RenderStarsphere = RenderStarsphere,
                RenderSunLensGlow = RenderSunLensGlow,
                RenderSunLensFlare = RenderSunLensFlare,
                RenderSunAmbient = RenderSunAmbient,
                RenderSunAmbientStrength = RenderSunAmbientStrength,
                RenderHdr = RenderHdr,
                HdrExposure = HdrExposure,
                RenderBloom = RenderBloom,
                RenderDepthPrepass = RenderDepthPrepass,
                RenderShadows = RenderShadows,
                RenderShadowSource = RenderShadowSource,
                RenderShadowBias = RenderShadowBias,
                RenderSsao = RenderSsao,
                RenderSoftParticles = RenderSoftParticles,
                SoftParticleDistance = SoftParticleDistance,
                SsaoRadius = SsaoRadius,
                SsaoStrength = SsaoStrength,
                SsaoBias = SsaoBias,
                BloomThreshold = BloomThreshold,
                BloomStrength = BloomStrength,
                BloomRadius = BloomRadius,
                BloomResolutionScale = BloomResolutionScale,
                BloomKernelPairs = BloomKernelPairs,
                RenderProjectileBeams = RenderProjectileBeams,
                RenderParticleEffects = RenderParticleEffects,
                SpaceDustDetail = SpaceDustDetail,
                RenderJumpGateEffects = RenderJumpGateEffects,
                RenderTransientEffectLights = RenderTransientEffectLights,
                RenderWeaponMuzzleLights = RenderWeaponMuzzleLights
            };

            return gs;
        }

        [WattleScriptHidden]
        public void Apply(GameSettings other)
        {
            MasterVolume = other.MasterVolume;
            SfxVolume = other.SfxVolume;
            InterfaceVolume = other.InterfaceVolume;
            VoiceVolume = other.VoiceVolume;
            MusicVolume = other.MusicVolume;
            FullScreen = other.FullScreen;
            VSync = other.VSync;
            Anisotropy = other.Anisotropy;
            Antialias = other.Antialias;
            LodMultiplier = other.LodMultiplier;
            RenderContext = other.RenderContext;
            Debug = other.Debug;
            RenderProfileCapture = other.RenderProfileCapture;
            RenderProfileCaptureManualStart = other.RenderProfileCaptureManualStart;
            SurfaceProfile = other.SurfaceProfile;
            SurfaceNormalMapsEnabled = other.SurfaceNormalMapsEnabled;
            SurfacePbrMapsEnabled = other.SurfacePbrMapsEnabled;
            PbrEnvironmentMapsEnabled = other.PbrEnvironmentMapsEnabled;
            RenderLegacyEnvironmentMaps = other.RenderLegacyEnvironmentMaps;
            PbrDiffuseIblEnabled = other.PbrDiffuseIblEnabled;
            SurfaceGeneratedTangentsEnabled = other.SurfaceGeneratedTangentsEnabled;
            PerPixelLighting = other.PerPixelLighting;
            DynamicLighting = other.DynamicLighting;
            DynamicLightBudget = other.DynamicLightBudget;
            TransientEffectLightBudget = other.TransientEffectLightBudget;
            RenderNebulae = other.RenderNebulae;
            RenderStarsphere = other.RenderStarsphere;
            RenderSunLensGlow = other.RenderSunLensGlow;
            RenderSunLensFlare = other.RenderSunLensFlare;
            RenderSunAmbient = other.RenderSunAmbient;
            RenderSunAmbientStrength = other.RenderSunAmbientStrength;
            RenderHdr = other.RenderHdr;
            HdrExposure = other.HdrExposure;
            RenderBloom = other.RenderBloom;
            RenderDepthPrepass = other.RenderDepthPrepass;
            RenderShadows = other.RenderShadows;
            RenderShadowSource = other.RenderShadowSource;
            RenderShadowBias = other.RenderShadowBias;
            RenderSsao = other.RenderSsao;
            RenderSoftParticles = other.RenderSoftParticles;
            SoftParticleDistance = other.SoftParticleDistance;
            SsaoRadius = other.SsaoRadius;
            SsaoStrength = other.SsaoStrength;
            SsaoBias = other.SsaoBias;
            BloomThreshold = other.BloomThreshold;
            BloomStrength = other.BloomStrength;
            BloomRadius = other.BloomRadius;
            BloomResolutionScale = other.BloomResolutionScale;
            BloomKernelPairs = other.BloomKernelPairs;
            RenderProjectileBeams = other.RenderProjectileBeams;
            RenderParticleEffects = other.RenderParticleEffects;
            SpaceDustDetail = other.SpaceDustDetail;
            RenderJumpGateEffects = other.RenderJumpGateEffects;
            RenderTransientEffectLights = other.RenderTransientEffectLights;
            RenderWeaponMuzzleLights = other.RenderWeaponMuzzleLights;
        }

        public void Validate()
        {
            var spaceDustDetail = NormalizeSpaceDustDetail(SpaceDustDetail);
            if (spaceDustDetail != SpaceDustDetail)
            {
                FLLog.Info("Config", $"Space dust detail {SpaceDustDetail} is invalid; using 1.");
                SpaceDustDetail = spaceDustDetail;
            }
            var softParticleDistance = NormalizeSoftParticleDistance(SoftParticleDistance);
            if (softParticleDistance != SoftParticleDistance)
            {
                FLLog.Info("Config", $"Soft particle distance {SoftParticleDistance} is unsupported; using 2.");
                SoftParticleDistance = softParticleDistance;
            }
            if (!float.IsFinite(RenderShadowBias) || RenderShadowBias is < 0f or > 0.02f)
            {
                FLLog.Info("Config", $"Shadow bias {RenderShadowBias} is unsupported; using 0.0015.");
                RenderShadowBias = 0.0015f;
            }
            RenderShadowSource = string.IsNullOrWhiteSpace(RenderShadowSource)
                ? "auto"
                : RenderShadowSource.Trim();
            if (DynamicLightBudget is not (0 or 8 or 16 or 24 or 32))
            {
                FLLog.Info("Config", $"Dynamic light budget {DynamicLightBudget} is unsupported; using 32.");
                DynamicLightBudget = 32;
            }
            if (TransientEffectLightBudget is not (0 or 32 or 64 or 128))
            {
                FLLog.Info("Config", $"Transient effect light budget {TransientEffectLightBudget} is unsupported; using 128.");
                TransientEffectLightBudget = 128;
            }
            if (!float.IsFinite(RenderSunAmbientStrength) || RenderSunAmbientStrength is < 0f or > 1f)
            {
                FLLog.Info("Config", $"Sun ambient strength {RenderSunAmbientStrength} is unsupported; using 0.25.");
                RenderSunAmbientStrength = 0.25f;
            }
            if (!float.IsFinite(HdrExposure) || HdrExposure is < -4f or > 4f)
            {
                FLLog.Info("Config", $"HDR exposure {HdrExposure} EV is unsupported; using 0.");
                HdrExposure = 0f;
            }
            if (!float.IsFinite(SsaoRadius) || SsaoRadius is < 0.05f or > 50f)
            {
                FLLog.Info("Config", $"SSAO radius {SsaoRadius} is unsupported; using 3.");
                SsaoRadius = 3f;
            }
            if (!float.IsFinite(SsaoStrength) || SsaoStrength is < 0f or > 4f)
            {
                FLLog.Info("Config", $"SSAO strength {SsaoStrength} is unsupported; using 1.1.");
                SsaoStrength = 1.1f;
            }
            if (!float.IsFinite(SsaoBias) || SsaoBias is < 0.0001f or > 0.25f)
            {
                FLLog.Info("Config", $"SSAO bias {SsaoBias} is unsupported; using 0.025.");
                SsaoBias = 0.025f;
            }
            if (!float.IsFinite(BloomThreshold) || BloomThreshold is < 0f or > 8f)
            {
                FLLog.Info("Config", $"Bloom threshold {BloomThreshold} is unsupported; using 1.");
                BloomThreshold = 1f;
            }
            if (!float.IsFinite(BloomStrength) || BloomStrength is < 0f or > 2f)
            {
                FLLog.Info("Config", $"Bloom strength {BloomStrength} is unsupported; using 0.18.");
                BloomStrength = 0.18f;
            }
            if (!float.IsFinite(BloomRadius) || BloomRadius is < 0.25f or > 4f)
            {
                FLLog.Info("Config", $"Bloom radius {BloomRadius} is unsupported; using 1.");
                BloomRadius = 1f;
            }
            if (!float.IsFinite(BloomResolutionScale) || BloomResolutionScale is < 0.125f or > 1f)
            {
                FLLog.Info("Config", $"Bloom resolution scale {BloomResolutionScale} is unsupported; using 1.");
                BloomResolutionScale = 1f;
            }
            if (BloomKernelPairs is < 1 or > 4)
            {
                FLLog.Info("Config", $"Bloom kernel pair count {BloomKernelPairs} is unsupported; using 2.");
                BloomKernelPairs = 2;
            }
            var mode = (AntialiasMode)Antialias;
            if (mode > RenderContext.MaxAntialias)
            {
                FLLog.Info("Config", $"{mode} not supported, disabling.");
                Antialias = 0;
            }
            if (Anisotropy > RenderContext.MaxAnisotropy)
            {
                FLLog.Info("Config", $"{Anisotropy}x anisotropy not supported, disabling.");
                Anisotropy = 0;
            }
        }

        internal static float NormalizeSoftParticleDistance(float value) =>
            float.IsFinite(value) && value is >= 0.05f and <= 20f ? value : 2f;

        internal static float NormalizeSpaceDustDetail(float value) =>
            float.IsFinite(value) && value >= 0f ? value : 1f;

        internal static float GetSpaceDustSystemParticleCount(float detail)
        {
            detail = Math.Clamp(detail, 0f, 1f);
            return (1f - detail) * 30f + detail * 80f;
        }
    }
}
