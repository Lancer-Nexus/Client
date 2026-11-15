#include "includes/NormalMap.hlsl"
#include "includes/Lighting.hlsl"
#include "includes/Camera.hlsl"
#include "includes/Transforms.hlsl"

struct Output
{
    float2 texCoord1: TEXCOORD0;
    float2 texCoord2: TEXCOORD1;
    float3 worldPosition: TEXCOORD2;
#ifdef NORMALMAP
    float3x3 tbn: TEXCOORD3;
#else
    float3 normal: TEXCOORD3;
#endif
    float4 color: TEXCOORD4;
    float4 viewPosition: TEXCOORD5;
#ifdef PBR_VIEW_VECTOR
    float3 cameraToSurface: TEXCOORD11;
#endif
#ifdef VERTEX_LIGHTING
    float3 diffuseTermFront: TEXCOORD6;
    float3 diffuseTermBack: TEXCOORD7;
    float3 ambientTermFront: TEXCOORD8;
    float3 ambientTermBack: TEXCOORD9;
#endif
#ifdef ENVMAP
    float3 viewSpaceReflection: TEXCOORD10;
#endif
    float4 position : SV_Position;
};

struct VSInput
{
    [[vk::location(0)]] float3 position: POSITION;
    [[vk::location(2)]] float3 normal: NORMAL;
    [[vk::location(3)]] float2 uv: TEXCOORD0;
    [[vk::location(4)]] float2 uv1: TEXCOORD1;
#ifdef NORMALMAP
    [[vk::location(5)]] float2 tangent0: TEXCOORD2;
    [[vk::location(6)]] float2 tangent1: TEXCOORD3;
#endif
    [[vk::location(10)]] uint4 boneIds: TEXCOORD8;
    [[vk::location(11)]] float4 boneWeights: TEXCOORD9;
};

StructuredBuffer<float4x4> Bones : register(t9, TEXTURE_SPACE);

cbuffer MaterialAnim : register(b4, UNIFORM_SPACE)
{
    float4 MaterialAnim;
}



Output main(VSInput input)
{
    Output output;

    float4x4 boneTransform =
       Bones[input.boneIds[0]] * input.boneWeights[0] +
       Bones[input.boneIds[1]] * input.boneWeights[1] +
       Bones[input.boneIds[2]] * input.boneWeights[2] +
       Bones[input.boneIds[3]] * input.boneWeights[3];

    float3 skinnedPos = mul(float4(input.position, 1.0), boneTransform).xyz;
    float3 skinnedNormal = mul(float4(input.normal, 0.0), boneTransform).xyz;

    output.position = mul(float4(skinnedPos, 1.0), mul(World, ViewProjection));
    output.worldPosition = mul(float4(skinnedPos, 1.0), World).xyz;
    output.viewPosition = mul(float4(skinnedPos, 1.0), mul(World, View));
#ifdef PBR_VIEW_VECTOR
    output.cameraToSurface = CameraPosition - output.worldPosition;
#endif

    float3 n = mul(float4(skinnedNormal, 0.0), NormalMatrix).xyz;

#ifdef NORMALMAP
    float4 tangent = float4(input.tangent0, input.tangent1);
    float3 tangentSkinned = mul(float4(tangent.xyz, 0.0), boneTransform).xyz;
    float3 tangentWorld = mul(float4(tangentSkinned, 0.0), World).xyz;
    output.tbn = MakeNormalMapBasis(n, tangentWorld, tangent.w * NormalMatrix[3][3], MaterialAnim.zw);
#else
    output.normal = n;
#endif

    output.texCoord1 = float2(
        (input.uv.x + MaterialAnim.x) * MaterialAnim.z,
        (input.uv.y + MaterialAnim.y) * MaterialAnim.w
    );
    output.texCoord2 = float2(
        (input.uv1.x + MaterialAnim.x) * MaterialAnim.z,
        (input.uv1.y + MaterialAnim.y) * MaterialAnim.w
    );
    output.color = float4(1.0, 1.0, 1.0, 1.0);

#ifdef VERTEX_LIGHTING
    VertexLightTerms lightTerms = CalculateVertexLighting(output.worldPosition, n);
    output.diffuseTermFront = lightTerms.diffuseTermFront;
    output.diffuseTermBack = lightTerms.diffuseTermBack;
    output.ambientTermFront = lightTerms.ambientTermFront;
    output.ambientTermBack = lightTerms.ambientTermBack;
#endif
#ifdef ENVMAP
    float3 viewNormal = normalize(mul(float4(n, 0.0), View).xyz);
    float3 reflection = reflect(normalize(output.viewPosition.xyz), viewNormal);
    reflection.z = -reflection.z;
    output.viewSpaceReflection = reflection;
#endif
    return output;
}
