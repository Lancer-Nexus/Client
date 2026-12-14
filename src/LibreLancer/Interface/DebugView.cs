// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Text;
using System.Text.Json;
using ImGuiNET;
using LibreLancer.ImUI;
using LibreLancer.Graphics;
using LibreLancer.Missions;
using LibreLancer.Render;
using LibreLancer.World;

namespace LibreLancer.Interface
{
    public class DebugView
    {
        private const int PerformanceSampleCount = 300;
        private readonly double[] frameWorkSamples = new double[PerformanceSampleCount];
        private readonly double[] frameUpdateSamples = new double[PerformanceSampleCount];
        private readonly double[] frameDrawEndSamples = new double[PerformanceSampleCount];
        private readonly double[] frameIntervalSamples = new double[PerformanceSampleCount];
        private readonly double[] gpuPassTimeSamples = new double[PerformanceSampleCount * GpuPassProfile.Count];
        private readonly long[] gpuPassAgeSamples = new long[PerformanceSampleCount * GpuPassProfile.Count];
        private readonly bool[] gpuPassSampleAvailable = new bool[PerformanceSampleCount * GpuPassProfile.Count];
        private readonly int[] frameWidthSamples = new int[PerformanceSampleCount];
        private readonly int[] frameHeightSamples = new int[PerformanceSampleCount];
        private readonly long[] droppedSimulationTickSamples = new long[PerformanceSampleCount];
        private readonly int[] transparentCommandSamples = new int[PerformanceSampleCount];
        private readonly int[] transparentMaterialSamples = new int[PerformanceSampleCount];
        private readonly int[] transparentFadeSamples = new int[PerformanceSampleCount];
        private readonly int[] transparentOverrideSamples = new int[PerformanceSampleCount];
        private readonly int[] transparentBillboardSamples = new int[PerformanceSampleCount];
        private readonly int[] vertexBufferDrawCallSamples = new int[PerformanceSampleCount];
        private readonly int[] opaqueObjectDrawCallSamples = new int[PerformanceSampleCount];
        private readonly int[] opaqueAsteroidDrawCallSamples = new int[PerformanceSampleCount];
        private readonly int[] opaqueNebulaDrawCallSamples = new int[PerformanceSampleCount];
        private readonly int[] transparentDrawCallSamples = new int[PerformanceSampleCount];
        private readonly int[] transparentModelDrawCallSamples = new int[PerformanceSampleCount];
        private readonly int[] transparentAuxiliaryDrawCallSamples = new int[PerformanceSampleCount];
        private readonly int[] transparentBeamDrawCallSamples = new int[PerformanceSampleCount];
        private readonly int[] transparentCharacterDrawCallSamples = new int[PerformanceSampleCount];
        private readonly int[] transparentProjectileDrawCallSamples = new int[PerformanceSampleCount];
        private readonly int[] projectileEffectCullCandidateSamples = new int[PerformanceSampleCount];
        private readonly int[] projectileEffectFiniteBoundSamples = new int[PerformanceSampleCount];
        private readonly int[] projectileEffectCulledSamples = new int[PerformanceSampleCount];
        private readonly int[] transparentParticleObjectDrawCallSamples = new int[PerformanceSampleCount];
        private readonly int[] transparentSunDrawCallSamples = new int[PerformanceSampleCount];
        private readonly int[] transparentLightEquipmentDrawCallSamples = new int[PerformanceSampleCount];
        private readonly int[] transparentTractorBeamDrawCallSamples = new int[PerformanceSampleCount];
        private readonly int[] transparentGateTunnelDrawCallSamples = new int[PerformanceSampleCount];
        private readonly int[][] transparentGroupDrawCallSamples =
        [
            new int[PerformanceSampleCount], new int[PerformanceSampleCount],
            new int[PerformanceSampleCount], new int[PerformanceSampleCount],
            new int[PerformanceSampleCount], new int[PerformanceSampleCount]
        ];
        private readonly long[] aaTargetMemorySamples = new long[PerformanceSampleCount];
        private readonly long[] bloomTargetMemorySamples = new long[PerformanceSampleCount];
        private readonly long[] toneMapOutputMemorySamples = new long[PerformanceSampleCount];
        private readonly bool[] renderMemorySampleAvailable = new bool[PerformanceSampleCount];
        private readonly string?[] rendererSamples = new string?[PerformanceSampleCount];
        private readonly double[] percentileSortBuffer = new double[PerformanceSampleCount];
        private int performanceSampleIndex;
        private int performanceSamplesRecorded;
        private double nextPerformancePercentileTime;
        private double[] frameWorkPercentiles = new double[3];
        private double[] frameUpdatePercentiles = new double[3];
        private double[] frameDrawEndPercentiles = new double[3];
        private double[] frameIntervalPercentiles = new double[3];
        private string? profileExportMessage;
        private string? profileOptionsSnapshot;
        private bool profileCaptureExported;
        private bool manualProfileCaptureStarted;
        private FreelancerGame game;
        private ImGuiHelper igrender;

        public DebugView(FreelancerGame game)
        {
            this.game = game;
            manualProfileCaptureStarted = !game.Config.Settings.RenderProfileCaptureManualStart;
            igrender = new ImGuiHelper(game, 1f)
            {
                SetCursor = false,
                HandleKeyboard = false
            };
        }

        public bool Enabled = false;
        public bool CaptureMouse = false;

        public bool TryStartManualProfileCapture(bool scenePaused)
        {
            var settings = game.Config.Settings;
            if (!settings.RenderProfileCapture || !settings.RenderProfileCaptureManualStart ||
                manualProfileCaptureStarted)
                return false;

            if (!scenePaused)
            {
                FLLog.Warning("Profile", "Pause the single-player scene with F1 before starting the armed frame capture.");
                return false;
            }

            manualProfileCaptureStarted = true;
            FLLog.Info("Profile", "Manual frame capture started with F9.");
            return true;
        }

        public void MissionWindow(MissionRuntime.TriggerInfo[]? triggers)
        {
            if (triggers == null)
            {
                return;
            }

            var fsize = ImGui.GetFrameHeightWithSpacing();

            ImGui.SetNextWindowSize(new Vector2(600, 500), ImGuiCond.FirstUseEver);
            ImGui.Begin("Triggers");
            int i = 0;
            foreach (var t in triggers)
            {
                float height = fsize * 3 + (t.Conditions.Count * fsize) + (t.Actions.Count * fsize);
                ImGui.BeginChild($"{t.Name};{i++}", new Vector2(-1, height), ImGuiChildFlags.Borders);
                ImGui.PushFont(ImGuiHelper.SystemMonospace, 0);
                ImGui.Text(t.Name);
                ImGui.PopFont();
                ImGui.Text("Conditions");
                ImGui.Separator();
                for(int j = 0; j < t.Conditions.Count; j++)
                {
                    if(t.Satisfied[j])
                        ImGui.TextColored(Color4.Green, t.Conditions[j]);
                    else
                        ImGui.Text(t.Conditions[j]);
                }

                ImGui.Separator();
                ImGui.Text("Actions");
                ImGui.Separator();
                foreach (var a in t.Actions)
                    ImGui.Text(a);
                ImGui.EndChild();
            }
            
            ImGui.End();
        }

        private ObjectRenderer? lastHighlight = null;
        private bool lastAmbient;
        private bool lastDynamic;

        public void ObjectsWindow(IReadOnlyCollection<GameObject> objects)
        {
            ImGui.SetNextWindowSize(new Vector2(300, 500), ImGuiCond.FirstUseEver);
            ImGui.Begin("Objects");
            ObjectRenderer? toHighlight = null;
            var objectIndex = 0;
            foreach (var obj in objects)
            {
                ImGui.PushID(objectIndex++);
                ImGui.Selectable(obj.ToString());
                if (ImGui.IsItemHovered() && obj.RenderComponent != null)
                {
                    toHighlight = obj.RenderComponent;
                }
                ImGui.PopID();
            }

            if (toHighlight != lastHighlight)
            {
                if (lastHighlight != null)
                {
                    lastHighlight.LitAmbient = lastAmbient;
                    lastHighlight.LitDynamic = lastDynamic;
                }

                if (toHighlight != null)
                {
                    lastAmbient = toHighlight.LitAmbient;
                    lastDynamic = toHighlight.LitDynamic;
                    toHighlight.LitAmbient = false;
                    toHighlight.LitDynamic = false;
                }

                lastHighlight = toHighlight;
            }

            ImGui.End();
        }

        public void Draw(double elapsed, Action? debugWindow = null, Action? otherWindows = null)
        {
            var settings = game.Config.Settings;
            var captureProfile = settings.RenderProfileCapture &&
                                 (!settings.RenderProfileCaptureManualStart || manualProfileCaptureStarted);
            if ((captureProfile || (Enabled && !settings.RenderProfileCapture)) && profileOptionsSnapshot is null)
                profileOptionsSnapshot = JsonSerializer.Serialize(new
                {
                    antialias = settings.Antialias,
                    anisotropy = settings.Anisotropy,
                    bloom = settings.RenderBloom,
                    bloomKernelPairs = settings.BloomKernelPairs,
                    bloomRadius = settings.BloomRadius,
                    bloomResolutionScale = settings.BloomResolutionScale,
                    bloomStrength = settings.BloomStrength,
                    bloomThreshold = settings.BloomThreshold,
                    depthPrepass = settings.RenderDepthPrepass,
                    diffuseIbl = settings.PbrDiffuseIblEnabled,
                    dynamicLightBudget = settings.DynamicLightBudget,
                    dynamicLighting = settings.DynamicLighting,
                    generatedTangents = settings.SurfaceGeneratedTangentsEnabled,
                    hdr = settings.RenderHdr,
                    hdrExposure = settings.HdrExposure,
                    jumpGateEffects = settings.RenderJumpGateEffects,
                    legacyEnvironmentMaps = settings.RenderLegacyEnvironmentMaps,
                    lodMultiplier = settings.LodMultiplier,
                    nebulae = settings.RenderNebulae,
                    normalMaps = settings.SurfaceNormalMapsEnabled,
                    particleEffects = settings.RenderParticleEffects,
                    perPixelLighting = settings.PerPixelLighting,
                    pbrEnvironmentMaps = settings.PbrEnvironmentMapsEnabled,
                    projectileBeams = settings.RenderProjectileBeams,
                    shadows = settings.RenderShadows,
                    shadowBias = settings.RenderShadowBias,
                    shadowSource = settings.RenderShadowSource,
                    ssao = settings.RenderSsao,
                    softParticleDistance = settings.SoftParticleDistance,
                    softParticles = settings.RenderSoftParticles,
                    ssaoBias = settings.SsaoBias,
                    ssaoRadius = settings.SsaoRadius,
                    ssaoStrength = settings.SsaoStrength,
                    starsphere = settings.RenderStarsphere,
                    sunAmbient = settings.RenderSunAmbient,
                    sunAmbientStrength = settings.RenderSunAmbientStrength,
                    sunLensGlow = settings.RenderSunLensGlow,
                    sunLensFlare = settings.RenderSunLensFlare,
                    surfaceMapsProfile = settings.SurfaceProfile.ToString(),
                    surfacePbrMaps = settings.SurfacePbrMapsEnabled,
                    transientEffectLightBudget = settings.TransientEffectLightBudget,
                    transientEffectLights = settings.RenderTransientEffectLights,
                    vSync = settings.VSync,
                    weaponMuzzleLights = settings.RenderWeaponMuzzleLights
                });
            if (Enabled || captureProfile)
            {
                if (captureProfile || !settings.RenderProfileCapture)
                {
                    frameWorkSamples[performanceSampleIndex] = game.FrameWorkTime;
                    frameUpdateSamples[performanceSampleIndex] = game.FrameUpdateTime;
                    frameDrawEndSamples[performanceSampleIndex] = game.FrameDrawEndTime;
                    frameIntervalSamples[performanceSampleIndex] = game.FrameInterval;
                    frameWidthSamples[performanceSampleIndex] = game.Width;
                    frameHeightSamples[performanceSampleIndex] = game.Height;
                    droppedSimulationTickSamples[performanceSampleIndex] = game.DroppedSimulationTicks;
                    var transparentCommands = game.Commands.GetTransparentCommandCounts();
                    transparentCommandSamples[performanceSampleIndex] = transparentCommands.Total;
                    transparentMaterialSamples[performanceSampleIndex] = transparentCommands.Materials;
                    transparentFadeSamples[performanceSampleIndex] = transparentCommands.Fades;
                    transparentOverrideSamples[performanceSampleIndex] = transparentCommands.Overrides;
                    transparentBillboardSamples[performanceSampleIndex] = transparentCommands.Billboards;
                    vertexBufferDrawCallSamples[performanceSampleIndex] = VertexBuffer.TotalDrawcalls;
                    var drawCalls = GpuPassProfile.CurrentDrawCallCounts;
                    opaqueObjectDrawCallSamples[performanceSampleIndex] = drawCalls.OpaqueObjects;
                    opaqueAsteroidDrawCallSamples[performanceSampleIndex] = drawCalls.OpaqueAsteroids;
                    opaqueNebulaDrawCallSamples[performanceSampleIndex] = drawCalls.OpaqueNebulae;
                    transparentDrawCallSamples[performanceSampleIndex] = drawCalls.Transparent;
                    transparentModelDrawCallSamples[performanceSampleIndex] = drawCalls.TransparentModelObjects;
                    transparentAuxiliaryDrawCallSamples[performanceSampleIndex] = drawCalls.TransparentAuxiliaryObjects;
                    transparentBeamDrawCallSamples[performanceSampleIndex] = drawCalls.TransparentBeams;
                    transparentCharacterDrawCallSamples[performanceSampleIndex] = drawCalls.TransparentCharacters;
                    transparentProjectileDrawCallSamples[performanceSampleIndex] = drawCalls.TransparentProjectiles;
                    projectileEffectCullCandidateSamples[performanceSampleIndex] = drawCalls.ProjectileEffectCullCandidates;
                    projectileEffectFiniteBoundSamples[performanceSampleIndex] = drawCalls.ProjectileEffectFiniteBounds;
                    projectileEffectCulledSamples[performanceSampleIndex] = drawCalls.ProjectileEffectCulled;
                    transparentParticleObjectDrawCallSamples[performanceSampleIndex] = drawCalls.TransparentParticleObjects;
                    transparentSunDrawCallSamples[performanceSampleIndex] = drawCalls.TransparentSuns;
                    transparentLightEquipmentDrawCallSamples[performanceSampleIndex] = drawCalls.TransparentLightEquipment;
                    transparentTractorBeamDrawCallSamples[performanceSampleIndex] = drawCalls.TransparentTractorBeams;
                    transparentGateTunnelDrawCallSamples[performanceSampleIndex] = drawCalls.TransparentGateTunnels;
                    transparentGroupDrawCallSamples[0][performanceSampleIndex] = drawCalls.TransparentObjects;
                    transparentGroupDrawCallSamples[1][performanceSampleIndex] = drawCalls.TransparentAsteroids;
                    transparentGroupDrawCallSamples[2][performanceSampleIndex] = drawCalls.TransparentNebulae;
                    transparentGroupDrawCallSamples[3][performanceSampleIndex] = drawCalls.TransparentEffects;
                    transparentGroupDrawCallSamples[4][performanceSampleIndex] = drawCalls.TransparentBillboards;
                    transparentGroupDrawCallSamples[5][performanceSampleIndex] = drawCalls.TransparentOther;
                    rendererSamples[performanceSampleIndex] = game.Renderer;
                    renderMemorySampleAvailable[performanceSampleIndex] = false;
                    var gpuSampleOffset = performanceSampleIndex * GpuPassProfile.Count;
                    for (var i = 0; i < GpuPassProfile.Count; i++)
                    {
                        var gpuSample = GpuPassProfile.GetSample(i);
                        var sampleIndex = gpuSampleOffset + i;
                        gpuPassSampleAvailable[sampleIndex] = gpuSample.HasValue;
                        if (gpuSample is { } value)
                        {
                            gpuPassTimeSamples[sampleIndex] = value.Milliseconds;
                            gpuPassAgeSamples[sampleIndex] = value.AgeFrames;
                        }
                    }
                    performanceSampleIndex = (performanceSampleIndex + 1) % PerformanceSampleCount;
                    performanceSamplesRecorded = Math.Min(performanceSamplesRecorded + 1, PerformanceSampleCount);
                    if (performanceSamplesRecorded > 0 && game.TotalTime >= nextPerformancePercentileTime)
                    {
                        UpdatePercentiles(frameWorkSamples, performanceSamplesRecorded, frameWorkPercentiles);
                        UpdatePercentiles(frameUpdateSamples, performanceSamplesRecorded, frameUpdatePercentiles);
                        UpdatePercentiles(frameDrawEndSamples, performanceSamplesRecorded, frameDrawEndPercentiles);
                        UpdatePercentiles(frameIntervalSamples, performanceSamplesRecorded, frameIntervalPercentiles);
                        nextPerformancePercentileTime = game.TotalTime + 0.25;
                    }
                }

                if (captureProfile && !profileCaptureExported &&
                    performanceSamplesRecorded == PerformanceSampleCount)
                {
                    try
                    {
                        profileExportMessage = ExportFrameProfile();
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                    {
                        FLLog.Error("Profile", $"Frame profile export failed: {e.Message}");
                    }
                    profileCaptureExported = true;
                }

                if (!Enabled)
                {
                    return;
                }

                igrender.NewFrame(elapsed);
                ImGui.PushFont(ImGuiHelper.Roboto, 0);
                var displaySize = ImGui.GetIO().DisplaySize;
                ImGui.SetNextWindowPos(new Vector2(Math.Max(8, displaySize.X - 620), 8), ImGuiCond.Appearing);
                ImGui.Begin("Debug");
                ImGui.Text($"FPS: {game.RenderFrequency:F2}");
                var resources = game.ResourceManager;
                var surfaceStats = resources.SurfaceGpuTextures?.Stats;
                ImGui.Text($"Tracked texture estimates: {resources.EstimatedTextureMemory / (1024.0 * 1024.0):F1} MiB");
                ImGui.Text($"Surface maps GPU: {((surfaceStats?.ResidentBytes ?? 0) / (1024.0 * 1024.0)):F1} MiB resident, {((surfaceStats?.RetiringBytes ?? 0) / (1024.0 * 1024.0)):F1} MiB retiring");
                ImGui.Text($"Generated tangent buffers: {resources.GeneratedTangentGpuBytes / (1024.0 * 1024.0):F1} MiB");
                if (performanceSamplesRecorded > 0)
                {
                    ImGui.Text($"Update + draw ms p50/p95/p99 (n={performanceSamplesRecorded}/{PerformanceSampleCount}): {frameWorkPercentiles[0] * 1000:F2} / {frameWorkPercentiles[1] * 1000:F2} / {frameWorkPercentiles[2] * 1000:F2}");
                    ImGui.Text($"Update ms p50/p95/p99: {frameUpdatePercentiles[0] * 1000:F2} / {frameUpdatePercentiles[1] * 1000:F2} / {frameUpdatePercentiles[2] * 1000:F2}");
                    ImGui.Text($"Draw + EndFrame ms p50/p95/p99: {frameDrawEndPercentiles[0] * 1000:F2} / {frameDrawEndPercentiles[1] * 1000:F2} / {frameDrawEndPercentiles[2] * 1000:F2}");
                    ImGui.Text($"Frame interval ms p50/p95/p99: {frameIntervalPercentiles[0] * 1000:F2} / {frameIntervalPercentiles[1] * 1000:F2} / {frameIntervalPercentiles[2] * 1000:F2}");
                }
                if (!game.RenderContext.SupportsGpuTimerQueries)
                {
                    ImGui.Text("GPU pass timings: not supported by this renderer");
                }
                else if (game.RenderContext.GpuTimingEnabled)
                {
                    ImGui.Separator();
                    ImGui.Text("GPU pass ms (asynchronous samples):");
                    for (var i = 0; i < GpuPassProfile.Count; i++)
                    {
                        var sample = GpuPassProfile.GetSample(i);
                        ImGui.Text(sample is { } value
                            ? $"{value.Name}: {value.Milliseconds:F3} ms ({value.AgeFrames} frames old)"
                            : $"{GpuPassProfile.GetName(i)}: waiting for GPU");
                    }
                }
                ImGui.BeginDisabled(performanceSamplesRecorded == 0);
                if (ImGui.Button("Export recent frame profile (CSV)"))
                {
                    try
                    {
                        profileExportMessage = ExportFrameProfile();
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                    {
                        profileExportMessage = $"Frame profile export failed: {e.Message}";
                    }
                }
                ImGui.EndDisabled();
                if (!string.IsNullOrEmpty(profileExportMessage))
                    ImGui.TextWrapped(profileExportMessage);
                debugWindow?.Invoke();
                CaptureMouse = ImGui.IsWindowHovered();
                ImGui.End();
                otherWindows?.Invoke();
                ImGui.PopFont();
                igrender.Render(game.RenderContext);
            }
            else
            {
                CaptureMouse = false;
            }
        }

        private void UpdatePercentiles(double[] samples, int count, double[] output)
        {
            Array.Copy(samples, percentileSortBuffer, count);
            Array.Sort(percentileSortBuffer, 0, count);
            output[0] = percentileSortBuffer[PercentileIndex(count, 0.50)];
            output[1] = percentileSortBuffer[PercentileIndex(count, 0.95)];
            output[2] = percentileSortBuffer[PercentileIndex(count, 0.99)];
        }

        private static int PercentileIndex(int count, double percentile) =>
            (int)Math.Ceiling((count - 1) * percentile);

        public void CaptureRenderMemoryEstimate(long aaTargetBytes, long bloomTargetBytes, long toneMapOutputBytes)
        {
            if (performanceSamplesRecorded == 0)
                return;

            var sampleIndex = (performanceSampleIndex - 1 + PerformanceSampleCount) % PerformanceSampleCount;
            aaTargetMemorySamples[sampleIndex] = aaTargetBytes;
            bloomTargetMemorySamples[sampleIndex] = bloomTargetBytes;
            toneMapOutputMemorySamples[sampleIndex] = toneMapOutputBytes;
            renderMemorySampleAvailable[sampleIndex] = true;
        }

        private string ExportFrameProfile()
        {
            var directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "LancerNexus",
                "profiles");
            Directory.CreateDirectory(directory);
            var timestamp = DateTimeOffset.UtcNow.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
            var filename = $"frame-profile-{timestamp}.csv";
            var path = Path.Combine(directory, filename);
            var csv = new StringBuilder();
            csv.Append("frame,renderer,width,height,update_draw_ms,update_ms,draw_endframe_ms,frame_interval_ms,fps,render_options_initial_json");
            for (var pass = 0; pass < GpuPassProfile.Count; pass++)
            {
                var columnName = GpuPassProfile.GetColumnName(pass);
                csv.Append(",gpu_").Append(columnName).Append("_ms,gpu_")
                    .Append(columnName).Append("_age_frames");
            }
            csv.Append(",aa_target_estimated_bytes,bloom_targets_estimated_bytes,tonemap_output_target_estimated_bytes,dropped_simulation_ticks_total,transparent_command_count,transparent_material_commands,transparent_fade_commands,transparent_override_commands,transparent_billboard_commands,vertex_buffer_draw_calls,opaque_object_draw_calls,opaque_asteroid_draw_calls,opaque_nebula_draw_calls,transparent_draw_calls,transparent_object_draw_calls,transparent_model_draw_calls,transparent_auxiliary_object_draw_calls,transparent_character_draw_calls,transparent_projectile_draw_calls,projectile_effect_cull_candidates,projectile_effect_finite_bounds,projectile_effect_culled,transparent_particle_object_draw_calls,transparent_sun_draw_calls,transparent_light_equipment_draw_calls,transparent_tractor_beam_draw_calls,transparent_gate_tunnel_draw_calls,transparent_beam_draw_calls,transparent_asteroid_draw_calls,transparent_nebula_draw_calls,transparent_effect_draw_calls,transparent_billboard_draw_calls,transparent_other_draw_calls");
            csv.AppendLine();
            var start = (performanceSampleIndex - performanceSamplesRecorded + PerformanceSampleCount) % PerformanceSampleCount;
            for (var i = 0; i < performanceSamplesRecorded; i++)
            {
                var index = (start + i) % PerformanceSampleCount;
                var workMs = frameWorkSamples[index] * 1000;
                var updateMs = frameUpdateSamples[index] * 1000;
                var drawEndMs = frameDrawEndSamples[index] * 1000;
                var intervalMs = frameIntervalSamples[index] * 1000;
                var fps = frameIntervalSamples[index] > 0 ? 1 / frameIntervalSamples[index] : 0;
                csv.Append(i.ToString(CultureInfo.InvariantCulture)).Append(',');
                AppendCsvField(csv, rendererSamples[index] ?? "unknown");
                csv.Append(',')
                    .Append(frameWidthSamples[index].ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(frameHeightSamples[index].ToString(CultureInfo.InvariantCulture)).Append(',')
                    .Append(workMs.ToString("F4", CultureInfo.InvariantCulture)).Append(',')
                    .Append(updateMs.ToString("F4", CultureInfo.InvariantCulture)).Append(',')
                    .Append(drawEndMs.ToString("F4", CultureInfo.InvariantCulture)).Append(',')
                    .Append(intervalMs.ToString("F4", CultureInfo.InvariantCulture)).Append(',')
                    .Append(fps.ToString("F2", CultureInfo.InvariantCulture)).Append(",");
                AppendCsvField(csv, profileOptionsSnapshot ?? "{}");
                var gpuSampleOffset = index * GpuPassProfile.Count;
                for (var pass = 0; pass < GpuPassProfile.Count; pass++)
                {
                    var sampleIndex = gpuSampleOffset + pass;
                    csv.Append(',');
                    if (gpuPassSampleAvailable[sampleIndex])
                    {
                        csv.Append(gpuPassTimeSamples[sampleIndex].ToString("F4", CultureInfo.InvariantCulture))
                            .Append(',')
                            .Append(gpuPassAgeSamples[sampleIndex].ToString(CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        csv.Append(',');
                    }
                }
                csv.Append(',');
                if (renderMemorySampleAvailable[index])
                {
                    csv.Append(aaTargetMemorySamples[index].ToString(CultureInfo.InvariantCulture)).Append(',')
                        .Append(bloomTargetMemorySamples[index].ToString(CultureInfo.InvariantCulture)).Append(',')
                        .Append(toneMapOutputMemorySamples[index].ToString(CultureInfo.InvariantCulture));
                }
                else
                {
                    csv.Append(',').Append(',');
                }
                csv.Append(',').Append(droppedSimulationTickSamples[index].ToString(CultureInfo.InvariantCulture))
                    .Append(',').Append(transparentCommandSamples[index].ToString(CultureInfo.InvariantCulture))
                    .Append(',').Append(transparentMaterialSamples[index].ToString(CultureInfo.InvariantCulture))
                    .Append(',').Append(transparentFadeSamples[index].ToString(CultureInfo.InvariantCulture))
                    .Append(',').Append(transparentOverrideSamples[index].ToString(CultureInfo.InvariantCulture))
                    .Append(',').Append(transparentBillboardSamples[index].ToString(CultureInfo.InvariantCulture))
                    .Append(',').Append(vertexBufferDrawCallSamples[index].ToString(CultureInfo.InvariantCulture))
                    .Append(',').Append(opaqueObjectDrawCallSamples[index].ToString(CultureInfo.InvariantCulture))
                    .Append(',').Append(opaqueAsteroidDrawCallSamples[index].ToString(CultureInfo.InvariantCulture))
                    .Append(',').Append(opaqueNebulaDrawCallSamples[index].ToString(CultureInfo.InvariantCulture))
                    .Append(',').Append(transparentDrawCallSamples[index].ToString(CultureInfo.InvariantCulture))
                    .Append(',').Append(transparentGroupDrawCallSamples[0][index].ToString(CultureInfo.InvariantCulture))
                    .Append(',').Append(transparentModelDrawCallSamples[index].ToString(CultureInfo.InvariantCulture))
                    .Append(',').Append(transparentAuxiliaryDrawCallSamples[index].ToString(CultureInfo.InvariantCulture))
                    .Append(',').Append(transparentCharacterDrawCallSamples[index].ToString(CultureInfo.InvariantCulture))
                    .Append(',').Append(transparentProjectileDrawCallSamples[index].ToString(CultureInfo.InvariantCulture))
                    .Append(',').Append(projectileEffectCullCandidateSamples[index].ToString(CultureInfo.InvariantCulture))
                    .Append(',').Append(projectileEffectFiniteBoundSamples[index].ToString(CultureInfo.InvariantCulture))
                    .Append(',').Append(projectileEffectCulledSamples[index].ToString(CultureInfo.InvariantCulture))
                    .Append(',').Append(transparentParticleObjectDrawCallSamples[index].ToString(CultureInfo.InvariantCulture))
                    .Append(',').Append(transparentSunDrawCallSamples[index].ToString(CultureInfo.InvariantCulture))
                    .Append(',').Append(transparentLightEquipmentDrawCallSamples[index].ToString(CultureInfo.InvariantCulture))
                    .Append(',').Append(transparentTractorBeamDrawCallSamples[index].ToString(CultureInfo.InvariantCulture))
                    .Append(',').Append(transparentGateTunnelDrawCallSamples[index].ToString(CultureInfo.InvariantCulture))
                    .Append(',').Append(transparentBeamDrawCallSamples[index].ToString(CultureInfo.InvariantCulture));
                for (var group = 1; group < transparentGroupDrawCallSamples.Length; group++)
                    csv.Append(',').Append(transparentGroupDrawCallSamples[group][index].ToString(CultureInfo.InvariantCulture));
                csv.AppendLine();
            }
            SDLIOStream.WriteAllText(path, csv.ToString());
            if (!Enabled)
                FLLog.Info("Profile", $"Saved {performanceSamplesRecorded} frames: {path}");
            return $"Saved {performanceSamplesRecorded} frames: {path}";
        }

        private static void AppendCsvField(StringBuilder csv, string value)
        {
            csv.Append('"').Append(value.Replace("\"", "\"\"", StringComparison.Ordinal)).Append('"');
        }
    }
}
