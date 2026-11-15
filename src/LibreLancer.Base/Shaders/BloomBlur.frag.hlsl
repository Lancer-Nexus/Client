[[vk::combinedImageSampler]] Texture2D<float4> SourceTexture : register(t0, TEXTURE_SPACE);
[[vk::combinedImageSampler]] SamplerState SourceSampler : register(s0, TEXTURE_SPACE);
cbuffer Parameters : register(b3, UNIFORM_SPACE) { float4 BlurParameters; }

float4 main(float4 position : SV_Position, float2 uv : TEXCOORD0) : SV_Target0
{
    float2 stepUv = BlurParameters.xy * BlurParameters.z;
    int pairCount = clamp((int)round(BlurParameters.w), 1, 4);
    const float sigma = 1.8;
    float totalWeight = 1.0;
    [unroll] for (int pairIndex = 1; pairIndex <= 4; pairIndex++)
    {
        if (pairIndex > pairCount) break;
        float x0 = (pairIndex * 2 - 1) / sigma;
        float x1 = (pairIndex * 2) / sigma;
        totalWeight += 2.0 * (exp(-0.5 * x0 * x0) + exp(-0.5 * x1 * x1));
    }

    float4 color = SourceTexture.Sample(SourceSampler, uv);
    [unroll] for (int pairIndex = 1; pairIndex <= 4; pairIndex++)
    {
        if (pairIndex > pairCount) break;
        float x0 = (pairIndex * 2 - 1) / sigma;
        float x1 = (pairIndex * 2) / sigma;
        float weight0 = exp(-0.5 * x0 * x0);
        float weight1 = exp(-0.5 * x1 * x1);
        float pairWeight = weight0 + weight1;
        float pairOffset = pairIndex * 2 - 1 + weight1 / pairWeight;
        color += SourceTexture.Sample(SourceSampler, uv + stepUv * pairOffset) * pairWeight;
        color += SourceTexture.Sample(SourceSampler, uv - stepUv * pairOffset) * pairWeight;
    }
    return color / totalWeight;
}
