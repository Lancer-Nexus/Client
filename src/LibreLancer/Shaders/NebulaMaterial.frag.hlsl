#include "includes/OutputColor.hlsl"

[[vk::combinedImageSampler]] Texture2D<float4> Texture : register(t0, TEXTURE_SPACE);
[[vk::combinedImageSampler]] SamplerState Sampler : register(s0, TEXTURE_SPACE);

struct PSInput
{
    float2 texCoord: TEXCOORD0;
    float4 color: TEXCOORD1;
};

cbuffer MaterialParameters : register(b3, UNIFORM_SPACE)
{
    float4 Dc;
};

float4 main(PSInput input) : SV_Target0
{
    float4 texel = Texture.Sample(Sampler, input.texCoord);
    float3 tint = LinearizeLegacyInput(Dc.rgb) * LinearizeLegacyInput(input.color.rgb);
    return ToLinearSceneOutput(float4(LinearizeLegacyInput(texel.rgb) * tint,
        texel.a * Dc.a * input.color.a));
}
