#include "includes/NormalMap.hlsl"
#include "includes/Lighting.hlsl"
#include "includes/Modulate.hlsl"
#include "includes/OutputColor.hlsl"

cbuffer MaterialParameters : register(b3, UNIFORM_SPACE)
{
    float4 Dc;
    float4 Ec;
    float2 FadeRange;
    float Oc;
    float Tex2Type; //>0 for BtSampler
    float NormalStrength;
    float EnvMapStrength;
    float2 NormalPadding;
    float4 TexCoordSelectors;
};

[[vk::combinedImageSampler]] Texture2D<float4> DtTexture : register(t0, TEXTURE_SPACE);
[[vk::combinedImageSampler]] SamplerState DtSampler : register(s0, TEXTURE_SPACE);

[[vk::combinedImageSampler]] Texture2D<float4> EtTexture : register(t1, TEXTURE_SPACE);
[[vk::combinedImageSampler]] SamplerState EtSampler : register(s1, TEXTURE_SPACE);

[[vk::combinedImageSampler]] Texture2D<float4> NtTexture : register(t2, TEXTURE_SPACE);
[[vk::combinedImageSampler]] SamplerState NtSampler : register(s2, TEXTURE_SPACE);

[[vk::combinedImageSampler]] Texture2D<float4> BtTexture : register(t4, TEXTURE_SPACE);
[[vk::combinedImageSampler]] SamplerState BtSampler : register(s4, TEXTURE_SPACE);

#ifdef ENVMAP
[[vk::combinedImageSampler]] TextureCube<float4> EnvTexture : register(t3, TEXTURE_SPACE);
[[vk::combinedImageSampler]] SamplerState EnvSampler : register(s3, TEXTURE_SPACE);
#endif

struct Input
{
    float2 texCoord1: TEXCOORD0;
    float2 texCoord2: TEXCOORD1;
    float3 worldPosition: TEXCOORD2;
#ifdef NORMALMAP
    float3x3 tbn: TEXCOORD3;
#else
    float3 normal: TEXCOORD3;
#endif
    float4 color: TEXCOORD4;
    float4 viewPosition: TEXCOORD5;
#ifdef VERTEX_LIGHTING
    float3 diffuseTermFront: TEXCOORD6;
    float3 diffuseTermBack: TEXCOORD7;
    float3 ambientTermFront: TEXCOORD8;
    float3 ambientTermBack: TEXCOORD9;
#endif
#ifdef ENVMAP
    float3 viewSpaceReflection: TEXCOORD10;
#endif
    bool frontFacing: SV_IsFrontFace;
};

float2 GetTexCoord(int index, Input input)
{
    return TexCoordSelectors[index] > 0 ? input.texCoord2 : input.texCoord1;
}
#ifdef NORMALMAP
float3 getNormal(Input input)
{
    float3 n = DecodeBc5Normal(NtTexture.Sample(NtSampler, GetTexCoord(2, input)).xy, NormalStrength);
    return TransformNormalMap(n, input.tbn);
}
#else
float3 getNormal(Input input)
{
    return normalize(input.normal);
}
#endif

#ifdef DEPTH_ONLY
float4 main(Input input) : SV_Target0
{
#ifdef ALPHATEST_ENABLED
    float alpha = DtTexture.Sample(DtSampler, GetTexCoord(0, input)).a;
    if (alpha < 0.5)
        discard;
#endif
    return 0;
}
#else
float4 main(Input input) : SV_Target0
{
    float4 dtSampled = DtTexture.Sample(DtSampler, GetTexCoord(0, input));
#ifdef ALPHATEST_ENABLED
    if (dtSampled.a < 0.5)
    {
        discard;
    }
#endif
    float4 ec = Ec;
    ec.rgb = LinearizeLegacyInput(ec.rgb);
#ifdef TEX2_ENABLED
    if (Tex2Type != 1)
    {
        float4 emissionTexture = EtTexture.Sample(EtSampler, GetTexCoord(1, input));
        emissionTexture.rgb = LinearizeLegacyInput(emissionTexture.rgb);
        ec *= emissionTexture;
    }
#endif
    float4 ac = float4(1.0, 1.0, 1.0, 1.0);

#ifdef VERTEX_LIGHTING
    float4 color = ApplyVertexLighting(ac, ec, Dc, input.color, dtSampled,
        input.viewPosition,
        input.frontFacing ? input.diffuseTermFront : input.diffuseTermBack,
        input.frontFacing ? input.ambientTermFront : input.ambientTermBack);
#else
    float4 color = ApplyPixelLighting(ac, ec, Dc, input.color,
        dtSampled,
        input.worldPosition, input.viewPosition,
        getNormal(input), input.frontFacing);
#endif

#ifdef TEX2_ENABLED
    if(Tex2Type != 0)
    {
        float4 bt = BtTexture.Sample(BtSampler, GetTexCoord(3, input));
        bt.rgb = LinearizeLegacyInput(bt.rgb);
        color.rgb = Mod2x(color.rgb, bt.rgb);
    }
#endif

#ifdef ENVMAP
    float4 env = EnvTexture.Sample(EnvSampler, input.viewSpaceReflection);
    env.rgb = NormalPadding.x > 0.5 ? env.rgb : LinearizeLegacyInput(env.rgb);
    float3 envrgb = 2 * env.rgb * color.rgb;
    color = float4(lerp(color.rgb, envrgb, EnvMapStrength), color.a);
#endif
    float4 acolor = color * float4(1.0, 1.0, 1.0, Oc);


#ifdef FADE_ENABLED
    float dist = length(input.viewPosition.xyz);
    //FadeRange - x: near, y: far
    float fadeFactor = (FadeRange.y - dist) / (FadeRange.y - FadeRange.x);
    fadeFactor = clamp(fadeFactor, 0.0, 1.0);
    return ToLinearSceneOutput(float4(acolor.rgb, acolor.a * fadeFactor));
#else
    return ToLinearSceneOutput(acolor);
#endif
}
#endif
