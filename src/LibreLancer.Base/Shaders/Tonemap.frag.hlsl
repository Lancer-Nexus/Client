[[vk::combinedImageSampler]] Texture2D<float4> SceneTexture : register(t0, TEXTURE_SPACE);
[[vk::combinedImageSampler]] SamplerState SceneSampler : register(s0, TEXTURE_SPACE);
[[vk::combinedImageSampler]] Texture2D<float4> BloomTexture : register(t1, TEXTURE_SPACE);
[[vk::combinedImageSampler]] SamplerState BloomSampler : register(s1, TEXTURE_SPACE);
[[vk::combinedImageSampler]] Texture2D<float4> BloomMediumTexture : register(t2, TEXTURE_SPACE);
[[vk::combinedImageSampler]] SamplerState BloomMediumSampler : register(s2, TEXTURE_SPACE);
[[vk::combinedImageSampler]] Texture2D<float4> BloomWideTexture : register(t3, TEXTURE_SPACE);
[[vk::combinedImageSampler]] SamplerState BloomWideSampler : register(s3, TEXTURE_SPACE);

cbuffer Parameters : register(b3, UNIFORM_SPACE)
{
    float4 ToneMapParameters;
}

float3 AcesFitted(float3 color)
{
    const float a = 2.51;
    const float b = 0.03;
    const float c = 2.43;
    const float d = 0.59;
    const float e = 0.14;
    return saturate((color * (a * color + b)) / (color * (c * color + d) + e));
}

float4 main(float4 position : SV_Position, float2 uv : TEXCOORD0) : SV_Target0
{
    float4 source = SceneTexture.Sample(SceneSampler, uv);
    float3 bloom = 0.0;
    if (ToneMapParameters.y > 0.0)
    {
        float mediumWeight = saturate(ToneMapParameters.z);
        float wideWeight = saturate(ToneMapParameters.w);
        float baseWeight = max(0.0, 1.0 - mediumWeight - wideWeight);
        bloom = (BloomTexture.Sample(BloomSampler, uv).rgb * baseWeight +
                 BloomMediumTexture.Sample(BloomMediumSampler, uv).rgb * mediumWeight +
                 BloomWideTexture.Sample(BloomWideSampler, uv).rgb * wideWeight) * ToneMapParameters.y;
    }
    float3 mapped = AcesFitted(max(source.rgb + bloom, 0.0) * exp2(ToneMapParameters.x));
    float3 displayColor = lerp(mapped * 12.92,
        1.055 * pow(mapped, 1.0 / 2.4) - 0.055,
        step(0.0031308, mapped));
    return float4(displayColor, source.a);
}
