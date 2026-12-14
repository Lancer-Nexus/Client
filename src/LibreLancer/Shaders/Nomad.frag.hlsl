#include "includes/OutputColor.hlsl"

[[vk::combinedImageSampler]] Texture2D<float4> DtTexture : register(t0, TEXTURE_SPACE);
[[vk::combinedImageSampler]] SamplerState DtSampler : register(s0, TEXTURE_SPACE);

[[vk::combinedImageSampler]] Texture2D<float4> GradientTexture : register(t1, TEXTURE_SPACE);
[[vk::combinedImageSampler]] SamplerState GradientSampler : register(s1, TEXTURE_SPACE);

struct Input
{
    float2 texCoord: TEXCOORD0;
    float3 N : TEXCOORD1;
    float3 V : TEXCOORD2;
};

cbuffer MaterialParameters : register(b3, UNIFORM_SPACE)
{
    float Oc;
};

float4 main(Input input) : SV_Target0
{
    // Match the legacy Nomad material: negative facing angles use the first
    // gradient sample instead of remapping the full signed range.
    float ratio = clamp(dot(normalize(input.V), normalize(input.N)), 0.0, 1.0);

    float4 nt = GradientTexture.Sample(GradientSampler, float2(ratio, 0.0));
    float4 dt = DtTexture.Sample(DtSampler, input.texCoord);
    float3 color = LinearizeLegacyInput(dt.rgb) + LinearizeLegacyInput(nt.rgb);

    return ToLinearSceneOutput(float4(color, dt.a * nt.a * Oc));
}
