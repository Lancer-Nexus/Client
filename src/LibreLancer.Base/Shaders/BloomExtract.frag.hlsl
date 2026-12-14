[[vk::combinedImageSampler]] Texture2D<float4> SceneTexture : register(t0, TEXTURE_SPACE);
[[vk::combinedImageSampler]] SamplerState SceneSampler : register(s0, TEXTURE_SPACE);
cbuffer Parameters : register(b3, UNIFORM_SPACE) { float4 BloomParameters; }

float3 SampleScene(float2 uv) { return SceneTexture.Sample(SceneSampler, uv).rgb; }

float4 main(float4 position : SV_Position, float2 uv : TEXCOORD0) : SV_Target0
{
    float2 texel = BloomParameters.xy;
    // Each bilinear tap averages one 2x2 quadrant of the 4x4 source footprint.
    float3 color = (SampleScene(uv + texel * float2(-1.0, -1.0)) +
                    SampleScene(uv + texel * float2( 1.0, -1.0)) +
                    SampleScene(uv + texel * float2(-1.0,  1.0)) +
                    SampleScene(uv + texel * float2( 1.0,  1.0))) * 0.25;
    // The scene is linear HDR here. A Rec. 709 luminance threshold avoids
    // treating a saturated channel as equally bright to a neutral source.
    float brightness = dot(color, float3(0.2126, 0.7152, 0.0722));
    float threshold = BloomParameters.z;
    float soft = max(BloomParameters.w, 0.0001);
    float softContribution = clamp(brightness - threshold + soft, 0.0, 2.0 * soft);
    softContribution = softContribution * softContribution / (4.0 * soft);
    float contribution = max(brightness - threshold, softContribution);
    return float4(color * (contribution / max(brightness, 0.0001)), 1.0);
}
