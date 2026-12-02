#include "includes/Lighting.hlsl"
#include "includes/Camera.hlsl"
#include "includes/OutputColor.hlsl"

[[vk::combinedImageSampler]] Texture2D<float4> Texture : register(t0, TEXTURE_SPACE);
[[vk::combinedImageSampler]] SamplerState Sampler : register(s0, TEXTURE_SPACE);

struct Input
{
    float2 texCoord: TEXCOORD0;
    float2 texCoord2: TEXCOORD1;
    float3 worldPosition: TEXCOORD2;
    float3 normal: TEXCOORD3;
    float4 color: TEXCOORD4;
    float4 viewPosition: TEXCOORD5;
    bool frontFacing: SV_IsFrontFace;
};

cbuffer BandParameters : register(b3, UNIFORM_SPACE)
{
    float4 ColorShift;
    float TextureAspect;
    float3 Padding;
    float4 FadeDistances;
};

float GetDistanceFade(float distanceSquared)
{
    float4 fadeSquared = FadeDistances * FadeDistances;
    float alpha;
    if (distanceSquared <= fadeSquared.y)
    {
        if (distanceSquared < fadeSquared.x)
            return 0.0;
        float range = fadeSquared.y - fadeSquared.x;
        alpha = range > 0.0 ? (distanceSquared - fadeSquared.x) / range : 1.0;
    }
    else if (distanceSquared < fadeSquared.z)
    {
        alpha = 1.0;
    }
    else if (distanceSquared > fadeSquared.w)
    {
        alpha = 0.0;
    }
    else
    {
        float range = fadeSquared.w - fadeSquared.z;
        alpha = range > 0.0 ? (fadeSquared.w - distanceSquared) / range : 0.0;
    }

    return saturate(alpha);
}

float4 main(Input input) : SV_Target0
{
    float3 cameraToSurface = CameraPosition - input.worldPosition;
    float cameraDistanceSquared = dot(cameraToSurface, cameraToSurface);
    float distanceFade = GetDistanceFade(cameraDistanceSquared);
    float facing = abs(dot(normalize(cameraToSurface), normalize(input.normal)));
    if (facing < 0.3)
        distanceFade = 0.0;
    else if (facing < 0.5)
        distanceFade *= (facing - 0.3) * 5.0;
    float4 tex = Texture.Sample(Sampler, input.texCoord * float2(TextureAspect, 1.0));
    tex.a *= distanceFade;
    // These parameters may not be entirely correct
    return ToLinearSceneOutput(ApplyPixelLighting(
        float4(1.0, 1.0, 1.0, 1.0),
        float4(0.0, 0.0, 0.0, 1.0),
        ColorShift,
        float4(1.0, 1.0, 1.0, 1.0),
        tex,
        input.worldPosition,
        input.viewPosition,
        input.normal,
        input.frontFacing));
};
