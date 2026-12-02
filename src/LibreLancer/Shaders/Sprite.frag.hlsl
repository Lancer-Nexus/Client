#include "includes/OutputColor.hlsl"

[[vk::combinedImageSampler]] Texture2D<float4> Texture : register(t0, TEXTURE_SPACE);
[[vk::combinedImageSampler]] SamplerState Sampler : register(s0, TEXTURE_SPACE);

struct PSInput
{
    float2 texCoord: TEXCOORD0;
    float4 color: TEXCOORD1;
};

float4 main(PSInput input) : SV_Target0
{
    float4 texel = Texture.Sample(Sampler, input.texCoord);
    return ToLinearSceneOutput(float4(
        LinearizeLegacyInput(texel.rgb) * LinearizeLegacyInput(input.color.rgb),
        texel.a * input.color.a));
}
