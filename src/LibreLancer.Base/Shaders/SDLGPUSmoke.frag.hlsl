[[vk::combinedImageSampler]] Texture2D<float2> NormalTexture : register(t0, TEXTURE_SPACE);
[[vk::combinedImageSampler]] SamplerState DiffuseSampler : register(s0, TEXTURE_SPACE);

float4 main(float2 uv : TEXCOORD0, float3 baseNormal : TEXCOORD1) : SV_Target0
{
    float2 xy = NormalTexture.Sample(DiffuseSampler, uv).rg * 2.0 - 1.0;
    float3 tangentNormal = normalize(float3(xy, sqrt(max(1.0 - dot(xy, xy), 0.0))));
    float3 helper = abs(baseNormal.z) < 0.9 ? float3(0.0, 0.0, 1.0) : float3(0.0, 1.0, 0.0);
    float3 tangent = normalize(cross(helper, baseNormal));
    float3 bitangent = cross(baseNormal, tangent);
    float3 normal = normalize(tangent * tangentNormal.x + bitangent * tangentNormal.y +
                              baseNormal * tangentNormal.z);
    return float4((normal * 0.5 + 0.5) * 2.0, 1.0);
}
