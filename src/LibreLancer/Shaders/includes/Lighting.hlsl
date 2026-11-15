#define MAX_LIGHTS 9

struct Light
{
    //1x float4
    float3 Position;
    float Type;
    //2x float4
    float3 Diffuse;
    float Range;
    //3x float4
    float3 Ambient;
    float _pad1;
    //4x float4
    float3 Attenuation;
    float _pad2;
    //5x float4
    float3 Direction;
    float Shadow;
    //6x float4
    float Spotlight;
    float Falloff;
    float Theta;
    float Phi;
};

cbuffer Lighting : register(b2, UNIFORM_SPACE)
{
    //[0]
    float2 FogRange;
    float UseLighting;
    float FogMode; //1x float4
    //[1]
    float3 AmbientColor;
    float LightCount; //2x float4
    //[2]
    float3 FogColor;
    float RenderColorSpaceValue;
    //[3]
    Light Lights[MAX_LIGHTS];
}

#define LL_RENDER_COLOR_SPACE_PARAMETER_X RenderColorSpaceValue
#include "OutputColor.hlsl"

#ifdef SHADOWMAP
[[vk::combinedImageSampler]] Texture2D<float> ShadowDepthTexture : register(t6, TEXTURE_SPACE);
[[vk::combinedImageSampler]] SamplerState ShadowDepthSampler : register(s6, TEXTURE_SPACE);

cbuffer ShadowParameters : register(b7, UNIFORM_SPACE)
{
    float4x4 ShadowViewProjection;
    float4x4 ShadowFarViewProjection;
    float ShadowBias;
    float ShadowTexelSize;
    float ShadowZeroToOneClipDepth;
    float ShadowDebugVisibility;
    float4 ShadowCameraAndSplit;
}

float DirectionalShadowVisibility(float3 worldPosition)
{
    float4 nearClip = mul(float4(worldPosition, 1.0), ShadowViewProjection);
    float4 farClip = mul(float4(worldPosition, 1.0), ShadowFarViewProjection);
    float4 clip = nearClip;
    bool useFar = nearClip.w <= 0.0;
    float3 nearNdc = nearClip.xyz / max(abs(nearClip.w), 1e-6);
    float2 nearUv = nearNdc.xy * 0.5 + 0.5;
    useFar = useFar || distance(worldPosition, ShadowCameraAndSplit.xyz) >= ShadowCameraAndSplit.w ||
             any(nearUv < 0.0) || any(nearUv > 1.0) ||
             nearNdc.z < 0.0 || nearNdc.z > 1.0;
    if (useFar)
        clip = farClip;
    if (clip.w <= 0.0)
        return 1.0;
    float3 ndc = clip.xyz / clip.w;
    float2 uv = ndc.xy * 0.5 + 0.5;
    if (any(uv < 0.0) || any(uv > 1.0) || ndc.z < 0.0 || ndc.z > 1.0)
        return 1.0;
    // Near cascade occupies the lower atlas tile; far occupies the upper tile.
    float tileStart = useFar ? 0.5 : 0.0;
    float tileTexelSizeY = ShadowTexelSize * 0.5;
    uv.y = uv.y * 0.5 + tileStart;
    // Keep the full 3x3 PCF footprint inside this cascade tile. The shader
    // texel size is for a 1024-wide tile; atlas texels are half that tall.
    uv.y = clamp(uv.y, tileStart + tileTexelSizeY * 1.5,
        tileStart + 0.5 - tileTexelSizeY * 1.5);

    // System.Numerics projections use zero-to-one clip depth. OpenGL's default
    // depth mapping stores it in the upper half of [0, 1]; Vulkan keeps it as-is.
    float receiverDepth = ShadowZeroToOneClipDepth > 0.5 ? ndc.z * 0.5 + 0.5 : ndc.z;
    float visible = 0.0;
    [unroll]
    for (int y = -1; y <= 1; y++)
    {
        [unroll]
        for (int x = -1; x <= 1; x++)
        {
            float sampleDepth = ShadowDepthTexture.SampleLevel(
                ShadowDepthSampler, uv + float2(x, y) * float2(ShadowTexelSize, ShadowTexelSize * 0.5), 0);
            visible += receiverDepth - ShadowBias <= sampleDepth ? 1.0 : 0.0;
        }
    }
    return visible / 9.0;
}

float3 DirectionalShadowCoordinates(float3 worldPosition)
{
    float4 nearClip = mul(float4(worldPosition, 1.0), ShadowViewProjection);
    float4 farClip = mul(float4(worldPosition, 1.0), ShadowFarViewProjection);
    float3 nearNdc = nearClip.xyz / max(abs(nearClip.w), 1e-6);
    float2 nearUv = nearNdc.xy * 0.5 + 0.5;
    bool useFar = nearClip.w <= 0.0 ||
                  distance(worldPosition, ShadowCameraAndSplit.xyz) >= ShadowCameraAndSplit.w ||
                  any(nearUv < 0.0) || any(nearUv > 1.0) ||
                  nearNdc.z < 0.0 || nearNdc.z > 1.0;
    float4 clip = useFar ? farClip : nearClip;
    float3 ndc = clip.xyz / max(abs(clip.w), 1e-6);
    float2 atlasUv = ndc.xy * 0.5 + 0.5;
    atlasUv.y = atlasUv.y * 0.5 + (useFar ? 0.5 : 0.0);
    return float3(atlasUv, useFar ? 1.0 : 0.0);
}

float3 DirectionalShadowReceiverSample(float3 worldPosition)
{
    float4 nearClip = mul(float4(worldPosition, 1.0), ShadowViewProjection);
    float4 farClip = mul(float4(worldPosition, 1.0), ShadowFarViewProjection);
    float3 nearNdc = nearClip.xyz / max(abs(nearClip.w), 1e-6);
    float2 nearUv = nearNdc.xy * 0.5 + 0.5;
    bool useFar = nearClip.w <= 0.0 ||
                  distance(worldPosition, ShadowCameraAndSplit.xyz) >= ShadowCameraAndSplit.w ||
                  any(nearUv < 0.0) || any(nearUv > 1.0) ||
                  nearNdc.z < 0.0 || nearNdc.z > 1.0;
    float4 clip = useFar ? farClip : nearClip;
    float3 ndc = clip.xyz / max(abs(clip.w), 1e-6);
    float2 atlasUv = ndc.xy * 0.5 + 0.5;
    atlasUv.y = atlasUv.y * 0.5 + (useFar ? 0.5 : 0.0);
    float receiverDepth = ShadowZeroToOneClipDepth > 0.5 ? ndc.z * 0.5 + 0.5 : ndc.z;
    return float3(atlasUv, receiverDepth);
}

float3 DirectionalShadowComparison(float3 worldPosition)
{
    float3 receiver = DirectionalShadowReceiverSample(worldPosition);
    float depth = ShadowDepthTexture.SampleLevel(ShadowDepthSampler, receiver.xy, 0);
    return float3(DirectionalShadowVisibility(worldPosition), receiver.z, depth);
}
#endif


float quadratic(float x, float3 params)
{
    return x * x * params.x + x * params.y + params.z;
}

struct VertexLightTerms
{
    float3 diffuseTermFront;
    float3 diffuseTermBack;
    float3 ambientTermFront;
    float3 ambientTermBack;
};

VertexLightTerms CalculateVertexLighting(float3 position, float3 normal)
{
    float3 diffuseFront = float3(0, 0, 0);
    float3 diffuseBack = float3(0, 0, 0);
    float3 ambientFront = float3(0, 0, 0);
    float3 ambientBack = float3(0, 0, 0);

    float3 n = normalize(normal);
    float3 nBack = -n;
    for (int i = 0; i < MAX_LIGHTS; i++)
    {
        if (i >= int(LightCount))
            break;
        float3 surfaceToLight;
        float attenuationFront;
        float attenuationBack;

        if (Lights[i].Type == 0)
        {
            surfaceToLight = normalize(-Lights[i].Direction);
            attenuationFront = attenuationBack = 1.0;
        }
        else
        {
            surfaceToLight = normalize(Lights[i].Position - position);
            float distanceToLight = length(Lights[i].Position - position);
            float3 curve = Lights[i].Attenuation;
            float atten = Lights[i].Type == 1.0
                ? 1.0 / (curve.x + curve.y * distanceToLight + curve.z * (distanceToLight * distanceToLight))
                : quadratic(distanceToLight / max(Lights[i].Range,1.), curve);
            if (Lights[i].Spotlight > 0)
            {
                float rho = dot(surfaceToLight, -Lights[i].Direction);
                float theta = Lights[i].Theta;
                float phi = Lights[i].Phi;
                float falloff = Lights[i].Falloff;
                float spotAtten = rho - phi;
                spotAtten = spotAtten / (theta - phi);
                spotAtten = pow(spotAtten, falloff);

                bool insideThetaAndPhi = rho <= theta;
                bool insidePhi = rho > phi;
                spotAtten = insidePhi ? spotAtten : 0.0;
                spotAtten = insideThetaAndPhi ? spotAtten : 1.0;
                spotAtten = clamp(spotAtten, 0.0, 1.0);

                atten *= spotAtten;
            }
            attenuationFront = attenuationBack = atten;
        }

        float diffuseCoefficient = max(dot(n, surfaceToLight), 0.0);
        float3 lightDiffuse = LinearizeLegacyInput(Lights[i].Diffuse);
        float3 lightAmbient = LinearizeLegacyInput(Lights[i].Ambient);
        float3 diffuse = diffuseCoefficient * lightDiffuse;
        diffuseFront += attenuationFront * diffuse;
        ambientFront += attenuationFront * lightAmbient;

        float diffuseBackCoeff = max(dot(nBack, surfaceToLight), 0.0);
        diffuseBack += diffuseBackCoeff * lightDiffuse;
        ambientBack += attenuationBack * lightAmbient;
    }
    VertexLightTerms result;
    result.diffuseTermFront = LL_RENDER_COLOR_SPACE_PARAMETER_X > 0.5 ? diffuseFront : clamp(diffuseFront, 0.0, 1.0);
    result.diffuseTermBack = LL_RENDER_COLOR_SPACE_PARAMETER_X > 0.5 ? diffuseBack : clamp(diffuseBack, 0.0, 1.0);
    result.ambientTermFront = LL_RENDER_COLOR_SPACE_PARAMETER_X > 0.5 ? ambientFront : clamp(ambientFront, 0.0, 1.0);
    result.ambientTermBack = LL_RENDER_COLOR_SPACE_PARAMETER_X > 0.5 ? ambientBack : clamp(ambientBack, 0.0, 1.0);
    return result;
}

#define FOGMODE_LINEAR 3
#define FOGMODE_EXP 1
#define FOGMODE_EXP2 2

float CalculateFogFactor(float4 viewPosition)
{
    float fogFactor;
    float dist = length(viewPosition.xyz);
    if(FogMode == FOGMODE_EXP)
    {
        //FogRange - x: density
        fogFactor = 1.0 / exp(dist * FogRange.x);
    }
    else if (FogMode == FOGMODE_EXP2)
    {
        //FogRange - x: density
        fogFactor = 1.0 / exp((dist * FogRange.x) * (dist * FogRange.x));
    }
    else
    {
        //FogRange - x: near, y: far
        fogFactor = (FogRange.y - dist) / (FogRange.y - FogRange.x);
    }
    return clamp(fogFactor, 0.0, 1.0);
}

float3 ApplyFog(float4 viewPosition, float3 objectColor)
{
    float fogFactor = CalculateFogFactor(viewPosition);
    return lerp(LinearizeLegacyInput(FogColor.rgb), objectColor, fogFactor);
}

float3 ApplyFogLinear(float4 viewPosition, float3 linearObjectColor)
{
    float fogFactor = CalculateFogFactor(viewPosition);
    return lerp(SRGBToLinearOutput(FogColor.rgb), linearObjectColor, fogFactor);
}

float4 ApplyVertexLighting(
    float4 ac, float4 ec, float4 dc, float4 vertexColor, float4 tex,
    float4 viewPosition, float3 vertexDiffuseTerm, float3 vertexAmbientTerm)
{
    dc.rgb = LinearizeLegacyInput(dc.rgb);
    vertexColor.rgb = LinearizeLegacyInput(vertexColor.rgb);
    tex.rgb = LinearizeLegacyInput(tex.rgb);
    ac.rgb = LinearizeLegacyInput(ac.rgb);
    float3 ambientColor = LinearizeLegacyInput(AmbientColor);
    dc.rgb *= vertexColor.rgb;
    dc.a *= vertexColor.a;
    if (UseLighting <= 0)
        return dc * tex;
    float3 color = ac.rgb * (ambientColor + vertexAmbientTerm) + vertexDiffuseTerm;
    if (LL_RENDER_COLOR_SPACE_PARAMETER_X < 0.5)
        color = clamp(color, 0.0f, 1.0f);
    float3 objectColor = (ec.rgb * tex.rgb) + (tex.rgb * dc.rgb * color);
    if (FogMode > 0)
    {
        objectColor = ApplyFog(viewPosition, objectColor);
    }
    return float4(objectColor, tex.a);
}

float4 ApplyPixelLighting(
    float4 ac, float4 ec, float4 dc, float4 vertexColor, float4 tex,
    float3 position, float4 viewPosition, float3 normal,
    bool frontFacing
)
{
    dc.rgb = LinearizeLegacyInput(dc.rgb);
    vertexColor.rgb = LinearizeLegacyInput(vertexColor.rgb);
    tex.rgb = LinearizeLegacyInput(tex.rgb);
    ac.rgb = LinearizeLegacyInput(ac.rgb);
    float3 ambientColor = LinearizeLegacyInput(AmbientColor);
    dc.rgb *= vertexColor.rgb;
    dc.a *= vertexColor.a;
    if (UseLighting <= 0)
        return dc * tex;
#ifdef SHADOWMAP
    if (ShadowDebugVisibility > 3.5)
    {
        float3 comparison = DirectionalShadowComparison(position);
        return float4(ToDisplayOutput(float4(comparison, 1.0)).rgb, tex.a);
    }
    if (ShadowDebugVisibility > 2.5)
    {
        float3 projectedSample = DirectionalShadowReceiverSample(position);
        return float4(ToDisplayOutput(float4(projectedSample, 1.0)).rgb, tex.a);
    }
    if (ShadowDebugVisibility > 1.5)
    {
        float3 coordinates = DirectionalShadowCoordinates(position);
        return float4(ToDisplayOutput(float4(coordinates, 1.0)).rgb, tex.a);
    }
    if (ShadowDebugVisibility > 0.5)
    {
        float visibility = DirectionalShadowVisibility(position);
        return float4(ToDisplayOutput(float4(visibility.xxx, tex.a)).rgb, tex.a);
    }
#endif
    float3 ambientTerm = float3(0.0, 0.0, 0.0);
    float3 diffuseTerm = float3(0.0, 0.0, 0.0);
    float3 n = frontFacing ? normalize(normal) : normalize(-normal);
    for (int i = 0; i < MAX_LIGHTS; i++)
    {
        if (i >= int(LightCount))
            break;
        float3 surfaceToLight;
        float attenuation;

        if (Lights[i].Type == 0)
        {
            surfaceToLight = normalize(-Lights[i].Direction);
            attenuation = 1.0;
        }
        else
        {
            surfaceToLight = normalize(Lights[i].Position - position);
            float distanceToLight = length(Lights[i].Position - position);
            float3 curve = Lights[i].Attenuation;
            attenuation = Lights[i].Type == 1.0
                ? 1.0 / (curve.x + curve.y * distanceToLight + curve.z * (distanceToLight * distanceToLight))
                : quadratic(distanceToLight / max(Lights[i].Range,1.), curve);
            if (Lights[i].Spotlight > 0)
            {
                float rho = dot(surfaceToLight, -Lights[i].Direction);
                float spotlightFactor = pow(clamp((rho - Lights[i].Phi) / (Lights[i].Theta - Lights[i].Phi),0.,1.), Lights[i].Falloff);
                attenuation *= spotlightFactor;
            }
        }
        float diffuseCoefficient = max(dot(n, surfaceToLight), 0.0);
        float3 diffuse = diffuseCoefficient * LinearizeLegacyInput(Lights[i].Diffuse);
#ifdef SHADOWMAP
        if (Lights[i].Shadow > 0.5 && ShadowDebugVisibility <= 0.5)
        {
            float shadowVisibility = DirectionalShadowVisibility(position);
            diffuse *= shadowVisibility;
        }
#endif
        diffuseTerm += attenuation * diffuse;
        ambientTerm += attenuation * LinearizeLegacyInput(Lights[i].Ambient);
    }
    float3 color = diffuseTerm + ac.rgb * (ambientColor + ambientTerm);
    if (LL_RENDER_COLOR_SPACE_PARAMETER_X < 0.5)
        color = clamp(color, 0.0f, 1.0f);
    float3 objectColor = (ec.rgb * tex.rgb) + (tex.rgb * dc.rgb * color);
    if (FogMode > 0)
    {
        objectColor = ApplyFog(viewPosition, objectColor);
    }
    return float4(objectColor, tex.a);
}
