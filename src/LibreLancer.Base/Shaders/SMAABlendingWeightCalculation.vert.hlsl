#define SMAA_INCLUDE_VS 1
#define SMAA_INCLUDE_PS 0
#include "SMAAIntegration.hlsl"

struct VSInput
{
    [[vk::location(0)]] float3 position: POSITION;
    [[vk::location(3)]] float2 uv: TEXCOORD0;
};

cbuffer SmaaOrientation : register(b4, UNIFORM_SPACE)
{
    float4 Orientation;
}

struct VSOutput
{
    float4 svPosition : SV_POSITION;
    float2 texcoord: TEXCOORD0;
    float2 pixcoord: TEXCOORD1;
    float4 offset[3]: TEXCOORD2;
};

VSOutput main(VSInput input) {
    VSOutput output;
    output.svPosition = float4(input.position, 1);
    output.texcoord = float2(input.uv.x, Orientation.x > 0.5 ? 1.0 - input.uv.y : input.uv.y);
    SMAABlendingWeightCalculationVS(output.texcoord, output.pixcoord, output.offset);
    return output;
}
