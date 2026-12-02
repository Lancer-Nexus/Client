[[vk::combinedImageSampler]] Texture2D<float4> SceneTexture : register(t0, TEXTURE_SPACE);
[[vk::combinedImageSampler]] Texture2D<float> DepthTexture : register(t1, TEXTURE_SPACE);
[[vk::combinedImageSampler]] SamplerState SceneSampler : register(s0, TEXTURE_SPACE);
[[vk::combinedImageSampler]] SamplerState DepthSampler : register(s1, TEXTURE_SPACE);
cbuffer Parameters : register(b3, UNIFORM_SPACE)
{
    float4x4 InverseProjection;
    float4 AoSettings;  // world radius, strength, depth bias, projection Y scale
    float4 TexelSize;   // inverse width, inverse height, width, height
}

float3 ReconstructViewPosition(float2 uv, float depth)
{
    float2 ndc = uv * 2.0 - 1.0;
    // System.Numerics projections use zero-to-one clip depth. OpenGL's
    // default viewport mapping stores that range in the upper half of [0, 1].
    float ndcDepth = depth * 2.0 - 1.0;
    float4 view = mul(float4(ndc, ndcDepth, 1.0), InverseProjection);
    return view.xyz / max(abs(view.w), 1e-6) * sign(view.w);
}

float OcclusionAt(float2 uv, float3 center, float3 normal)
{
    float sampleDepth = DepthTexture.Sample(DepthSampler, uv).r;
    if (sampleDepth >= 0.99999)
        return 0.0;
    float3 delta = ReconstructViewPosition(uv, sampleDepth) - center;
    float distanceToSample = length(delta);
    float radius = AoSettings.x;
    if (distanceToSample <= 1e-4 || distanceToSample >= radius)
        return 0.0;
    float facing = dot(normal, delta / distanceToSample);
    float rangeWeight = 1.0 - smoothstep(radius * 0.35, radius, distanceToSample);
    return max(facing - AoSettings.z, 0.0) * rangeWeight;
}

float4 main(float4 position : SV_Position, float2 uv : TEXCOORD0) : SV_Target0
{
    float centerDepth = DepthTexture.Sample(DepthSampler, uv).r;
    float4 scene = SceneTexture.Sample(SceneSampler, uv);
    if (centerDepth >= 0.99999 || AoSettings.y <= 0.0)
        return scene;

    float3 center = ReconstructViewPosition(uv, centerDepth);
    float2 texel = TexelSize.xy;
    float3 left = ReconstructViewPosition(uv - float2(texel.x, 0.0),
        DepthTexture.Sample(DepthSampler, uv - float2(texel.x, 0.0)).r);
    float3 right = ReconstructViewPosition(uv + float2(texel.x, 0.0),
        DepthTexture.Sample(DepthSampler, uv + float2(texel.x, 0.0)).r);
    float3 down = ReconstructViewPosition(uv - float2(0.0, texel.y),
        DepthTexture.Sample(DepthSampler, uv - float2(0.0, texel.y)).r);
    float3 up = ReconstructViewPosition(uv + float2(0.0, texel.y),
        DepthTexture.Sample(DepthSampler, uv + float2(0.0, texel.y)).r);

    float3 dx = abs(abs(right.z) - abs(center.z)) < abs(abs(left.z) - abs(center.z))
        ? right - center : center - left;
    float3 dy = abs(abs(up.z) - abs(center.z)) < abs(abs(down.z) - abs(center.z))
        ? up - center : center - down;
    float3 normal = normalize(cross(dy, dx));
    float3 towardCamera = normalize(-center);
    if (dot(normal, towardCamera) < 0.0)
        normal = -normal;

    float projectedRadius = AoSettings.x * AoSettings.w * TexelSize.w /
                            max(2.0 * abs(center.z), 1e-4);
    projectedRadius = clamp(projectedRadius, 1.5, 16.0);
    float2 offset = texel * projectedRadius;
    float occlusion = 0.0;
    occlusion += OcclusionAt(uv + offset * float2(-1.0, -1.0), center, normal);
    occlusion += OcclusionAt(uv + offset * float2( 0.0, -1.0), center, normal);
    occlusion += OcclusionAt(uv + offset * float2( 1.0, -1.0), center, normal);
    occlusion += OcclusionAt(uv + offset * float2(-1.0,  0.0), center, normal);
    occlusion += OcclusionAt(uv + offset * float2( 1.0,  0.0), center, normal);
    occlusion += OcclusionAt(uv + offset * float2(-1.0,  1.0), center, normal);
    occlusion += OcclusionAt(uv + offset * float2( 0.0,  1.0), center, normal);
    occlusion += OcclusionAt(uv + offset * float2( 1.0,  1.0), center, normal);

    float ao = saturate(occlusion * (AoSettings.y / 8.0) * 2.25);
    float ambientFactor = 1.0 - ao * 0.62;
    return float4(scene.rgb * ambientFactor, scene.a);
}
