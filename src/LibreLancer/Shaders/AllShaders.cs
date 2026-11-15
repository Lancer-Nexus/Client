using System;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using LibreLancer.Graphics;

namespace LibreLancer.Shaders;

public static class AllShaders
{
    private static bool iscompiled = false;
    private static RenderContext? compiledContext;

    public static ShaderBundle AsteroidBand = null!;
    public static ShaderBundle Atmosphere = null!;
    public static ShaderBundle Basic_PositionColor = null!;
    public static ShaderBundle Basic_FVF = null!;
    public static ShaderBundle Basic_PositionTexture = null!;
    public static ShaderBundle Basic_Skinned = null!;
    public static ShaderBundle Billboard = null!;
    public static ShaderBundle DetailMap2Dm1Msk2PassMaterial = null!;
    public static ShaderBundle DetailMapMaterial = null!;
    public static ShaderBundle DetailMapMaterial_Skinned = null!;
    public static ShaderBundle IllumDetailMapMaterial = null!;
    public static ShaderBundle Masked2DetailMapMaterial = null!;
    public static ShaderBundle Navmap = null!;
    public static ShaderBundle NebulaExtPuff = null!;
    public static ShaderBundle NebulaInterior = null!;
    public static ShaderBundle NebulaMaterial = null!;
    public static ShaderBundle Nomad = null!;
    public static ShaderBundle Particle = null!;
    public static ShaderBundle ParticleBeam = null!;
    public static ShaderBundle PBR = null!;
    public static ShaderBundle PBR_Skinned = null!;
    public static ShaderBundle PhysicsDebug = null!;
    public static ShaderBundle Projectile = null!;
    public static ShaderBundle Sprite = null!;
    public static ShaderBundle SunRadial = null!;
    public static ShaderBundle SunSpine = null!;
    public static ShaderBundle ZoneVolume = null!;

    // ReSharper disable NullCoalescingConditionIsAlwaysNotNullAccordingToAPIContract

    public static void CompileBillboard(RenderContext context)
    {
        EnsureContext(context);
        Billboard ??= Compile(context, "Billboard");
    }

    public static void CompilePhysicsDebug(RenderContext context)
    {
        EnsureContext(context);
        PhysicsDebug ??= Compile(context, "PhysicsDebug");
    }

    private static void EnsureContext(RenderContext context)
    {
        if (ReferenceEquals(compiledContext, context))
            return;

        // Shader objects belong to the RenderContext that created them. The old
        // context owns their GPU disposal; only release the static bundle cache.
        AsteroidBand = null!;
        Atmosphere = null!;
        Basic_PositionColor = null!;
        Basic_FVF = null!;
        Basic_PositionTexture = null!;
        Basic_Skinned = null!;
        Billboard = null!;
        DetailMap2Dm1Msk2PassMaterial = null!;
        DetailMapMaterial = null!;
        DetailMapMaterial_Skinned = null!;
        IllumDetailMapMaterial = null!;
        Masked2DetailMapMaterial = null!;
        Navmap = null!;
        NebulaExtPuff = null!;
        NebulaInterior = null!;
        NebulaMaterial = null!;
        Nomad = null!;
        Particle = null!;
        ParticleBeam = null!;
        PBR = null!;
        PBR_Skinned = null!;
        PhysicsDebug = null!;
        Projectile = null!;
        Sprite = null!;
        SunRadial = null!;
        SunSpine = null!;
        ZoneVolume = null!;
        iscompiled = false;
        compiledContext = context;
    }

    public static void Compile(RenderContext context)
    {
        EnsureContext(context);
        if (iscompiled)
        {
            return;
        }

        iscompiled = true;

        FLLog.Debug("Shaders", "Compiling Game shaders");

        var compileStartedAt = Stopwatch.GetTimestamp();
        var before = Shader.TotalShaders;

        try
        {
            AsteroidBand ??= Compile(context, "AsteroidBand");
            Atmosphere ??= Compile(context, "Atmosphere");
            Basic_PositionColor ??= Compile(context, "Basic_PositionColor");
            Basic_FVF ??= Compile(context, "Basic_FVF");
            Basic_PositionTexture ??= Compile(context, "Basic_PositionTexture");
            Basic_Skinned ??= Compile(context, "Basic_Skinned");
            Billboard ??= Compile(context, "Billboard");
            DetailMap2Dm1Msk2PassMaterial ??= Compile(context, "DetailMap2Dm1Msk2PassMaterial");
            DetailMapMaterial ??= Compile(context, "DetailMapMaterial");
            DetailMapMaterial_Skinned ??= Compile(context, "DetailMapMaterial_Skinned");
            IllumDetailMapMaterial ??= Compile(context, "IllumDetailMapMaterial");
            Masked2DetailMapMaterial ??= Compile(context, "Masked2DetailMapMaterial");
            Navmap ??= Compile(context, "Navmap");
            NebulaExtPuff ??= Compile(context, "NebulaExtPuff");
            NebulaInterior ??= Compile(context, "NebulaInterior");
            NebulaMaterial ??= Compile(context, "NebulaMaterial");
            Nomad ??= Compile(context, "Nomad");
            Particle ??= Compile(context, "Particle");
            ParticleBeam ??= Compile(context, "ParticleBeam");
            PBR ??= Compile(context, "PBR");
            PBR_Skinned ??= Compile(context, "PBR_Skinned");
            PhysicsDebug ??= Compile(context, "PhysicsDebug");
            Projectile ??= Compile(context, "Projectile");
            Sprite ??= Compile(context, "Sprite");
            SunRadial ??= Compile(context, "SunRadial");
            SunSpine ??= Compile(context, "SunSpine");
            ZoneVolume ??= Compile(context, "ZoneVolume");
        }
        catch
        {
            iscompiled = false;
            throw;
        }
        // ReSharper restore NullCoalescingConditionIsAlwaysNotNullAccordingToAPIContract

        var compileCount = Shader.TotalShaders - before;

        FLLog.Debug("Shaders", $"Compiled {compileCount} shaders across built-in bundles in {Stopwatch.GetElapsedTime(compileStartedAt).TotalMilliseconds:F2} ms.");

        FLLog.Debug("Shaders", "Compile complete");
    }

    private static ShaderBundle Compile(RenderContext context, string name)
    {
        FLLog.Debug("Shaders", $"Compiling {name}");
        var compileStartedAt = Stopwatch.GetTimestamp();
        try
        {
            var bundle = ShaderBundle.FromResource<FreelancerGame>(context, $"{name}.bin");
            FLLog.Debug("Shaders", $"Compiled {name} in {Stopwatch.GetElapsedTime(compileStartedAt).TotalMilliseconds:F2} ms.");
            return bundle;
        }
        catch (Exception exception)
        {
            throw new InvalidOperationException($"Failed to compile built-in shader bundle '{name}'.", exception);
        }
    }
}
