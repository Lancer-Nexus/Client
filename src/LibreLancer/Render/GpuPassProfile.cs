using System;
using LibreLancer.Graphics;

namespace LibreLancer.Render;

public readonly record struct GpuPassSample(string Name, double Milliseconds, long AgeFrames);

public readonly record struct RenderDrawCallCounts(
    int OpaqueObjects,
    int OpaqueAsteroids,
    int OpaqueNebulae,
    int Transparent,
    int TransparentObjects,
    int TransparentModelObjects,
    int TransparentAuxiliaryObjects,
    int TransparentBeams,
    int TransparentCharacters,
    int TransparentProjectiles,
    int TransparentParticleObjects,
    int TransparentSuns,
    int TransparentLightEquipment,
    int TransparentTractorBeams,
    int TransparentGateTunnels,
    int TransparentAsteroids,
    int TransparentNebulae,
    int TransparentEffects,
    int TransparentBillboards,
    int TransparentOther,
    int ProjectileEffectCullCandidates,
    int ProjectileEffectFiniteBounds,
    int ProjectileEffectCulled);

internal enum TransparentDrawCallGroup : byte
{
    Other,
    ModelObjects,
    AuxiliaryObjects,
    Characters,
    Projectiles,
    ParticleObjects,
    Suns,
    LightEquipment,
    TractorBeams,
    GateTunnels,
    Beams,
    Asteroids,
    Nebulae,
    Effects,
    Billboards
}

/// <summary>Latest asynchronous GPU pass timings for the current render context.</summary>
public static class GpuPassProfile
{
    private static readonly SystemRenderPass[] TimedPasses =
    [
        SystemRenderPass.FrameClear,
        SystemRenderPass.ShadowMap,
        SystemRenderPass.DepthPrepass,
        SystemRenderPass.Opaque,
        SystemRenderPass.StarsAndNebula,
        SystemRenderPass.Transparent,
        SystemRenderPass.SsaoDepthPrepass,
        SystemRenderPass.ParticleDepthPrepass
    ];
    private static readonly GpuPassSample?[] Samples =
        new GpuPassSample?[SystemRenderPasses.Count + SystemRenderPasses.SubpassCount];
    private static readonly long[] SampleFrames = new long[Samples.Length];
    private static RenderDrawCallCounts drawCallCounts;

    public static int Count => Samples.Length;
    internal static int QueryCount => TimedPasses.Length + SystemRenderPasses.SubpassCount;

    public static string GetName(int index) => index < SystemRenderPasses.Count
        ? SystemRenderPasses.Get(index).Name
        : SystemRenderPasses.GetSubpass(index - SystemRenderPasses.Count).Name;

    public static string GetColumnName(int index)
    {
        var name = GetName(index);
        var column = new System.Text.StringBuilder(name.Length);
        var previousUnderscore = false;
        foreach (var ch in name)
        {
            if (char.IsLetterOrDigit(ch))
            {
                column.Append(char.ToLowerInvariant(ch));
                previousUnderscore = false;
            }
            else if (!previousUnderscore && column.Length > 0)
            {
                column.Append('_');
                previousUnderscore = true;
            }
        }
        return column.ToString().TrimEnd('_');
    }

    internal static bool TryGetQueryResult(IGpuTimerQuery? query, out ulong nanoseconds, out long frameNumber)
    {
        if (query is null)
        {
            nanoseconds = 0;
            frameNumber = 0;
            return false;
        }
        return query.TryGetResult(out nanoseconds, out frameNumber);
    }

    public static GpuPassSample? GetSample(int index) => Samples[index];
    public static GpuPassSample? GetSample(SystemRenderPass pass) => Samples[(int)pass];
    public static GpuPassSample? GetSample(SystemRenderSubpass pass) =>
        Samples[SystemRenderPasses.Count + (int)pass];

    public static RenderDrawCallCounts CurrentDrawCallCounts => drawCallCounts;

    internal static void BeginDrawCallFrame() => drawCallCounts = default;

    internal static void RecordProjectileEffectCull(bool hasFiniteBounds, bool culled)
    {
        drawCallCounts = drawCallCounts with
        {
            ProjectileEffectCullCandidates = drawCallCounts.ProjectileEffectCullCandidates + 1,
            ProjectileEffectFiniteBounds = drawCallCounts.ProjectileEffectFiniteBounds +
                                           (hasFiniteBounds ? 1 : 0),
            ProjectileEffectCulled = drawCallCounts.ProjectileEffectCulled +
                                     (hasFiniteBounds && culled ? 1 : 0)
        };
    }

    internal static void SetOpaqueObjectDrawCalls(int count) =>
        drawCallCounts = drawCallCounts with { OpaqueObjects = count };

    internal static void SetOpaqueAsteroidDrawCalls(int count) =>
        drawCallCounts = drawCallCounts with { OpaqueAsteroids = count };

    internal static void SetOpaqueNebulaDrawCalls(int count) =>
        drawCallCounts = drawCallCounts with { OpaqueNebulae = count };

    internal static void SetTransparentDrawCalls(int count)
    {
        var attributed = drawCallCounts.TransparentObjects + drawCallCounts.TransparentAsteroids +
                        drawCallCounts.TransparentNebulae + drawCallCounts.TransparentEffects +
                        drawCallCounts.TransparentBillboards + drawCallCounts.TransparentOther;
        drawCallCounts = drawCallCounts with
        {
            Transparent = count,
            TransparentOther = drawCallCounts.TransparentOther + Math.Max(0, count - attributed)
        };
    }

    internal static void AddTransparentDrawCalls(TransparentDrawCallGroup group, int count)
    {
        if (count <= 0) return;
        drawCallCounts = group switch
        {
            TransparentDrawCallGroup.ModelObjects => drawCallCounts with
            {
                TransparentObjects = drawCallCounts.TransparentObjects + count,
                TransparentModelObjects = drawCallCounts.TransparentModelObjects + count
            },
            TransparentDrawCallGroup.AuxiliaryObjects => AddAuxiliaryObjectDrawCalls(
                drawCallCounts, count),
            TransparentDrawCallGroup.Characters => AddAuxiliaryObjectDrawCalls(
                drawCallCounts with
                { TransparentCharacters = drawCallCounts.TransparentCharacters + count }, count),
            TransparentDrawCallGroup.Projectiles => AddAuxiliaryObjectDrawCalls(
                drawCallCounts with
                { TransparentProjectiles = drawCallCounts.TransparentProjectiles + count }, count),
            TransparentDrawCallGroup.ParticleObjects => AddAuxiliaryObjectDrawCalls(
                drawCallCounts with
                { TransparentParticleObjects = drawCallCounts.TransparentParticleObjects + count }, count),
            TransparentDrawCallGroup.Suns => AddAuxiliaryObjectDrawCalls(
                drawCallCounts with
                { TransparentSuns = drawCallCounts.TransparentSuns + count }, count),
            TransparentDrawCallGroup.LightEquipment => AddAuxiliaryObjectDrawCalls(
                drawCallCounts with
                { TransparentLightEquipment = drawCallCounts.TransparentLightEquipment + count }, count),
            TransparentDrawCallGroup.TractorBeams => AddAuxiliaryObjectDrawCalls(
                drawCallCounts with
                { TransparentTractorBeams = drawCallCounts.TransparentTractorBeams + count }, count),
            TransparentDrawCallGroup.GateTunnels => AddAuxiliaryObjectDrawCalls(
                drawCallCounts with
                { TransparentGateTunnels = drawCallCounts.TransparentGateTunnels + count }, count),
            TransparentDrawCallGroup.Beams => drawCallCounts with
            {
                TransparentObjects = drawCallCounts.TransparentObjects + count,
                TransparentBeams = drawCallCounts.TransparentBeams + count
            },
            TransparentDrawCallGroup.Asteroids => drawCallCounts with
                { TransparentAsteroids = drawCallCounts.TransparentAsteroids + count },
            TransparentDrawCallGroup.Nebulae => drawCallCounts with
                { TransparentNebulae = drawCallCounts.TransparentNebulae + count },
            TransparentDrawCallGroup.Effects => drawCallCounts with
                { TransparentEffects = drawCallCounts.TransparentEffects + count },
            TransparentDrawCallGroup.Billboards => drawCallCounts with
                { TransparentBillboards = drawCallCounts.TransparentBillboards + count },
            _ => drawCallCounts with { TransparentOther = drawCallCounts.TransparentOther + count }
        };
    }

    private static RenderDrawCallCounts AddAuxiliaryObjectDrawCalls(
        RenderDrawCallCounts counts, int count) => counts with
    {
        TransparentObjects = counts.TransparentObjects + count,
        TransparentAuxiliaryObjects = counts.TransparentAuxiliaryObjects + count
    };

    internal static int GetQueryIndex(SystemRenderPass pass)
    {
        for (var i = 0; i < TimedPasses.Length; i++)
            if (TimedPasses[i] == pass)
                return i;
        return -1;
    }

    internal static int GetQueryIndex(SystemRenderSubpass pass) => TimedPasses.Length + (int)pass;

    internal static int GetProfileIndex(int queryIndex) => queryIndex < TimedPasses.Length
        ? (int)TimedPasses[queryIndex]
        : SystemRenderPasses.Count + queryIndex - TimedPasses.Length;

    internal static void SetSample(int index, double milliseconds, long sampleFrame, long currentFrame)
    {
        SampleFrames[index] = sampleFrame;
        Samples[index] = new GpuPassSample(GetName(index), milliseconds,
            Math.Max(0, currentFrame - sampleFrame));
        if (index >= SystemRenderPasses.Count)
            UpdateAntialiasAggregate(currentFrame);
    }

    private static void UpdateAntialiasAggregate(long currentFrame)
    {
        var aggregateIndex = (int)SystemRenderPass.AntialiasResolve;
        var smaaIndex = SystemRenderPasses.Count;
        var msaaIndex = smaaIndex + (int)SystemRenderSubpass.MsaaColorResolve;
        var msaaSample = Samples[msaaIndex];
        var smaaFrame = SampleFrames[smaaIndex];

        if (msaaSample is { } msaa && SampleFrames[msaaIndex] >= smaaFrame)
        {
            SampleFrames[aggregateIndex] = SampleFrames[msaaIndex];
            Samples[aggregateIndex] = msaa with
            {
                Name = SystemRenderPasses.Get(SystemRenderPass.AntialiasResolve).Name,
                AgeFrames = Math.Max(0, currentFrame - SampleFrames[msaaIndex])
            };
            return;
        }

        var smaaBlendIndex = smaaIndex + (int)SystemRenderSubpass.SmaaBlendWeights;
        var smaaNeighborhoodIndex = smaaIndex + (int)SystemRenderSubpass.SmaaNeighborhoodBlend;
        if (Samples[smaaIndex] is not { } edges ||
            Samples[smaaBlendIndex] is not { } weights ||
            Samples[smaaNeighborhoodIndex] is not { } neighborhood ||
            SampleFrames[smaaIndex] != SampleFrames[smaaBlendIndex] ||
            SampleFrames[smaaIndex] != SampleFrames[smaaNeighborhoodIndex])
            return;

        var frame = SampleFrames[smaaIndex];
        if (frame < SampleFrames[msaaIndex])
            return;
        SampleFrames[aggregateIndex] = frame;
        Samples[aggregateIndex] = new GpuPassSample(
            SystemRenderPasses.Get(SystemRenderPass.AntialiasResolve).Name,
            edges.Milliseconds + weights.Milliseconds + neighborhood.Milliseconds,
            Math.Max(0, currentFrame - frame));
    }

    internal static void UpdateAges(long currentFrame)
    {
        for (var i = 0; i < Samples.Length; i++)
        {
            if (Samples[i] is { } sample)
                Samples[i] = sample with { AgeFrames = Math.Max(0, currentFrame - SampleFrames[i]) };
        }
    }

    internal static void Clear()
    {
        Array.Clear(Samples);
        Array.Clear(SampleFrames);
    }
}
