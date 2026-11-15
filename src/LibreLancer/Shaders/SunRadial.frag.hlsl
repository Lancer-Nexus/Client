#include "includes/OutputColor.hlsl"

[[vk::combinedImageSampler]] Texture2D<float4> Texture : register(t0, TEXTURE_SPACE);
[[vk::combinedImageSampler]] SamplerState Sampler : register(s0, TEXTURE_SPACE);

struct Input
{
    float2 texCoord : TEXCOORD0;
    float4 innerColor : TEXCOORD1;
    float4 outerColor : TEXCOORD2;
    float4 position : SV_Position;
};

cbuffer RadialParameter : register(b4, UNIFORM_SPACE)
{
    float OuterAlpha;
};


float4 main(Input input) : SV_Target0
{
    float4 texSample = Texture.Sample(Sampler, input.texCoord);
    float dist = distance(float2(0.5, 0.5), input.texCoord) * 2.;
    float3 innerColor = LinearizeLegacyInput(input.innerColor.rgb);
    float3 outerColor = LinearizeLegacyInput(input.outerColor.rgb);
    float3 blendColor = lerp(innerColor, outerColor, dist);
    float outerAlpha = input.outerColor.a * OuterAlpha;
    float blendAlpha = lerp(input.innerColor.a, outerAlpha, dist);
    return ToLinearSceneOutput(float4(
        LinearizeLegacyInput(texSample.rgb) * blendColor,
        texSample.a * blendAlpha));
}
