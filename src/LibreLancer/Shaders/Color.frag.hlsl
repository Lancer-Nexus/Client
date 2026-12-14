#include "includes/OutputColor.hlsl"

struct Input
{
    float4 color: TEXCOORD0;
};

float4 main(Input input) : SV_Target0
{
    return ToLinearSceneOutput(float4(
        LinearizeLegacyInput(input.color.rgb), input.color.a));
}
