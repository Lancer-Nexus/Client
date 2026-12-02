#if SMAA_INCLUDE_PS
#if defined(SMAA_EDGE_BINDINGS)
[[vk::combinedImageSampler]] SamplerState PointSamplerColor : register(s0, TEXTURE_SPACE);
#define SMAA_EDGES_SAMPLER PointSamplerColor
#define SMAA_AREA_SAMPLER PointSamplerColor
#define SMAA_SEARCH_SAMPLER PointSamplerColor
#define SMAA_COLOR_SAMPLER PointSamplerColor
#define SMAA_BLEND_SAMPLER PointSamplerColor
#elif defined(SMAA_WEIGHT_BINDINGS)
[[vk::combinedImageSampler]] SamplerState LinearSamplerEdges : register(s0, TEXTURE_SPACE);
[[vk::combinedImageSampler]] SamplerState LinearSamplerArea : register(s1, TEXTURE_SPACE);
[[vk::combinedImageSampler]] SamplerState LinearSamplerSearch : register(s2, TEXTURE_SPACE);
#define SMAA_EDGES_SAMPLER LinearSamplerEdges
#define SMAA_AREA_SAMPLER LinearSamplerArea
#define SMAA_SEARCH_SAMPLER LinearSamplerSearch
#define SMAA_COLOR_SAMPLER LinearSamplerEdges
#define SMAA_BLEND_SAMPLER LinearSamplerEdges
#elif defined(SMAA_NEIGHBORHOOD_BINDINGS)
[[vk::combinedImageSampler]] SamplerState LinearSamplerColor : register(s0, TEXTURE_SPACE);
[[vk::combinedImageSampler]] SamplerState LinearSamplerBlend : register(s1, TEXTURE_SPACE);
#define SMAA_EDGES_SAMPLER LinearSamplerColor
#define SMAA_AREA_SAMPLER LinearSamplerColor
#define SMAA_SEARCH_SAMPLER LinearSamplerColor
#define SMAA_COLOR_SAMPLER LinearSamplerColor
#define SMAA_BLEND_SAMPLER LinearSamplerBlend
#else
#error SMAA pixel shader must select a sampled-resource binding layout
#endif
#define LinearSampler SMAA_COLOR_SAMPLER
#define PointSampler SMAA_COLOR_SAMPLER
#else
// Shared SMAA helpers are type-checked by the vertex translation unit even though
// the pixel sampling functions are not reachable from its entrypoint.
SamplerState LinearSampler : register(s0, TEXTURE_SPACE);
SamplerState PointSampler : register(s1, TEXTURE_SPACE);
#define SMAA_EDGES_SAMPLER LinearSampler
#define SMAA_AREA_SAMPLER LinearSampler
#define SMAA_SEARCH_SAMPLER LinearSampler
#define SMAA_COLOR_SAMPLER LinearSampler
#define SMAA_BLEND_SAMPLER LinearSampler
#endif
#define SMAASampleLevelZeroEdges(tex, coord) tex.SampleLevel(SMAA_EDGES_SAMPLER, coord, 0)
#define SMAASampleLevelZeroArea(tex, coord) tex.SampleLevel(SMAA_AREA_SAMPLER, coord, 0)
#define SMAASampleLevelZeroSearch(tex, coord) tex.SampleLevel(SMAA_SEARCH_SAMPLER, coord, 0)
#define SMAASampleLevelZeroOffsetEdges(tex, coord, offset) tex.SampleLevel(SMAA_EDGES_SAMPLER, coord, 0, offset)
#define SMAASamplePointColor(tex, coord) tex.Sample(PointSampler, coord)
#define SMAASampleColor(tex, coord) tex.Sample(SMAA_COLOR_SAMPLER, coord)
#define SMAASampleBlend(tex, coord) tex.Sample(SMAA_BLEND_SAMPLER, coord)
cbuffer Parameters : register(b3, UNIFORM_SPACE)
{
    float4 RenderTargetMetrics;
}

#define SMAA_CUSTOM_SL
#define SMAA_RT_METRICS RenderTargetMetrics

// Interpret Librelancer feature flags as 2 bit number for preset
#if defined(SMAA_PRESET_B)
    #if defined(SMAA_PRESET_A)
        #define SMAA_PRESET_ULTRA
    #else
        #define SMAA_PRESET_HIGH
    #endif
#else
    #if defined(SMAA_PRESET_A)
        #define SMAA_PRESET_MEDIUM
    #else
        #define SMAA_PRESET_LOW
    #endif
#endif

#define SMAATexture2D(tex) Texture2D tex
#define SMAATexturePass2D(tex) tex
#define SMAASampleLevelZero(tex, coord) tex.SampleLevel(LinearSampler, coord, 0)
#define SMAASampleLevelZeroPoint(tex, coord) tex.SampleLevel(PointSampler, coord, 0)
#define SMAASampleLevelZeroOffset(tex, coord, offset) tex.SampleLevel(LinearSampler, coord, 0, offset)
#define SMAASample(tex, coord) tex.Sample(LinearSampler, coord)
#define SMAASamplePoint(tex, coord) tex.Sample(PointSampler, coord)
#define SMAASampleOffset(tex, coord, offset) tex.Sample(LinearSampler, coord, offset)
#define SMAA_FLATTEN [flatten]
#define SMAA_BRANCH [branch]
#define SMAATexture2DMS2(tex) Texture2DMS<float4, 2> tex
#define SMAALoad(tex, pos, sample) tex.Load(pos, sample)
#define SMAAGather(tex, coord) tex.Gather(LinearSampler, coord, 0)
#include "SMAA.hlsl"
