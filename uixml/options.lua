require 'ids.lua'

local antialias_levels = {
    "NONE",
    "SMAA Low",
    "SMAA Medium",
    "SMAA High",
    "SMAA Ultra",
    "MSAA 2x",
    "MSAA 4x",
    "MSAA 8x"
}
local dynamic_light_levels = { "0", "8", "16", "24", "32" }
local effect_light_levels = { "0", "32", "64", "128" }

local function val_selection(left, right, display, values, vmin, vmax, vcurrent)
{
    local state = {}
    state.vmin = vmin
    state.vmax = vmax
    state.vcurrent = vcurrent
    state.values = values
    local function setval(idx)
    {
        local i = idx
        if (i < vmin) i = vmax;
        if (i > vmax) i = vmin;
        state.vcurrent = i
        display.Text = state.values[state.vcurrent]
    }
    left.OnClick(() => setval(state.vcurrent - 1));
    right.OnClick(() => setval(state.vcurrent + 1));
    setval(vcurrent)
    return state
}

local function level_to_idx(value, values, default)
{
    for (i, level in ipairs(values)) {
        if (level == tostring(value)) return i;
    }
    return default
}

local function dynamic_light_budget_value(index)
{
    if (index == 1) return 0;
    if (index == 2) return 8;
    if (index == 3) return 16;
    if (index == 4) return 24;
    return 32;
}

local function effect_light_budget_value(index)
{
    if (index == 1) return 0;
    if (index == 2) return 32;
    if (index == 3) return 64;
    return 128;
}

// Anisotropy Levels
local function idx_to_anisotropy(i) => i == 1 ? 0 : math.pow(2, i - 1);

local function anisotropy_to_idx(i)
{
    if (i == 0) return 1;
    local x = 2
    for (j in 2..10) {
        if(x == i) return j;
        x *= 2;
    }
    return 1;
}

class options : options_Designer with Modal
{
    options()
    {
        base();
        local e = this.Elements
        this.isModal = false
        this.Elements.goback.OnClick(() => this.do_goback());
        this.Widget.OnEscape(() => this.do_goback());
        this.Panels = {
            { e.performance, e.win_performance },
            { e.general, e.win_display },
            { e.effects, e.win_effects },
            { e.audio, e.win_audio },
            { e.controls, e.win_controls }
        }
        for (p in this.Panels)
            p[1].OnClick(() => this.panel(p));
        
        this.panel(this.Panels[1])
        this.opts = Game.GetCurrentSettings()
        e.sfxvol.Value = this.opts.SfxVolume
        e.voicevol.Value = this.opts.VoiceVolume
        this.keymap = Game.GetKeyMap()

        e.listtable.SetData(this.keymap)

        e.listtable.OnDoubleClick((row, column) => {

            local mk = new mapkey(this.keymap.GetKeyId(row), (reason) => {
                if (reason == 'cancel')
                    this.keymap.CancelCapture();
                elseif (reason == 'clear')
                    this.keymap.ClearCapture();
            });
            OpenModal(mk)
            this.keymap.CaptureInput(row, column != 2, (state, combo, key, accept) => {
                mk.Close('captured')
                if (state == 'overwrite')
                    OpenModal(new alreadymapped(combo, key, (e) => { if (e == 'continue')  accept(); }));
            });

        });

        e.musicvol.Value = this.opts.MusicVolume
        e.ppl.Selected = this.opts.PerPixelLighting
        e.normalmaps.Selected = this.opts.SurfaceNormalMapsEnabled
        e.generated_tangents.Selected = this.opts.SurfaceGeneratedTangentsEnabled
        e.surface_pbr_maps.Selected = this.opts.SurfacePbrMapsEnabled
        e.shadows.Selected = this.opts.RenderShadows
        e.ssao.Selected = this.opts.RenderSsao
        e.ssao_radius.Min = 0.05
        e.ssao_radius.Max = 50
        e.ssao_radius.Value = this.opts.SsaoRadius
        e.ssao_strength.Min = 0
        e.ssao_strength.Max = 4
        e.ssao_strength.Value = this.opts.SsaoStrength
        e.ssao_bias.Min = 0.0001
        e.ssao_bias.Max = 0.25
        e.ssao_bias.Value = this.opts.SsaoBias
        e.environment_maps.Selected = this.opts.PbrEnvironmentMapsEnabled
        e.legacy_environment_maps.Selected = this.opts.RenderLegacyEnvironmentMaps
        e.diffuse_ibl.Selected = this.opts.PbrDiffuseIblEnabled
        e.dynamic_lighting.Selected = this.opts.DynamicLighting
        e.transient_effect_lights.Selected = this.opts.RenderTransientEffectLights
        e.weapon_muzzle_lights.Selected = this.opts.RenderWeaponMuzzleLights
        e.projectile_beams.Selected = this.opts.RenderProjectileBeams
        e.particle_effects.Selected = this.opts.RenderParticleEffects
        e.soft_particles.Selected = this.opts.RenderSoftParticles
        e.soft_particle_distance.Min = 0.05
        e.soft_particle_distance.Max = 20
        e.soft_particle_distance.Value = this.opts.SoftParticleDistance
        e.sun_lens_glow.Selected = this.opts.RenderSunLensGlow
        e.sun_ambient.Selected = this.opts.RenderSunAmbient
        e.sun_ambient_strength.Min = 0
        e.sun_ambient_strength.Max = 1
        e.sun_ambient_strength.Value = this.opts.RenderSunAmbientStrength
        e.hdr.Selected = this.opts.RenderHdr
        e.hdr_exposure.Min = -4
        e.hdr_exposure.Max = 4
        e.hdr_exposure.Value = this.opts.HdrExposure
        e.hdr.OnClick(() => {
            this.opts.RenderHdr = e.hdr.Selected
            local settings = Game.GetCurrentSettings()
            settings.RenderHdr = e.hdr.Selected
            Game.ApplySettings(settings)
        })
        e.bloom.Selected = this.opts.RenderBloom
        e.bloom_threshold.Min = 0
        e.bloom_threshold.Max = 8
        e.bloom_threshold.Value = this.opts.BloomThreshold
        e.bloom_strength.Min = 0
        e.bloom_strength.Max = 2
        e.bloom_strength.Value = this.opts.BloomStrength
        e.bloom_radius.Min = 0.25
        e.bloom_radius.Max = 4
        e.bloom_radius.Value = this.opts.BloomRadius
        e.bloom_resolution_scale.Min = 0.125
        e.bloom_resolution_scale.Max = 1
        e.bloom_resolution_scale.Value = this.opts.BloomResolutionScale
        e.bloom_kernel_pairs.Min = 1
        e.bloom_kernel_pairs.Max = 4
        e.bloom_kernel_pairs.Value = this.opts.BloomKernelPairs
        e.soft_particles.OnClick(() => {
            this.opts.RenderSoftParticles = e.soft_particles.Selected
            local settings = Game.GetCurrentSettings()
            settings.RenderSoftParticles = e.soft_particles.Selected
            settings.SoftParticleDistance = e.soft_particle_distance.Value
            Game.ApplySettings(settings)
        })
        e.normalmaps.OnClick(() => {
            this.opts.SurfaceNormalMapsEnabled = e.normalmaps.Selected
            local settings = Game.GetCurrentSettings()
            settings.SurfaceNormalMapsEnabled = e.normalmaps.Selected
            Game.ApplySettings(settings)
        })
        e.generated_tangents.OnClick(() => {
            this.opts.SurfaceGeneratedTangentsEnabled = e.generated_tangents.Selected
            local settings = Game.GetCurrentSettings()
            settings.SurfaceGeneratedTangentsEnabled = e.generated_tangents.Selected
            Game.ApplySettings(settings)
        })
        e.surface_pbr_maps.OnClick(() => {
            this.opts.SurfacePbrMapsEnabled = e.surface_pbr_maps.Selected
            local settings = Game.GetCurrentSettings()
            settings.SurfacePbrMapsEnabled = e.surface_pbr_maps.Selected
            Game.ApplySettings(settings)
        })
        e.environment_maps.OnClick(() => {
            this.opts.PbrEnvironmentMapsEnabled = e.environment_maps.Selected
            local settings = Game.GetCurrentSettings()
            settings.PbrEnvironmentMapsEnabled = e.environment_maps.Selected
            Game.ApplySettings(settings)
        })
        e.legacy_environment_maps.OnClick(() => {
            this.opts.RenderLegacyEnvironmentMaps = e.legacy_environment_maps.Selected
            local settings = Game.GetCurrentSettings()
            settings.RenderLegacyEnvironmentMaps = e.legacy_environment_maps.Selected
            Game.ApplySettings(settings)
        })
        e.diffuse_ibl.OnClick(() => {
            this.opts.PbrDiffuseIblEnabled = e.diffuse_ibl.Selected
            local settings = Game.GetCurrentSettings()
            settings.PbrDiffuseIblEnabled = e.diffuse_ibl.Selected
            Game.ApplySettings(settings)
        })
        e.bloom.OnClick(() => {
            this.opts.RenderBloom = e.bloom.Selected
            local settings = Game.GetCurrentSettings()
            settings.RenderBloom = e.bloom.Selected
            Game.ApplySettings(settings)
        })
        e.shadows.OnClick(() => {
            this.opts.RenderShadows = e.shadows.Selected
            local settings = Game.GetCurrentSettings()
            settings.RenderShadows = e.shadows.Selected
            Game.ApplySettings(settings)
        })
        e.ssao.OnClick(() => {
            this.opts.RenderSsao = e.ssao.Selected
            this.opts.SsaoRadius = e.ssao_radius.Value
            this.opts.SsaoStrength = e.ssao_strength.Value
            this.opts.SsaoBias = e.ssao_bias.Value
            local settings = Game.GetCurrentSettings()
            settings.RenderSsao = e.ssao.Selected
            settings.SsaoRadius = e.ssao_radius.Value
            settings.SsaoStrength = e.ssao_strength.Value
            settings.SsaoBias = e.ssao_bias.Value
            Game.ApplySettings(settings)
        })
        e.sun_ambient.OnClick(() => {
            this.opts.RenderSunAmbient = e.sun_ambient.Selected
            local settings = Game.GetCurrentSettings()
            settings.RenderSunAmbient = e.sun_ambient.Selected
            Game.ApplySettings(settings)
        })
        e.nebulae.Selected = this.opts.RenderNebulae
        e.starsphere.Selected = this.opts.RenderStarsphere
        e.vsync.Selected = this.opts.VSync
        this.AnisotropyLevels = this.opts.AnisotropyLevels()
        local anisotropy = { "NONE" }
        for (i in this.AnisotropyLevels)
            table.insert(anisotropy, tostring(i) + "x AF");
    
        this.Antialias = val_selection(e.msaa_left, e.msaa_right, e.msaa_display, antialias_levels, 1, this.opts.MaxAALevel() + 1, this.opts.Antialias + 1)
        this.SurfaceProfile = val_selection(e.surface_left, e.surface_right, e.surface_display, { "ORIGINAL", "MINIMAL", "STANDARD", "FULL" }, 1, 4, this.opts.GetSurfaceProfileIndex() + 1)
        this.DynamicLightBudget = val_selection(e.dynamic_light_left, e.dynamic_light_right, e.dynamic_light_display,
            dynamic_light_levels, 1, dynamic_light_levels.length,
            level_to_idx(this.opts.DynamicLightBudget, dynamic_light_levels, 5))
        this.TransientEffectLightBudget = val_selection(e.effect_light_left, e.effect_light_right, e.effect_light_display,
            effect_light_levels, 1, effect_light_levels.length,
            level_to_idx(this.opts.TransientEffectLightBudget, effect_light_levels, 4))
        this.AF = val_selection(e.af_left, e.af_right, e.af_display, anisotropy, 1, anisotropy.length, anisotropy_to_idx(this.opts.Anisotropy))

        this.controlcategories = { e.cat_ship, e.cat_ui, e.cat_mp }
        e.cat_ship.OnClick(() => this.setcontrolcategory(1))
        e.cat_ui.OnClick(() => this.setcontrolcategory(2))
        e.cat_mp.OnClick(() => this.setcontrolcategory(3))
        e.ctrl_default.OnClick(() => this.keymap.DefaultBindings())
        e.ctrl_cancel.OnClick(() => this.keymap.ResetBindings())
    }

    do_goback()
    {
        local e = this.Elements
        this.opts.SfxVolume = e.sfxvol.Value
        this.opts.MusicVolume = e.musicvol.Value
        this.opts.VoiceVolume = e.voicevol.Value
        this.opts.PerPixelLighting = e.ppl.Selected
        this.opts.SurfaceNormalMapsEnabled = e.normalmaps.Selected
        this.opts.SurfaceGeneratedTangentsEnabled = e.generated_tangents.Selected
        this.opts.SurfacePbrMapsEnabled = e.surface_pbr_maps.Selected
        this.opts.PbrEnvironmentMapsEnabled = e.environment_maps.Selected
        this.opts.RenderLegacyEnvironmentMaps = e.legacy_environment_maps.Selected
        this.opts.PbrDiffuseIblEnabled = e.diffuse_ibl.Selected
        this.opts.DynamicLighting = e.dynamic_lighting.Selected
        this.opts.RenderTransientEffectLights = e.transient_effect_lights.Selected
        this.opts.RenderWeaponMuzzleLights = e.weapon_muzzle_lights.Selected
        this.opts.RenderProjectileBeams = e.projectile_beams.Selected
        this.opts.RenderParticleEffects = e.particle_effects.Selected
        this.opts.RenderSoftParticles = e.soft_particles.Selected
        this.opts.SoftParticleDistance = e.soft_particle_distance.Value
        this.opts.RenderSunLensGlow = e.sun_lens_glow.Selected
        this.opts.RenderSunAmbient = Game.GetCurrentSettings().RenderSunAmbient
        this.opts.RenderShadows = Game.GetCurrentSettings().RenderShadows
        this.opts.RenderSsao = Game.GetCurrentSettings().RenderSsao
        this.opts.SsaoRadius = e.ssao_radius.Value
        this.opts.SsaoStrength = e.ssao_strength.Value
        this.opts.SsaoBias = e.ssao_bias.Value
        this.opts.RenderHdr = Game.GetCurrentSettings().RenderHdr
        this.opts.HdrExposure = e.hdr_exposure.Value
        this.opts.RenderBloom = Game.GetCurrentSettings().RenderBloom
        this.opts.RenderSunAmbientStrength = e.sun_ambient_strength.Value
        this.opts.BloomThreshold = e.bloom_threshold.Value
        this.opts.BloomStrength = e.bloom_strength.Value
        this.opts.BloomRadius = e.bloom_radius.Value
        this.opts.BloomResolutionScale = e.bloom_resolution_scale.Value
        this.opts.BloomKernelPairs = math.floor(e.bloom_kernel_pairs.Value + 0.5)
        this.opts.RenderNebulae = e.nebulae.Selected
        this.opts.RenderStarsphere = e.starsphere.Selected
        this.opts.VSync = e.vsync.Selected
        this.opts.SetSurfaceProfileIndex(this.SurfaceProfile.vcurrent - 1)
        this.opts.DynamicLightBudget = dynamic_light_budget_value(this.DynamicLightBudget.vcurrent)
        this.opts.TransientEffectLightBudget = effect_light_budget_value(this.TransientEffectLightBudget.vcurrent)
        this.opts.Antialias = this.Antialias.vcurrent - 1
        this.opts.Anisotropy = idx_to_anisotropy(this.AF.vcurrent)
        this.keymap.Save();
        Game.ApplySettings(this.opts)
        if (this.isModal) {
            Game.Resume()
            this.Close()
        } else {
            OpenScene("mainmenu")
        }
    }
    asmodal()
    {
        this.ModalInit()
        this.Elements.fllogo.Visible = false
        this.Elements.backdrop.Visible = true
        this.Elements.goback.Strid = STRID_RETURN_TO_GAME
        this.isModal = true
        return this;
    }

    panel(p)
    {
        for(panel in this.Panels) {
            if(panel[1] == p[1]) {
                panel[1].Selected = true;
                panel[2].Visible = true;
            } else {
                panel[1].Selected = false;
                panel[2].Visible = false;
            }
        }
    }

    setcontrolcategory(cat)
    {
        this.keymap.SetGroup(cat - 1);
        for (index, value in ipairs(this.controlcategories)) {
            value.Selected = index == cat
        }
    }
}
