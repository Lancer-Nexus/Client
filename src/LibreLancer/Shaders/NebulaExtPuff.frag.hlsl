#include "includes/OutputColor.hlsl"

[[vk::combinedImageSampler]] Texture2D<float4> Texture : register(t0, TEXTURE_SPACE);
[[vk::combinedImageSampler]] SamplerState Sampler : register(s0, TEXTURE_SPACE);

struct PSInput
{
    float2 texCoord: TEXCOORD0;
    float4 innerColor : TEXCOORD1;
    float4 outerColor : TEXCOORD2;
};

cbuffer Uniform : register(b3, UNIFORM_SPACE)
{
    float BlendFactor;
};

float4 main(PSInput input) : SV_Target0
{
    float4 texel = Texture.Sample(Sampler, input.texCoord);
    float3 sampleColor = LinearizeLegacyInput(texel.rgb) *
                         LinearizeLegacyInput(input.innerColor.rgb);
    float3 outerColor = LinearizeLegacyInput(input.outerColor.rgb);
    return ToLinearSceneOutput(float4(
        lerp(sampleColor, outerColor, BlendFactor),
        texel.a * input.innerColor.a));
}
