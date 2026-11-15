using LibreLancer.Graphics;

namespace LibreLancer.Render;

public interface IRendererSettings
{
    AntialiasMode SelectedAA { get; }
    TextureFiltering SelectedFiltering { get; }
    int SelectedAnisotropy { get; }
    float LodMultiplier { get; }
    bool PerPixelLighting { get; }
    bool DynamicLighting => true;
    int DynamicLightBudget => 32;
    int TransientEffectLightBudget => 128;
    bool RenderNebulae => true;
    bool RenderStarsphere => true;
    bool RenderSunLensGlow => true;
    bool RenderSunLensFlare => true;
    bool RenderSunAmbient => false;
    float RenderSunAmbientStrength => 0.25f;
    bool RenderHdr => false;
    float HdrExposure => 0f;
    bool RenderBloom => false;
    bool RenderDepthPrepass => false;
    bool RenderShadows => false;
    string RenderShadowSource => "auto";
    float RenderShadowBias => 0.0015f;
    bool RenderSsao => false;
    bool RenderSoftParticles => false;
    float SoftParticleDistance => 2f;
    float SsaoRadius => 3f;
    float SsaoStrength => 1.1f;
    float SsaoBias => 0.025f;
    float BloomThreshold => 1f;
    float BloomStrength => 0.18f;
    float BloomRadius => 1f;
    float BloomResolutionScale => 1f;
    int BloomKernelPairs => 2;
    bool RenderProjectileBeams => true;
    bool RenderParticleEffects => true;
    float SpaceDustDetail => 1f;
    bool RenderTransientEffectLights => true;
    bool RenderWeaponMuzzleLights => true;
}
