#include "includes/Lighting.hlsl"
#include "includes/Modulate.hlsl"
#include "includes/OutputColor.hlsl"

[[vk::combinedImageSampler]] Texture2D<float4> DtTexture : register(t0, TEXTURE_SPACE);
[[vk::combinedImageSampler]] SamplerState DtSampler : register(s0, TEXTURE_SPACE);

[[vk::combinedImageSampler]] Texture2D<float4> Dm0Texture : register(t1, TEXTURE_SPACE);
[[vk::combinedImageSampler]] SamplerState Dm0Sampler : register(s1, TEXTURE_SPACE);

[[vk::combinedImageSampler]] Texture2D<float4> Dm1Texture : register(t2, TEXTURE_SPACE);
[[vk::combinedImageSampler]] SamplerState Dm1Sampler : register(s2, TEXTURE_SPACE);

struct Input
{
    float2 texCoord: TEXCOORD0;
    float2 texCoord2: TEXCOORD1;
    float3 worldPosition: TEXCOORD2;
    float3 normal: TEXCOORD3;
    float4 color: TEXCOORD4;
    float4 viewPosition: TEXCOORD5;
#ifdef VERTEX_LIGHTING
    float3 diffuseTermFront: TEXCOORD6;
    float3 diffuseTermBack: TEXCOORD7;
    float3 ambientTermFront: TEXCOORD8;
    float3 ambientTermBack: TEXCOORD9;
#endif
    bool frontFacing: SV_IsFrontFace;
};

cbuffer UniformParameters : register(b3, UNIFORM_SPACE)
{
    float4 Ac;
    float4 Dc;
    float TileRate0;
    float TileRate1;
    float FlipU;
    float FlipV;
    float4 Padding;
};

float4 main(Input input) : SV_Target0
{
    float2 uv = float2(
        FlipU > 0 ? 1 - input.texCoord.x : input.texCoord.x,
        FlipV > 0 ? 1 - input.texCoord.y : input.texCoord.y);
    float4 tex = DtTexture.Sample(DtSampler, uv);
    float4 detail0 = Dm0Texture.Sample(Dm0Sampler, uv * TileRate0);
    float4 detail1 = Dm1Texture.Sample(Dm1Sampler, uv * TileRate1);
    detail0.rgb = LinearizeLegacyInput(detail0.rgb);
    detail1.rgb = LinearizeLegacyInput(detail1.rgb);

    float4 baseColor;
#ifdef VERTEX_LIGHTING
    baseColor = ApplyVertexLighting(Ac, 0, Dc, float4(1,1,1,1), tex, input.viewPosition,
        input.frontFacing ? input.diffuseTermFront : input.diffuseTermBack,
        input.frontFacing ? input.ambientTermFront : input.ambientTermBack);
#else
    baseColor = ApplyPixelLighting(Ac, 0, Dc, float4(1,1,1,1), tex, input.worldPosition, input.viewPosition, input.normal, input.frontFacing);
#endif

    baseColor.a = 1;

    float4 detail = float4(tex.a < 0.99 ? detail0.rgb : detail1.rgb, 1.0);

    float4 outputColor = Mod2x(baseColor, detail);
    outputColor.a = Padding.x;
    return ToLinearSceneOutput(outputColor);
};
