#ifndef LL_OUTPUT_COLOR_INCLUDED
#define LL_OUTPUT_COLOR_INCLUDED

#ifndef LL_RENDER_COLOR_SPACE_PARAMETER_X
cbuffer RenderColorSpace : register(b6, UNIFORM_SPACE)
{
    float4 RenderColorSpaceParameters;
};
#define LL_RENDER_COLOR_SPACE_PARAMETER_X RenderColorSpaceParameters.x
#endif

float3 SRGBToLinearOutput(float3 srgb)
{
    float3 value = max(srgb, 0.0);
    float3 low = value / 12.92;
    float3 high = pow((value + 0.055) / 1.055, 2.4);
    return lerp(low, high, step(0.04045, value));
}

float4 SRGBToLinearOutput(float4 srgb)
{
    return float4(SRGBToLinearOutput(srgb.rgb), srgb.a);
}

float4 ToSceneOutput(float4 displayColor)
{
    if (LL_RENDER_COLOR_SPACE_PARAMETER_X > 0.5)
        displayColor.rgb = SRGBToLinearOutput(displayColor.rgb);
    return displayColor;
}

float3 LinearToSRGBOutput(float3 linearRgb)
{
    float3 value = max(linearRgb, 0.0);
    float3 low = value * 12.92;
    float3 high = 1.055 * pow(value, 1.0 / 2.4) - 0.055;
    return lerp(low, high, step(0.0031308, value));
}

float4 ToDisplayOutput(float4 linearColor)
{
    if (LL_RENDER_COLOR_SPACE_PARAMETER_X < 0.5)
        linearColor.rgb = LinearToSRGBOutput(linearColor.rgb);
    return linearColor;
}

float3 LinearizeLegacyInput(float3 color)
{
    return LL_RENDER_COLOR_SPACE_PARAMETER_X > 0.5 ? SRGBToLinearOutput(color) : color;
}

float4 ToLinearSceneOutput(float4 linearColor)
{
    return linearColor;
}

#endif
