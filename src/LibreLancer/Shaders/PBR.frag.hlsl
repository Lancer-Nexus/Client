#include "includes/NormalMap.hlsl"
#include "includes/Lighting.hlsl"
#include "includes/Modulate.hlsl"
#ifndef PBR_VIEW_VECTOR
#include "includes/Camera.hlsl"
#endif
#include "includes/OutputColor.hlsl"

[[vk::combinedImageSampler]] Texture2D<float4> DtTexture : register(t0, TEXTURE_SPACE);
[[vk::combinedImageSampler]] SamplerState DtSampler : register(s0, TEXTURE_SPACE);

[[vk::combinedImageSampler]] Texture2D<float4> EtTexture : register(t1, TEXTURE_SPACE);
[[vk::combinedImageSampler]] SamplerState EtSampler : register(s1, TEXTURE_SPACE);

[[vk::combinedImageSampler]] Texture2D<float4> NtTexture : register(t2, TEXTURE_SPACE);
[[vk::combinedImageSampler]] SamplerState NtSampler : register(s2, TEXTURE_SPACE);

[[vk::combinedImageSampler]] Texture2D<float4> MtTexture : register(t3, TEXTURE_SPACE);
[[vk::combinedImageSampler]] SamplerState MtSampler : register(s3, TEXTURE_SPACE);

[[vk::combinedImageSampler]] Texture2D<float4> RtTexture : register(t4, TEXTURE_SPACE);
[[vk::combinedImageSampler]] SamplerState RtSampler : register(s4, TEXTURE_SPACE);

[[vk::combinedImageSampler]] Texture2D<float4> BtTexture : register(t8, TEXTURE_SPACE);
[[vk::combinedImageSampler]] SamplerState BtSampler : register(s8, TEXTURE_SPACE);

[[vk::combinedImageSampler]] Texture2D<float4> B2Texture : register(t9, TEXTURE_SPACE);
[[vk::combinedImageSampler]] SamplerState B2Sampler : register(s9, TEXTURE_SPACE);

#ifdef ENVMAP
[[vk::combinedImageSampler]] TextureCube<float4> EnvTexture : register(t5, TEXTURE_SPACE);
[[vk::combinedImageSampler]] TextureCube<float4> EnvDiffuseTexture : register(t7, TEXTURE_SPACE);
[[vk::combinedImageSampler]] SamplerState EnvSampler : register(s5, TEXTURE_SPACE);
[[vk::combinedImageSampler]] SamplerState EnvDiffuseSampler : register(s7, TEXTURE_SPACE);
#endif

#define M_PI 3.141592653589793
#define c_MinRoughness 0.04

struct Input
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
    bool frontFacing: SV_IsFrontFace;
};

cbuffer PBRParameters : register(b3, UNIFORM_SPACE)
{
    float4 Dc;
    float4 Ec;
    float Oc;
    float Roughness;
    float Metallic;
    float NormalStrength;
    float EnvMipCount;
    float EnvMapStrength;
    float EnvPrefiltered;
    float EnvDiffuseEnabled;
    float FeatureFlags;
    float3 PBRPadding;
    float4 DetailMapParameters;
    float3 AmbientScale;
    float AmbientPadding;
    float4 TexCoordSelectors1;
    float4 TexCoordSelectors2;
    float2 FadeRange;
    float2 FadePadding;
};

bool HasFeature(uint feature)
{
    return (((uint)FeatureFlags) & feature) != 0;
}

float2 GetTexCoord(int index, Input input)
{
    float selector = index > 3
        ? TexCoordSelectors2[index - 4]
        : TexCoordSelectors1[index];
    return selector > 0 ? input.texCoord2 : input.texCoord1;
}

#ifdef NORMALMAP
float3 getNormal(Input input)
{
    float3 n = DecodeBc5Normal(NtTexture.Sample(NtSampler, GetTexCoord(2, input)).xy, NormalStrength);
    return TransformNormalMap(n, input.tbn);
}
#else
float3 getNormal(Input input)
{
    return normalize(input.normal);
}
#endif

#ifdef METALMAP
float getMetallic(Input input)
{
    return clamp(MtTexture.Sample(MtSampler, GetTexCoord(3, input)).r * Metallic, 0.0, 1.0);
}
#else
float getMetallic(Input input)
{
    return Metallic;
}
#endif

#ifdef ROUGHMAP
float getRoughness(Input input)
{
    return clamp(RtTexture.Sample(RtSampler, GetTexCoord(4, input)).r * Roughness, c_MinRoughness, 1.0);
}
#else
float getRoughness(Input input)
{
    return Roughness;
}
#endif

struct PBRInfo
{
    float NdotL;                  // cos angle between normal and light direction
    float NdotV;                  // cos angle between normal and view direction
    float NdotH;                  // cos angle between normal and half vector
    float LdotH;                  // cos angle between light direction and half vector
    float VdotH;                  // cos angle between view direction and half vector
    float perceptualRoughness;    // roughness value, as authored by the model creator (input to shader)
    float metalness;              // metallic value at the surface
    float3 reflectance0;            // full reflectance color (normal incidence angle)
    float3 reflectance90;           // reflectance color at grazing angle
    float alphaRoughness;         // roughness mapped to a more linear change in the roughness (proposed by [2])
    float3 diffuseColor;            // color contribution from diffuse lighting
    float3 specularColor;           // color contribution from specular lighting
};

// Basic Lambertian diffuse
// Implementation from Lambert's Photometria https://archive.org/details/lambertsphotome00lambgoog
// See also [1], Equation 1
float3 diffuseLambert(PBRInfo pbrInputs)
{
    return pbrInputs.diffuseColor / M_PI;
}

// The following equation models the Fresnel reflectance term of the spec equation (aka F())
// Implementation of fresnel from [4], Equation 15
float3 specularReflection(PBRInfo pbrInputs)
{
    return pbrInputs.reflectance0 + (pbrInputs.reflectance90 - pbrInputs.reflectance0) * pow(clamp(1.0 - pbrInputs.VdotH, 0.0, 1.0), 5.0);
}

// This calculates the specular geometric attenuation (aka G()),
// where rougher material will reflect less light back to the viewer.
// This implementation is based on [1] Equation 4, and we adopt their modifications to
// alphaRoughness as input as originally proposed in [2].
float geometricOcclusion(PBRInfo pbrInputs)
{
    float NdotL = pbrInputs.NdotL;
    float NdotV = pbrInputs.NdotV;
    float r = pbrInputs.alphaRoughness;

    float attenuationL = 2.0 * NdotL / (NdotL + sqrt(r * r + (1.0 - r * r) * (NdotL * NdotL)));
    float attenuationV = 2.0 * NdotV / (NdotV + sqrt(r * r + (1.0 - r * r) * (NdotV * NdotV)));
    return attenuationL * attenuationV;
}

// The following equation(s) model the distribution of microfacet normals across the area being drawn (aka D())
// Implementation from ""Average Irregularity Representation of a Roughened Surface for Ray Reflection"" by T. S. Trowbridge, and K. P. Reitz
// Follows the distribution function recommended in the SIGGRAPH 2013 course notes from EPIC Games [1], Equation 3.
float microfacetDistribution(PBRInfo pbrInputs)
{
    float roughnessSq = pbrInputs.alphaRoughness * pbrInputs.alphaRoughness;
    float f = (pbrInputs.NdotH * roughnessSq - pbrInputs.NdotH) * pbrInputs.NdotH + 1.0;
    return roughnessSq / (M_PI * f * f);
}

#ifdef ENVMAP
// Analytic approximation of the split-sum specular BRDF integral (Epic Games).
float2 IntegrateEnvironmentBrdfApprox(float NdotV, float roughness)
{
    const float4 c0 = float4(-1.0, -0.0275, -0.572, 0.022);
    const float4 c1 = float4(1.0, 0.0425, 1.04, -0.04);
    float4 r = roughness * c0 + c1;
    float a004 = min(r.x * r.x, exp2(-9.28 * NdotV)) * r.x + r.y;
    return float2(-1.04, 1.04) * a004 + r.zw;
}
#endif

float fquadratic(float x, float3 params)
{
    return x * x * params.x + x * params.y + params.z;
}

#ifdef DEPTH_ONLY
float4 main(Input input) : SV_Target0
{
    if (PBRPadding.x > 0.5)
    {
        float alpha = DtTexture.Sample(DtSampler, GetTexCoord(0, input)).a;
        if (alpha < 0.5)
            discard;
    }
    return 0;
}
#else
float4 main(Input input) : SV_Target0
{
    float3 n = getNormal(input);
#ifdef SHADOWMAP
#endif
    if (!input.frontFacing)
        n = -n;
    float metallic = saturate(getMetallic(input));
    float perceptualRoughness = clamp(getRoughness(input), c_MinRoughness, 1.0);
    float alphaRoughness = perceptualRoughness * perceptualRoughness;
    float3 ambientScale = SRGBToLinearOutput(float4(AmbientScale, 1.0)).rgb;

    float2 baseUv = GetTexCoord(0, input);
    if (HasFeature(4))
    {
        if (DetailMapParameters.y > 0.5) baseUv.x = 1.0 - baseUv.x;
        if (DetailMapParameters.z > 0.5) baseUv.y = 1.0 - baseUv.y;
    }
    float4 baseTexture = SRGBToLinearOutput(DtTexture.Sample(DtSampler, baseUv));
#ifdef SHADOWMAP
    if (ShadowDebugVisibility > 3.5)
    {
        float3 comparison = DirectionalShadowComparison(input.worldPosition);
        return float4(ToDisplayOutput(float4(comparison, 1.0)).rgb, baseTexture.a);
    }
    if (ShadowDebugVisibility > 2.5)
    {
        float3 projectedSample = DirectionalShadowReceiverSample(input.worldPosition);
        return float4(ToDisplayOutput(float4(projectedSample, 1.0)).rgb, baseTexture.a);
    }
    if (ShadowDebugVisibility > 1.5)
    {
        float3 coordinates = DirectionalShadowCoordinates(input.worldPosition);
        return float4(ToDisplayOutput(float4(coordinates, 1.0)).rgb, baseTexture.a);
    }
    if (ShadowDebugVisibility > 0.5)
    {
        float visibility = DirectionalShadowVisibility(input.worldPosition);
        return float4(ToDisplayOutput(float4(visibility.xxx, baseTexture.a)).rgb, baseTexture.a);
    }
#endif
    float4 illuminationTexture = baseTexture;
    float4 illuminationSample = 0;
    if (HasFeature(2))
    {
        float2 detailUv = GetTexCoord(5, input);
        float tileRate = 1.0;
        if (HasFeature(4))
        {
            if (DetailMapParameters.y > 0.5) detailUv.x = 1.0 - detailUv.x;
            if (DetailMapParameters.z > 0.5) detailUv.y = 1.0 - detailUv.y;
            tileRate = DetailMapParameters.x;
        }
        float4 detailSample = BtTexture.Sample(BtSampler, detailUv * tileRate);
        if (HasFeature(8))
        {
            if (baseTexture.a >= 0.99)
                detailSample = B2Texture.Sample(B2Sampler, detailUv * DetailMapParameters.w);
        }
        float3 detail = SRGBToLinearOutput(detailSample).rgb;
        float3 detailedBase = Mod2x(baseTexture.rgb, detail);
        baseTexture.rgb = HasFeature(64)
            ? lerp(baseTexture.rgb, detailedBase, baseTexture.a < 0.99 ? 1.0 : 0.0)
            : detailedBase;

        if (HasFeature(16))
        {
            float4 illuminationDetail = SRGBToLinearOutput(
                B2Texture.Sample(B2Sampler, detailUv * DetailMapParameters.w));
            illuminationSample = Mod2x(illuminationDetail, illuminationTexture);
        }
    }
    if (PBRPadding.x > 0.5 && baseTexture.a < 0.5)
        discard;
    float4 vertexColor = HasFeature(32)
        ? SRGBToLinearOutput(input.color)
        : float4(1.0, 1.0, 1.0, 1.0);
    float4 baseColor = baseTexture * SRGBToLinearOutput(Dc) * vertexColor;

    float3 f0 = 0.04;
    float3 diffuseColor = baseColor.rgb * ((float3)1.0 - f0);
    diffuseColor *= 1.0 - metallic;
    float3 specularColor = lerp(f0, baseColor.rgb, metallic);

    // Compute reflectance.
    float reflectance = max(max(specularColor.r, specularColor.g), specularColor.b);

    // For typical incident reflectance range (between 4% to 100%) set the grazing reflectance to 100% for typical fresnel effect.
    // For very low reflectance range on highly diffuse objects (below 4%), incrementally reduce grazing reflectance to 0%.
    float reflectance90 = clamp(reflectance * 25.0, 0.0, 1.0);
    float3 specularEnvironmentR0 = specularColor.rgb;
    float3 specularEnvironmentR90 = float3(1.0, 1.0, 1.0) * reflectance90;

    float3 color = 0;
#ifdef PBR_VIEW_VECTOR
    float3 v = normalize(input.cameraToSurface);
#else
    float3 v = normalize(CameraPosition - input.worldPosition);
#endif

    for(int i = 0; i < MAX_LIGHTS; i++)
    {
        if(i >= LightCount) break;
        float3 surfaceToLight;
        float attenuation;
        //LightsPos[i].w is the type of light
        //0: directional, 1: point, 2: pointattencurve
        if (Lights[i].Type == 0)
        {
            surfaceToLight = normalize(-Lights[i].Direction);
            attenuation = 1.0;
        }
        else
        {
            surfaceToLight = normalize(Lights[i].Position - input.worldPosition);
            float distanceToLight = length(Lights[i].Position - input.worldPosition);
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
        float3 l = surfaceToLight;
        float3 h = normalize(l+v);
        float NdotL = max(dot(n, l), 0.0);
        if (NdotL <= 0.0) continue;
#ifdef SHADOWMAP
        float shadowVisibility = (Lights[i].Shadow > 0.5 && ShadowDebugVisibility <= 0.5)
            ? DirectionalShadowVisibility(input.worldPosition)
            : 1.0;
#else
        float shadowVisibility = 1.0;
#endif
        float NdotV = clamp(abs(dot(n, v)), 0.001, 1.0);
        float NdotH = clamp(dot(n, h), 0.0, 1.0);
        float LdotH = clamp(dot(l, h), 0.0, 1.0);
        float VdotH = clamp(dot(v, h), 0.0, 1.0);
        PBRInfo pbrInputs;
        pbrInputs.NdotL = NdotL;
        pbrInputs.NdotV = NdotV;
        pbrInputs.NdotH = NdotH;
        pbrInputs.LdotH = LdotH;
        pbrInputs.VdotH = VdotH;
        pbrInputs.perceptualRoughness = perceptualRoughness;
        pbrInputs.metalness = metallic;
        pbrInputs.reflectance0 = specularEnvironmentR0;
        pbrInputs.reflectance90 = specularEnvironmentR90;
        pbrInputs.alphaRoughness = alphaRoughness;
        pbrInputs.diffuseColor = diffuseColor;
        pbrInputs.specularColor = specularColor;
        // Calculate the shading terms for the microfacet specular shading model
        float3 F = specularReflection(pbrInputs);
        float G = geometricOcclusion(pbrInputs);
        float D = microfacetDistribution(pbrInputs);

        // Calculation of analytical lighting contribution
        float3 diffuseContrib = (1.0 - F) * diffuseLambert(pbrInputs);
        float3 specContrib = F * G * D / (4.0 * NdotL * NdotV);
        float3 lightDiffuse = SRGBToLinearOutput(float4(Lights[i].Diffuse, 1.0)).rgb;
        float3 lightAmbient = SRGBToLinearOutput(float4(Lights[i].Ambient, 1.0)).rgb;
        color += NdotL * lightDiffuse * attenuation * shadowVisibility * specContrib;
        color += NdotL * lightDiffuse * attenuation * shadowVisibility * diffuseContrib;
        color += diffuseColor * lightAmbient * attenuation * ambientScale;
    }
#ifdef ENVMAP
    // Environment cubes are world-aligned; do not rotate their lookup with the camera.
    float3 reflection = reflect(-v, n);
    reflection.z = -reflection.z;
    float envMip = EnvPrefiltered > 0.5 ? perceptualRoughness * EnvMipCount : 0.0;
    float4 environmentSample = EnvTexture.SampleLevel(EnvSampler, reflection, envMip);
    float3 envColor = PBRPadding.y > 0.5
        ? environmentSample.rgb
        : SRGBToLinearOutput(environmentSample).rgb;
    float NdotV = saturate(abs(dot(n, v)));
    float3 envFresnel = specularColor + (1.0 - specularColor) * pow(1.0 - NdotV, 5.0);
    float2 envBrdf = IntegrateEnvironmentBrdfApprox(NdotV, perceptualRoughness);
    color += envColor * (specularColor * envBrdf.x + envBrdf.y) * EnvMapStrength;
    // Surface metadata can provide cosine-convolved irradiance (stored as E/pi).
    // Older catalogs retain the low-frequency final-mip fallback.
    if (HasFeature(1))
    {
        float4 diffuseEnvironmentSample = EnvDiffuseEnabled > 0.5
            ? EnvDiffuseTexture.SampleLevel(EnvDiffuseSampler, n, 0.0)
            : EnvTexture.SampleLevel(EnvSampler, n, EnvMipCount);
        float3 diffuseEnvironment = (EnvDiffuseEnabled > 0.5 ? PBRPadding.z : PBRPadding.y) > 0.5
            ? diffuseEnvironmentSample.rgb
            : SRGBToLinearOutput(diffuseEnvironmentSample).rgb;
        color += diffuseColor * diffuseEnvironment * (1.0 - envFresnel) * EnvMapStrength * ambientScale;
    }
#endif
    // PBR already evaluates its specular BRDF per pixel, so evaluate diffuse
    // and ambient light here as well instead of using legacy vertex-light sums.
    color += diffuseColor * SRGBToLinearOutput(float4(AmbientColor.xyz, 1.0)).rgb * ambientScale;

    #ifdef ET_ENABLED
    float3 emissiveColor = SRGBToLinearOutput(float4(Ec.rgb, 1.0)).rgb;
    float3 emissiveTexture = SRGBToLinearOutput(float4(
        EtTexture.Sample(EtSampler, GetTexCoord(1, input)).rgb, 1.0)).rgb;
    color += emissiveColor * emissiveTexture;
    #endif

    if (HasFeature(16))
        color = lerp(color, illuminationSample.rgb, illuminationSample.a);

    // Match the legacy material path: fog attenuates the fully lit and emissive
    // surface in linear scene space before HDR tone mapping or LDR encoding.
    if (FogMode > 0)
        color = ApplyFogLinear(input.viewPosition, color);

    float outputAlpha = HasFeature(8) || HasFeature(16) || HasFeature(128) ? 1.0 : baseColor.a;
    float fadeFactor = 1.0;
    if (FadeRange.y > FadeRange.x)
    {
        float dist = length(input.viewPosition.xyz);
        fadeFactor = saturate((FadeRange.y - dist) / (FadeRange.y - FadeRange.x));
    }
    return ToDisplayOutput(float4(color, outputAlpha * Oc * fadeFactor));
}
#endif
