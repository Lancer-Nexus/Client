#include "includes/OutputColor.hlsl"

[[vk::combinedImageSampler]] Texture2D<float4> Texture : register(t0, TEXTURE_SPACE);
[[vk::combinedImageSampler]] SamplerState Sampler : register(s0, TEXTURE_SPACE);

struct PSInput
{
    float2 texCoord: TEXCOORD0;
};

cbuffer MaterialParameters: register(b2, UNIFORM_SPACE)
{
    float4 Dc;
};

float4 main(PSInput input) : SV_Target0
{
    float4 texel = Texture.Sample(Sampler, input.texCoord);
    return ToLinearSceneOutput(float4(
        LinearizeLegacyInput(texel.rgb) * LinearizeLegacyInput(Dc.rgb),
        texel.a * Dc.a));
}
