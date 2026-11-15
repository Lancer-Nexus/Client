#include "includes/Lighting.hlsl"
#include "includes/Modulate.hlsl"
#include "includes/NormalMap.hlsl"
#include "includes/OutputColor.hlsl"

[[vk::combinedImageSampler]] Texture2D<float4> DtTexture : register(t0, TEXTURE_SPACE);
[[vk::combinedImageSampler]] SamplerState DtSampler : register(s0, TEXTURE_SPACE);

[[vk::combinedImageSampler]] Texture2D<float4> DmTexture : register(t1, TEXTURE_SPACE);
[[vk::combinedImageSampler]] SamplerState DmSampler : register(s1, TEXTURE_SPACE);

#ifdef NORMALMAP
[[vk::combinedImageSampler]] Texture2D<float4> NmTexture : register(t2, TEXTURE_SPACE);
[[vk::combinedImageSampler]] SamplerState NmSampler : register(s2, TEXTURE_SPACE);
#endif

struct Input
{
    float2 texCoord: TEXCOORD0;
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
    bool frontFacing: SV_IsFrontFace;
};

cbuffer UniformParameters : register(b3, UNIFORM_SPACE)
{
    float4 Ac;
    float4 Dc;
    float TileRate;
    float FlipU;
    float FlipV;
    float NormalStrength;
    float4 _padding;
};

cbuffer TexCoordSelectors : register(b5, UNIFORM_SPACE)
{
    int4 TexCoordSelectors;
};

float2 GetTexCoord(int index, Input input)
{
    return TexCoordSelectors[index] > 0 ? input.texCoord2 : input.texCoord;
}

float4 main(Input input) : SV_Target0
{
    float2 uv = float2(
       FlipU > 0 ? 1 - input.texCoord.x : input.texCoord.x,
       FlipV > 0 ? 1 - input.texCoord.y : input.texCoord.y);
    float4 tex = DtTexture.Sample(DtSampler, uv);
    float4 detail = DmTexture.Sample(DmSampler, uv * TileRate);
    detail.rgb = LinearizeLegacyInput(detail.rgb);
#ifdef NORMALMAP
	float3 tangentNormal = DecodeBc5Normal(NmTexture.Sample(NmSampler, GetTexCoord(2, input)).xy, NormalStrength);
	float3 normal = TransformNormalMap(tangentNormal, input.tbn);
#else
	float3 normal = input.normal;
#endif

    float4 baseColor;
#ifdef VERTEX_LIGHTING
    baseColor = ApplyVertexLighting(Ac, 0, Dc, float4(1,1,1,1), tex, input.viewPosition,
        input.frontFacing ? input.diffuseTermFront : input.diffuseTermBack,
        input.frontFacing ? input.ambientTermFront : input.ambientTermBack);
#else
    baseColor = ApplyPixelLighting(Ac, 0, Dc, float4(1,1,1,1), tex, input.worldPosition, input.viewPosition, normal, input.frontFacing);
#endif

    float4 outputColor = Mod2x(baseColor, detail);
    outputColor.a *= _padding.x;
    return ToLinearSceneOutput(outputColor);
};
