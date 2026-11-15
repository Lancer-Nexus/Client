// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Text.Json;
using System.Threading.Tasks;
using LibreLancer.Data.GameData;
using LibreLancer.Data.GameData.World;
using LibreLancer.Data.Schema;
using LibreLancer.Fx;
using LibreLancer.Graphics;
using LibreLancer.Render.Cameras;
using LibreLancer.Render.Materials;
using LibreLancer.Resources;
using LibreLancer.Thn;
using LibreLancer.World;

namespace LibreLancer.Render
{
    // Responsible for rendering the GameWorld.
    public class SystemRenderer : IDisposable
    {
        public ICamera Camera
        {
            get { return camera; }
            set { camera = value; }
        }

        private ICamera camera;

        public Color4 NullColor = Color4.Black;
        public Color4? BackgroundOverride;

        public GameWorld World { get; set; } = null!;
        public List<AsteroidFieldRenderer>? AsteroidFields { get; private set; }
        public List<NebulaRenderer> Nebulae { get; private set; }

        private StarSystem starSystem = null!;
        public StarSystem StarSystem => starSystem;

        // Editor Options
        public bool DrawNebulae = true;
        public bool DrawStarsphere = true;

        // Global Renderer Options
        public bool AllowPerPixelLighting = true;
        public bool ExtraLights = false; // See comments in Draw() before enabling

        public RigidModel[] StarSphereModels;
        public Matrix4x4[] StarSphereWorlds = null!;
        public Lighting[] StarSphereLightings = null!;
        public LineRenderer DebugRenderer;
        public Action? OpaqueHook;
        public Action? PhysicsHook;
        public PolylineRender Polyline;
        public SystemLighting SystemLighting = new();
        public ParticleEffectPool FxPool;
        public BeamsBuffer Beams;
        public QuadBuffer QuadBuffer;
        public DfmDrawMode DfmMode = DfmDrawMode.Normal;
        public RenderContext RenderContext => rstate;
        private RenderContext rstate;
        private Game game;
        private Texture2D dot;

        public int ZoneVersion = 0;
        public IRendererSettings Settings;
        private Billboards billboards;
        private ResourceManager resman;
        private IGpuTimerQuery?[]? gpuPassQueries;
        private readonly SystemRenderPassExecution activeFramePasses = new();
        private readonly SystemRenderPassGraph framePassGraph = new();
        private readonly SystemRenderSubpassExecution activeFrameSubpasses = new();
        private readonly Action frameSetupCallback;
        private readonly Action frameClearCallback;
        private readonly Action frameClearDrawCallback;
        private readonly Action sampleableDepthPassCallback;
        private readonly Action depthPrepassCallback;
        private readonly Action depthOnlyDrawCallback;
        private readonly Action opaquePassCallback;
        private readonly Action opaqueDrawCallback;
        private readonly Action transparentPassCallback;
        private readonly Action transparentDrawCallback;
        private readonly Action starsAndNebulaPassCallback;
        private readonly Action starsAndNebulaDrawCallback;
        private readonly Action depthStateCallback;
        private readonly Action shadowMapCallback;
        private readonly Action shadowDepthDrawCallback;
        private readonly Action opaqueHookCallback;
        private readonly Action physicsHookCallback;
        private readonly Action debugOverlayCallback;
        private bool frameShadowMapReady;
        private RenderTarget? frameClearTarget;
        private NebulaRenderer? frameClearNebula;
        private bool frameClearTransitioned;
        private RenderTarget? frameSceneTarget;
        private RenderTarget2D? frameSampleableDepthTarget;
        private NebulaRenderer? frameDepthNebula;
        private SystemRenderPass frameDepthPass;
        private int frameRenderWidth;
        private int frameRenderHeight;
        private bool frameSoftParticlesActive;
        private bool thnDefaultZActive;
        private bool aaViewportPushed;
        private bool aaScissorPushed;
        private AntialiasTarget? frameAntialiasTarget;
        private RenderTarget? frameRestoreTarget;
        private bool disposed;
        private bool subpassResourcesInitialized;
        private long nextGpuProfileFrame;
        private long currentGpuProfileFrame;
        private const int ShadowMapResolution = 1024;
        private const int ShadowCascadeCount = 2;
        private const float ShadowNearDistance = 5000f;
        private const float ShadowMaxDistance = 50000f;
        private const float ShadowDepthPadding = 2048f;
        private readonly DirectionalShadowCamera shadowCamera = new();
        private readonly DirectionalShadowCamera shadowFarCamera = new();
        private readonly RendererTargetResources rendererTargetResources;
        private SystemRenderResourceTargetSet? shadowTargets
        {
            get => rendererTargetResources.Get<SystemRenderResourceTargetSet>(nameof(shadowTargets));
            set => rendererTargetResources.Set(nameof(shadowTargets), value);
        }
        private RenderTarget2D? shadowTarget =>
            shadowTargets?.GetTarget(SystemRenderResourceId.ShadowDepth);
        private bool shadowTargetAllocationFailed;
        public string ShadowMapStatus { get; private set; } = "disabled";
        private bool shadowCasterDiagnosticsLogged;
        private bool shadowDepthCaptureScheduled;
        public bool TransientEffectLightsEnabled => Settings.RenderTransientEffectLights;
        public int FrameEffectLightCandidates { get; private set; }
        public int FrameEffectLightsAccepted { get; private set; }
        public int FrameEffectLightsRejectedByPriority { get; private set; }
        public int FrameEffectLightsRejectedByBudget { get; private set; }
        public float LastEffectLightDistance { get; private set; }
        public float LastEffectLightRange { get; private set; }
        public float LastEffectLightPriority { get; private set; }

        public Game Game
        {
            get { return game; }
        }

        public Billboards Billboards
        {
            get { return billboards; }
        }

        public ResourceManager ResourceManager
        {
            get { return resman; }
        }

        internal int FrameRenderWidth => frameRenderWidth;
        internal int FrameRenderHeight => frameRenderHeight;

        public SystemRenderer(ICamera camera, GameResourceManager resources, Game game)
        {
            this.game = game;
            frameSetupCallback = SetupFramePass;
            frameClearCallback = ClearFramePass;
            frameClearDrawCallback = ClearFrameAttachments;
            sampleableDepthPassCallback = DrawSampleableDepthPass;
            depthPrepassCallback = DrawDepthPrepass;
            depthOnlyDrawCallback = DrawDepthOnly;
            opaquePassCallback = DrawOpaquePass;
            opaqueDrawCallback = DrawOpaqueContent;
            transparentPassCallback = DrawTransparentPass;
            transparentDrawCallback = DrawTransparentContent;
            starsAndNebulaPassCallback = DrawStarsAndNebulaPass;
            starsAndNebulaDrawCallback = DrawStarsAndNebulaContent;
            depthStateCallback = SetDepthStatePass;
            shadowMapCallback = DrawShadowMapPass;
            shadowDepthDrawCallback = DrawShadowDepthContent;
            opaqueHookCallback = InvokeOpaqueHookPass;
            physicsHookCallback = InvokePhysicsHookPass;
            debugOverlayCallback = DrawDebugOverlayPass;
            Settings = game.GetService<IRendererSettings>()!;
            DrawNebulae = Settings.RenderNebulae;
            DrawStarsphere = Settings.RenderStarsphere;
            SystemLighting.DynamicLightsEnabled = Settings.DynamicLighting;
            billboards = game.GetService<Billboards>()!;
            Commands = game.GetService<CommandBuffer>()!;
            this.camera = camera;
            AsteroidFields = [];
            Nebulae = [];
            StarSphereModels = [];
            rstate = resources.RenderWindow.RenderContext;
            rendererTargetResources = new RendererTargetResources(rstate.CompletePendingGpuWork);
            resman = resources;
            Polyline = new PolylineRender(rstate, Commands);
            QuadBuffer = new QuadBuffer(rstate);
            dot = (Texture2D) resources.FindTexture(ResourceManager.WhiteTextureName)!;
            DebugRenderer = new LineRenderer(rstate);
            FxPool = new ParticleEffectPool(resources.RenderWindow.RenderContext, Commands);
            FxPool.Debug = DebugRenderer;
            Beams = new BeamsBuffer(resources, rstate);
        }

        public void LoadZones(IList<AsteroidField>? asteroids, IList<Nebula>? nebulae)
        {
            if (AsteroidFields != null)
            {
                foreach (var f in AsteroidFields) f.Dispose();
            }

            AsteroidFields = [];
            Nebulae = [];

            if (asteroids != null)
            {
                foreach (var field in asteroids)
                    AsteroidFields.Add(new AsteroidFieldRenderer(field, this));
            }

            if (nebulae != null)
            {
                foreach (var n in nebulae)
                    Nebulae.Add(new NebulaRenderer(n, Game, this));
            }
        }

        public void LoadStarspheres(StarSystem system)
        {
            starSystem = system;

            List<RigidModel> starSphereRenderData = [];
            AddModel(system.StarsBasic);
            AddModel(system.StarsComplex);
            AddModel(system.StarsNebula);

            StarSphereModels = starSphereRenderData.ToArray();
            return;

            void AddModel(ResolvedModel? mdl)
            {
                if (mdl?.LoadFile(resman)?.Drawable is not IRigidModelFile loaded)
                {
                    return;
                }

                starSphereRenderData.Add(loaded.CreateRigidModel(true, resman));
            }
        }

        public void LoadLights(StarSystem system)
        {
            SystemLighting = new SystemLighting
            {
                Ambient = new Color4(system.AmbientColor, 1)
            };

            foreach (var lt in system.LightSources)
            {
                var light = new DynamicLight()
                {
					SourceNickname = lt.Nickname,
                    Light = lt.Light,
                    BaseColor = lt.Light.Color,
                    ColorCurve = lt.ColorCurve,
                    ColorCurvePeriod = lt.ColorCurvePeriod
                };
                SystemLighting.Lights.Add(light);
                SystemLighting.SunAmbientLights.Add(light);
            }
        }

        public void LoadSystem(StarSystem system)
        {
            shadowCasterDiagnosticsLogged = false;
            LoadLights(system);
            LoadStarspheres(system);
            LoadZones(system.AsteroidFields, system.Nebulae);
        }

        public void Update(double elapsed)
        {
            elapsed = double.IsFinite(elapsed) ? Math.Max(0, elapsed) : 0;

            foreach (var dynamicLight in SystemLighting.Lights)
                dynamicLight.UpdateColorCurve(game.TotalTime);

            foreach (var model in StarSphereModels)
            {
                model.Update(game.TotalTime);
            }

            foreach (var field in AsteroidFields!)
            {
                field.Update(camera);
            }

            foreach (var nebula in Nebulae)
            {
                nebula.Update(elapsed);
            }

            for (var i = tempFx.Count - 1; i >= 0; i--)
            {
                tempFx[i].Render.Update(elapsed, new(tempFx[i].Position, Quaternion.Identity));

                if (tempFx[i].Render.Finished)
                {
                    tempFx.RemoveAt(i);
                }
            }

            var effectAgeDelta = double.IsFinite(elapsed) && elapsed > 0
                ? (float)Math.Min(elapsed, float.MaxValue)
                : 0f;
            for (var i = transientEffectLights.Count - 1; i >= 0; i--)
            {
                var effectLight = transientEffectLights[i];
                effectLight.Age = Math.Min(float.MaxValue, effectLight.Age + effectAgeDelta);
                if (effectLight.Animation.IsPlaybackComplete(effectLight.Age, effectLight.TimeScale))
                    transientEffectLights.RemoveAt(i);
            }
            EnforceTransientEffectLightBudget();
        }

        public readonly record struct DebugLine(Vector3 Start, Vector3 End, Color4 Color);

        private Vector3[] debugPoints = [];
        private DebugLine[] debugLines = [];

        public void UseDebugPoints(List<Vector3> list)
        {
            this.debugPoints = list.ToArray();
            list.Clear();
        }

        public void UseDebugLines(List<DebugLine> list)
        {
            debugLines = list.ToArray();
            list.Clear();
        }

        public NebulaRenderer? ObjectInNebula(Vector3 position)
        {
            for (var i = 0; i < Nebulae.Count; i++)
            {
                var n = Nebulae[i];

                if (n.Nebula.Zone?.ContainsPoint(position) ?? false)
                {
                    return n;
                }
            }

            return null;
        }

        private NebulaRenderer? CheckNebulae()
        {
            if (!DrawNebulae)
            {
                return null;
            }

            for (var i = 0; i < Nebulae.Count; i++)
            {
                var n = Nebulae[i];

                if (n.Nebula.Zone!.ContainsPoint(camera.Position))
                {
                    return n;
                }
            }

            return null;
        }

        private AntialiasTarget? msaa
        {
            get => rendererTargetResources.Get<AntialiasTarget>(nameof(msaa));
            set => rendererTargetResources.Set(nameof(msaa), value);
        }

        internal string CaptureColorPipelineSummary() =>
            $"hdrRequested={Settings.RenderHdr}; hdrActive={msaa?.HdrOutputEnabled == true}; " +
            $"hdrExposure={msaa?.HdrExposure ?? Settings.HdrExposure}; " +
            $"bloomRequested={Settings.RenderBloom}; bloomActive={msaa?.BloomEnabled == true}; " +
            $"ssaoRequested={Settings.RenderSsao}; ssaoActive={msaa?.SsaoEnabled == true}; aa={Settings.SelectedAA}";
        public long EstimatedAAMemoryBytes => msaa?.EstimatedMemoryBytes ?? 0;
        public long EstimatedBloomPassMemoryBytes => msaa?.EstimatedBloomPassMemoryBytes ?? 0;
        public long EstimatedToneMapOutputMemoryBytes => msaa?.EstimatedToneMapOutputMemoryBytes ?? 0;
        private int _mwidth = -1, _mheight = -1;
        private AntialiasMode _mAaMode = (AntialiasMode)(-1);
        private bool _mHdrRequested;
        private bool _mSsaoRequested;
        private bool _mSoftParticlesRequested;
        private bool hdrAllocationFailed;
        private bool ssaoAllocationFailed;
        private bool softParticleDepthAllocationFailed;
        private SystemRenderResourceTargetSet? softParticleDepthTargets
        {
            get => rendererTargetResources.Get<SystemRenderResourceTargetSet>(nameof(softParticleDepthTargets));
            set => rendererTargetResources.Set(nameof(softParticleDepthTargets), value);
        }
        private RenderTarget2D? softParticleDepthTarget =>
            softParticleDepthTargets?.GetTarget(SystemRenderResourceId.SampleableSceneDepth);
        public CommandBuffer Commands;
        private int _twidth = -1, _theight = -1;
        private int _dwidth = -1, _dheight = -1;

        public List<ObjectRenderer> objects = new(250);
        private readonly List<ModelRenderer> shadowCasters = new(250);

        public void AddObject(ObjectRenderer render)
        {
            objects.Add(render);
        }

        public void AddShadowCaster(ModelRenderer render)
        {
            shadowCasters.Add(render);
        }

        private record TemporaryFx(ParticleEffectRenderer Render, Vector3 Position);

        private List<TemporaryFx> tempFx = [];
        private const int MaxTransientEffectLights = 128;
        private sealed class TransientEffectLight(LightAnim animation, Vector3 position, float radius,
            float timeScale, float rangeScale)
        {
            public readonly LightAnim Animation = animation;
            public readonly Vector3 Position = position;
            public readonly float Radius = radius;
            // Retained until retail semantics distinguish this from lgt_radius.
            public readonly float RangeScale = float.IsFinite(rangeScale) ? rangeScale : 0f;
            public readonly float TimeScale = float.IsFinite(timeScale) && timeScale > 0 ? timeScale : 1f;
            public readonly DynamicLight Light = new();
            public float Age;
        }

        private readonly List<TransientEffectLight> transientEffectLights = [];
		public int ActiveTransientEffectLightCount => transientEffectLights.Count;

        private RenderLight CreateTransientEffectRenderLight(TransientEffectLight effectLight)
        {
            var sample = effectLight.Animation.Sample(effectLight.Age, effectLight.TimeScale);
            return new RenderLight
            {
                Kind = LightKind.PointAttenCurve,
                Position = effectLight.Position,
                Attenuation = new Vector3(0, -1, 1),
                Color = new Color3f(sample.Color) * sample.Intensity,
                Range = effectLight.Radius
            };
        }

        private float GetTransientEffectLightPriority(TransientEffectLight effectLight)
        {
            var light = CreateTransientEffectRenderLight(effectLight);
            return RenderHelpers.CalculateFrameLightPriority(light, camera.Position);
        }

        private int GetTransientEffectLightBudget() =>
            Math.Clamp(Settings.TransientEffectLightBudget, 0, MaxTransientEffectLights);

        private void EnforceTransientEffectLightBudget()
        {
            var budget = GetTransientEffectLightBudget();
            while (transientEffectLights.Count > budget)
            {
                var lowestIndex = 0;
                var lowestPriority = GetTransientEffectLightPriority(transientEffectLights[0]);
                for (var i = 1; i < transientEffectLights.Count; i++)
                {
                    var priority = GetTransientEffectLightPriority(transientEffectLights[i]);
                    if (priority < lowestPriority)
                    {
                        lowestIndex = i;
                        lowestPriority = priority;
                    }
                }
                transientEffectLights.RemoveAt(lowestIndex);
            }
        }

        public void SpawnTempFx(ParticleEffect? fx, Vector3 position,
            LightAnim? lightAnimation = null, float lightRadius = 0, float lightTimeScale = 1f,
            float lightRangeScale = 0f)
        {
            if (fx != null)
            {
                var ren = new ParticleEffectRenderer(fx)
                {
                    SParam = 0,
                    Active = true,
                    SimulateWhenCulled = true
                };

                tempFx.Add(new TemporaryFx(ren, position));
            }
            if (lightAnimation is not { Duration: > 0 } || !float.IsFinite(lightRadius) || lightRadius <= 0)
                return;

            EnforceTransientEffectLightBudget();
            var budget = GetTransientEffectLightBudget();
            if (budget == 0)
                return;

            var newLight = new TransientEffectLight(lightAnimation, position, lightRadius, lightTimeScale, lightRangeScale);
            if (transientEffectLights.Count < budget)
            {
                transientEffectLights.Add(newLight);
                return;
            }

            var lowestIndex = -1;
            var lowestPriority = float.PositiveInfinity;
            for (var i = 0; i < transientEffectLights.Count; i++)
            {
                var priority = GetTransientEffectLightPriority(transientEffectLights[i]);
                if (priority < lowestPriority)
                {
                    lowestIndex = i;
                    lowestPriority = priority;
                }
            }

            var newPriority = GetTransientEffectLightPriority(newLight);
            if (lowestIndex >= 0 && newPriority > lowestPriority)
                transientEffectLights[lowestIndex] = newLight;
        }

        public bool ZOverride = false; // Stop Thn Camera from changing Z

        public unsafe void Draw(int renderWidth, int renderHeight)
        {
            if (renderWidth == 0 || renderHeight == 0)
                // Don't render on Width/Height = 0
            {
                return;
            }

            frameRenderWidth = renderWidth;
            frameRenderHeight = renderHeight;

            GpuPassProfile.BeginDrawCallFrame();
            currentGpuProfileFrame = nextGpuProfileFrame++;
            UpdateGpuPassProfile(currentGpuProfileFrame);

            RenderTarget? restoreTarget = rstate.RenderTarget;
            bool restoreDepthEnabled = rstate.DepthEnabled;
            bool restoreDepthWrite = rstate.DepthWrite;
            DepthFunction restoreDepthFunction = rstate.DepthFunction;
            Vector2 restoreDepthRange = rstate.DepthRange;
            bool restoreColorWrite = rstate.ColorWrite;
            Color4 restoreClearColor = rstate.ClearColor;
            aaViewportPushed = false;
            aaScissorPushed = false;
            frameRestoreTarget = restoreTarget;
            thnDefaultZActive = false;
            RenderMaterial.ShadowLight = null;
            RenderMaterial.ShadowDepthTexture = null;
            RenderMaterial.ParticleSceneDepthTexture = null;

            try
            {
                bool hdrRequested = Settings.RenderHdr;
                bool ssaoRequested = Settings.RenderSsao;
                bool softParticlesRequested = Settings.RenderSoftParticles && Settings.RenderParticleEffects;
                if (_mwidth != renderWidth || _mheight != renderHeight ||
                    _mAaMode != Settings.SelectedAA || _mHdrRequested != hdrRequested || _mSsaoRequested != ssaoRequested ||
                    _mSoftParticlesRequested != softParticlesRequested)
                {
                    _mwidth = renderWidth;
                    _mheight = renderHeight;
                    _mAaMode = Settings.SelectedAA;
                    _mHdrRequested = hdrRequested;
                    _mSsaoRequested = ssaoRequested;
                    _mSoftParticlesRequested = softParticlesRequested;
                    hdrAllocationFailed = false;
                    ssaoAllocationFailed = false;
                    softParticleDepthAllocationFailed = false;
                }
                bool ssaoActive = ssaoRequested && !ssaoAllocationFailed;
                bool softParticlesActive = softParticlesRequested && !softParticleDepthAllocationFailed;
                var retainedSoftParticleDepth = softParticleDepthTarget;
                if (retainedSoftParticleDepth != null &&
                    (!softParticlesActive || ssaoActive ||
                     retainedSoftParticleDepth.Width != renderWidth ||
                     retainedSoftParticleDepth.Height != renderHeight))
                {
                    // Release a standalone full-frame depth target before allocating its
                    // resized replacement or the SSAO target that will supersede it.
                    softParticleDepthTargets = null;
                }
                bool offscreenRequested = Settings.SelectedAA != AntialiasMode.None || hdrRequested || ssaoActive;

                bool hdrTargetRequested = hdrRequested && !hdrAllocationFailed;
                if (offscreenRequested && (msaa == null || msaa.Width != renderWidth ||
                    msaa.Height != renderHeight || msaa.Mode != Settings.SelectedAA ||
                    msaa.HdrOutputEnabled != hdrTargetRequested || msaa.SsaoEnabled != ssaoActive))
                {
                    // Release the old framebuffer set before allocating its replacement.
                    // On resize or option changes, holding both full-resolution sets at
                    // once can exceed the GPU budget even when either set fits alone.
                    msaa = null;
                    var allocation = AntialiasTargetFallback.Create(
                        rstate, renderWidth, renderHeight, Settings.SelectedAA,
                        hdrTargetRequested, ssaoActive,
                        static (context, width, height, mode, hdr, ssao) =>
                            new AntialiasTarget(context, width, height, mode, hdr, ssao),
                        (message, exception) => FLLog.Warning("Graphics", $"{message} {exception.Message}"));
                    msaa = allocation.Target;
                    hdrAllocationFailed |= allocation.HdrAllocationFailed;
                    ssaoAllocationFailed |= allocation.SsaoAllocationFailed;
                    if (msaa != null)
                        msaa.GpuSubpassMarker = MarkGpuSubpass;
                }
                else if (!offscreenRequested && msaa != null)
                {
                    msaa = null;
                }

                if (!softParticlesActive || msaa?.SsaoDepthTarget != null)
                {
                    softParticleDepthTargets = null;
                }
                if (softParticlesActive && msaa?.SsaoDepthTarget == null &&
                    (softParticleDepthTarget == null || softParticleDepthTarget.Width != renderWidth ||
                     softParticleDepthTarget.Height != renderHeight))
                {
                    try
                    {
                        var depthGraph = new SystemRenderPassGraph();
                        depthGraph.AddPass(SystemRenderPass.ParticleDepthPrepass, static () => { });
                        var allocationPlan = SystemRenderResourceAllocationPlan.Create(
                            depthGraph.AnalyzeResourceLifetimes(), includeConditional: true);
                        var extents = new SystemRenderResourceExtentContext(
                            renderWidth, renderHeight, renderWidth, renderHeight,
                            ShadowMapResolution, ShadowCascadeCount);
                        softParticleDepthTargets = SystemRenderResourceTargetSet.Create(
                            rstate, allocationPlan, extents);
                    }
                    catch (Exception ex) when (ex is RenderResourceAllocationException or
                                                   InvalidOperationException or NotSupportedException)
                    {
                        softParticleDepthAllocationFailed = true;
                        softParticlesActive = false;
                        softParticleDepthTargets = null;
                        FLLog.Warning("Graphics", $"Soft particle depth target is unavailable; using legacy particle edges. {ex.Message}");
                    }
                }

                if (msaa != null)
                {
                    if (ssaoActive && Matrix4x4.Invert(camera.Projection, out var inverseProjection))
                    {
                        msaa.SsaoInverseProjection = inverseProjection;
                        msaa.SsaoProjectionY = MathF.Abs(camera.Projection.M22);
                    }
                    msaa.SsaoRadius = Settings.SsaoRadius;
                    msaa.SsaoStrength = Settings.SsaoStrength;
                    msaa.SsaoBias = Settings.SsaoBias;
                    msaa.BloomEnabled = hdrRequested && Settings.RenderBloom;
                    msaa.HdrExposure = Settings.HdrExposure;
                    msaa.BloomThreshold = Settings.BloomThreshold;
                    msaa.BloomStrength = Settings.BloomStrength;
                    msaa.BloomRadius = Settings.BloomRadius;
                    msaa.BloomResolutionScale = Settings.BloomResolutionScale;
                    msaa.BloomKernelPairs = Settings.BloomKernelPairs;
                    rstate.PushViewport(new Rectangle(0, 0, renderWidth, renderHeight));
                    aaViewportPushed = true;
                    aaScissorPushed = rstate.PushScissor(new Rectangle(0, 0, renderWidth, renderHeight), false);
                    rstate.RenderTarget = msaa;
                }

                // All scene phases must keep writing into the same scene target.
                // With AA this is the offscreen AntialiasTarget; otherwise it is
                // the caller's current target (which may be the screen).
                RenderTarget? sceneTarget = rstate.RenderTarget;
                activeFramePasses.Reset();
                framePassGraph.Reset();
                subpassResourcesInitialized = false;
                if (Settings.RenderSoftParticles && Settings.RenderParticleEffects &&
                    (msaa?.SsaoDepthTarget != null || softParticleDepthTarget != null))
                    activeFramePasses.RequireBeforeTransparent(SystemRenderResource.SampleableSceneDepth);

                RenderMaterial.VertexLighting = !(AllowPerPixelLighting && Settings.PerPixelLighting);
                rstate.PreferredFilterLevel = Settings.SelectedFiltering;
                rstate.AnisotropyLevel = Settings.SelectedAnisotropy;
                DrawNebulae = Settings.RenderNebulae;
                DrawStarsphere = Settings.RenderStarsphere;
                SystemLighting.SunAmbientEnabled = Settings.RenderSunAmbient;
                SystemLighting.SunAmbientStrength = Settings.RenderSunAmbientStrength;
                SystemLighting.SunAmbientHdr = msaa?.HdrOutputEnabled == true;
                var nr = CheckNebulae(); // are we in a nebula?
                SystemLighting.DynamicLightsEnabled = Settings.DynamicLighting;
                SystemLighting.MaxFrameLights = Settings.DynamicLightBudget;
                SystemLighting.BeginFrame(camera.Position);
                FrameEffectLightCandidates = 0;
                FrameEffectLightsAccepted = 0;
                FrameEffectLightsRejectedByPriority = 0;
                FrameEffectLightsRejectedByBudget = 0;
                LastEffectLightDistance = 0;
                LastEffectLightRange = 0;
                LastEffectLightPriority = 0;
                if (Settings.RenderTransientEffectLights)
                {
                    foreach (var effectLight in transientEffectLights)
                    {
                        effectLight.Light.LightGroup = 0;
                        effectLight.Light.Active = true;
                        effectLight.Light.Light = CreateTransientEffectRenderLight(effectLight);
                        var renderLight = effectLight.Light.Light;
                        FrameEffectLightCandidates++;
                        LastEffectLightDistance = Vector3.Distance(camera.Position, renderLight.Position);
                        LastEffectLightRange = renderLight.Range;
                        LastEffectLightPriority = RenderHelpers.CalculateFrameLightPriority(
                            renderLight, camera.Position);
                        if (LastEffectLightPriority <= 0)
                            FrameEffectLightsRejectedByPriority++;
                        else if (SystemLighting.AddFrameLight(effectLight.Light, true))
                            FrameEffectLightsAccepted++;
                        else
                            FrameEffectLightsRejectedByBudget++;
                    }
                }
                rstate.SetCamera(camera);
                Commands.Camera = camera;
                var transitioned = false;

                if (nr != null)
                {
                    transitioned = nr.FogTransitioned() && DrawNebulae;
                }

                rstate.DepthEnabled = true;
                Commands.BonesMax = Commands.BonesOffset = 0;
                Commands.BonesBuffer.BeginStreaming();
                QuadBuffer.BeginUpload();

                foreach (var obj in tempFx)
                {
                    obj.Render.PrepareRender(camera, nr, this, false);
                }

                for (var i = 0; i < World.Objects.Count; i++)
                {
                    World.Objects[i].PrepareRender(camera, nr, this);
                }

                foreach (var n in Nebulae)
                    n.UploadPuffs();
                QuadBuffer.EndUpload();
                Commands.BonesBuffer.EndStreaming(Commands.BonesMax);

                var sampleableSceneDepth = ssaoActive ? msaa?.SsaoDepthTarget : null;
                sampleableSceneDepth ??= softParticlesActive ? softParticleDepthTarget : null;
                frameSampleableDepthTarget = sampleableSceneDepth;
                frameSoftParticlesActive = softParticlesActive;
                var frameSetup = "Frame setup";
                var opaqueHook = "Opaque hook";
                frameShadowMapReady = false;
                frameClearTarget = sceneTarget;
                frameClearNebula = nr;
                frameClearTransitioned = transitioned;
                frameSceneTarget = sceneTarget;
                frameAntialiasTarget = msaa;
                frameDepthNebula = nr;

                framePassGraph.AddPass(SystemRenderPass.FrameClear, frameClearCallback);

                framePassGraph.AddResourceAction(frameSetup, frameSetupCallback,
                    reads: SystemRenderResource.None,
                    writes: SystemRenderResource.FrameState,
                    optionalReads: SystemRenderResource.None,
                    optionalWrites: SystemRenderResource.None,
                    priority: 1,
                    after: SystemRenderPassGraph.Name(SystemRenderPass.FrameClear));

                if (sampleableSceneDepth is { } sceneDepthTarget)
                {
                    var depthPass = ssaoActive
                        ? SystemRenderPass.SsaoDepthPrepass
                        : SystemRenderPass.ParticleDepthPrepass;
                    frameDepthPass = depthPass;
                    framePassGraph.AddPass(depthPass, sampleableDepthPassCallback,
                        SystemRenderResource.FrameState);
                }

                if (Settings.RenderDepthPrepass)
                {
                    framePassGraph.AddPass(SystemRenderPass.DepthPrepass, depthPrepassCallback,
                        SystemRenderResource.FrameState);
                }
                else
                {
                    framePassGraph.AddResourceAction("Depth state", depthStateCallback,
                        reads: SystemRenderResource.FrameState,
                        writes: SystemRenderResource.None,
                        optionalReads: SystemRenderResource.None,
                        optionalWrites: SystemRenderResource.None,
                        priority: 3);
                }

                if (Settings.RenderShadows)
                {
                    framePassGraph.AddPass(SystemRenderPass.ShadowMap,
                        shadowMapCallback, SystemRenderResource.FrameState);
                }
                else
                {
                    framePassGraph.AddResourceAction(SystemRenderPassGraph.Name(SystemRenderPass.ShadowMap),
                        shadowMapCallback,
                        reads: SystemRenderResource.FrameState,
                        writes: SystemRenderResource.None,
                        optionalReads: SystemRenderResource.None,
                        optionalWrites: SystemRenderResource.None,
                        priority: 6);
                }

                framePassGraph.AddPass(SystemRenderPass.Opaque, opaquePassCallback,
                    SystemRenderResource.FrameState);

                var drawStars = (!transitioned || !DrawNebulae) && DrawStarsphere;
                if (drawStars)
                {
                    framePassGraph.AddPass(SystemRenderPass.StarsAndNebula,
                        starsAndNebulaPassCallback, SystemRenderResource.FrameState);
                }

                framePassGraph.AddResourceAction(opaqueHook, opaqueHookCallback,
                    reads: SystemRenderResource.FrameState | SystemRenderResource.SceneColor |
                           SystemRenderResource.SceneDepth,
                    writes: SystemRenderResource.SceneColor | SystemRenderResource.SceneDepth,
                    optionalReads: SystemRenderResource.SceneDepth,
                    optionalWrites: SystemRenderResource.SceneDepth,
                    priority: 11);
                var softParticleReads = Settings.RenderSoftParticles && Settings.RenderParticleEffects &&
                                        sampleableSceneDepth != null
                    ? SystemRenderResource.SampleableSceneDepth
                    : SystemRenderResource.None;
                framePassGraph.AddPass(SystemRenderPass.Transparent, transparentPassCallback,
                    SystemRenderResource.FrameState | softParticleReads);

                var physicsHook = "Physics hook";
                var debugOverlay = "Debug overlay";
                framePassGraph.AddResourceAction(physicsHook, physicsHookCallback,
                    reads: SystemRenderResource.FrameState | SystemRenderResource.SceneColor |
                           SystemRenderResource.SceneDepth,
                    writes: SystemRenderResource.SceneColor,
                    optionalReads: SystemRenderResource.SceneDepth,
                    optionalWrites: SystemRenderResource.None,
                    priority: 13);

                framePassGraph.AddResourceAction(debugOverlay, debugOverlayCallback,
                    reads: SystemRenderResource.FrameState | SystemRenderResource.SceneColor |
                           SystemRenderResource.SceneDepth,
                    writes: SystemRenderResource.SceneColor,
                    optionalReads: SystemRenderResource.SceneDepth,
                    optionalWrites: SystemRenderResource.None,
                    priority: 14);

                if (msaa is { } antialiasTarget)
                {
                    antialiasTarget.AddFrameGraphActions(framePassGraph, frameRestoreTarget,
                        () => new Point(rstate.CurrentViewport.X, rstate.CurrentViewport.Y),
                        () =>
                        {
                            aaViewportPushed = false;
                            rstate.PopViewport();
                            aaScissorPushed = false;
                            rstate.PopScissor();
                        },
                        priorityBase: 15);
                }

                framePassGraph.Execute(SystemRenderResource.SmaaLookupTextures |
                    SystemRenderResource.PresentationColor);
                activeFramePasses.CompleteFrame();
                if (subpassResourcesInitialized)
                    activeFrameSubpasses.CompleteFrame();
                rstate.DepthEnabled = true;
            }
            finally
            {
                try
                {
                    if (thnDefaultZActive && camera is ThnCamera thn)
                    {
                        thn.CameraZ();
                        rstate.SetCamera(thn);
                    }
                }
                finally
                {
                    if (aaScissorPushed) rstate.PopScissor();
                    if (aaViewportPushed) rstate.PopViewport();
                    rstate.RenderTarget = restoreTarget;
                    objects.Clear();
                    shadowCasters.Clear();
                    rstate.DepthEnabled = restoreDepthEnabled;
                    rstate.DepthWrite = restoreDepthWrite;
                    rstate.DepthFunction = restoreDepthFunction;
                    rstate.DepthRange = restoreDepthRange;
                    rstate.ColorWrite = restoreColorWrite;
                    rstate.ClearColor = restoreClearColor;
                    RenderMaterial.ShadowLight = null;
                    RenderMaterial.ShadowDepthTexture = null;
                    RenderMaterial.ParticleSceneDepthTexture = null;
                    RenderMaterial.ParticleSoftness = 0f;
                }
            }
        }

        private void UpdateGpuPassProfile(long currentFrame)
        {
            if (!rstate.GpuTimingEnabled)
            {
                if (gpuPassQueries != null)
                    DisposeGpuPassQueries();
                return;
            }

            GpuPassProfile.UpdateAges(currentFrame);

            if (gpuPassQueries == null && rstate.SupportsGpuTimerQueries)
            {
                gpuPassQueries = new IGpuTimerQuery?[GpuPassProfile.QueryCount];
                for (var i = 0; i < gpuPassQueries.Length; i++)
                    gpuPassQueries[i] = rstate.CreateGpuTimerQuery();
            }

            if (gpuPassQueries == null)
                return;

            for (var i = 0; i < gpuPassQueries.Length; i++)
            {
                if (GpuPassProfile.TryGetQueryResult(gpuPassQueries[i], out var nanoseconds, out var frameNumber))
                    GpuPassProfile.SetSample(GpuPassProfile.GetProfileIndex(i), nanoseconds / 1_000_000.0,
                        frameNumber, currentFrame);
            }
        }

        private void BeginGpuPass(SystemRenderPass pass)
        {
            activeFramePasses.Begin(pass);
            var markerPushed = false;
            try
            {
                rstate.PushRenderDocMaterialMarker(SystemRenderPasses.Get(pass).Name);
                markerPushed = true;
                var index = GpuPassProfile.GetQueryIndex(pass);
                if (index >= 0)
                    gpuPassQueries?[index]?.Begin(currentGpuProfileFrame);
            }
            catch
            {
                try
                {
                    if (markerPushed)
                        rstate.PopRenderDocMaterialMarker();
                }
                finally
                {
                    activeFramePasses.Abort(pass);
                }
                throw;
            }
        }

        private void EndGpuPass(SystemRenderPass pass, RenderTarget? sceneTarget)
        {
            try
            {
                ValidateScenePassTarget(pass, sceneTarget);
            }
            finally
            {
                EndGpuPass(pass);
            }
        }

        private void ExecuteGpuPass(SystemRenderPass pass, RenderTarget? sceneTarget, Action draw)
        {
            ValidateScenePassTarget(pass, sceneTarget);
            var started = false;
            var completed = false;
            try
            {
                BeginGpuPass(pass);
                started = true;
                draw();
                completed = true;
            }
            finally
            {
                try
                {
                    if (started)
                        EndGpuPass(pass, sceneTarget);
                }
                catch
                {
                    completed = false;
                    throw;
                }
                finally
                {
                    if (started)
                    {
                        if (completed)
                            activeFramePasses.End(pass, GetAvailablePassWrites(pass, sceneTarget));
                        else
                            activeFramePasses.Abort(pass);
                    }
                }
            }
        }

        private void ValidateScenePassTarget(SystemRenderPass pass, RenderTarget? sceneTarget)
        {
            var descriptor = SystemRenderPasses.Get(pass);
            if (descriptor.Target == SystemRenderTargetRole.Scene &&
                !ReferenceEquals(rstate.RenderTarget, sceneTarget))
                throw new InvalidOperationException(
                    $"Render pass '{descriptor.Name}' is bound to a different target than the scene.");
            if (descriptor.Target == SystemRenderTargetRole.Scene && sceneTarget != null)
            {
                if (descriptor.Color is { Optional: false } && !sceneTarget.HasColor)
                    throw new InvalidOperationException(
                        $"Render pass '{descriptor.Name}' requires a color attachment.");
                if (descriptor.Depth is { Optional: false } && !sceneTarget.HasDepth)
                    throw new InvalidOperationException(
                        $"Render pass '{descriptor.Name}' requires a depth attachment.");
                if (descriptor.Stencil is { Optional: false } && !sceneTarget.HasStencil)
                    throw new InvalidOperationException(
                        $"Render pass '{descriptor.Name}' requires a stencil attachment.");
            }
            if (descriptor.Target == SystemRenderTargetRole.ShadowMap)
            {
                if (!ReferenceEquals(rstate.RenderTarget, shadowTarget))
                    throw new InvalidOperationException(
                        $"Render pass '{descriptor.Name}' is bound to a different shadow target.");
                if (shadowTarget == null)
                    throw new InvalidOperationException(
                        $"Render pass '{descriptor.Name}' has no shadow target.");
                if (descriptor.Color is { Optional: false } && !shadowTarget.HasColor)
                    throw new InvalidOperationException(
                        $"Render pass '{descriptor.Name}' requires a color attachment.");
                if (descriptor.Depth is { Optional: false } && !shadowTarget.HasDepth)
                    throw new InvalidOperationException(
                        $"Render pass '{descriptor.Name}' requires a depth attachment.");
                if (descriptor.Stencil is { Optional: false } && !shadowTarget.HasStencil)
                    throw new InvalidOperationException(
                        $"Render pass '{descriptor.Name}' requires a stencil attachment.");
                if (descriptor.Depth is { Optional: false, Format: SystemRenderAttachmentFormat.DepthTexture } &&
                    shadowTarget.Texture.Format != SurfaceFormat.Depth)
                    throw new InvalidOperationException(
                        $"Render pass '{descriptor.Name}' requires a sampleable depth texture.");
            }
        }

        private SystemRenderResource GetAvailablePassWrites(SystemRenderPass pass, RenderTarget? sceneTarget)
        {
            var descriptor = SystemRenderPasses.Get(pass);
            var target = descriptor.Target switch
            {
                SystemRenderTargetRole.Scene or SystemRenderTargetRole.PostProcess => sceneTarget,
                SystemRenderTargetRole.ShadowMap => shadowTarget,
                _ => null
            };
            var writes = descriptor.Writes;
            if (descriptor.Color is { Optional: true } color && (target == null || !target.HasColor))
                writes &= ~color.Resource;
            if (descriptor.Depth is { Optional: true } depth && (target == null || !target.HasDepth))
                writes &= ~depth.Resource;
            if (descriptor.Stencil is { Optional: true } stencil && (target == null || !target.HasStencil))
                writes &= ~stencil.Resource;
            return writes;
        }

        private void ValidateSampleableDepthTarget(SystemRenderPass pass, RenderTarget2D depthTarget)
        {
            var descriptor = SystemRenderPasses.Get(pass);
            if ((descriptor.Writes & SystemRenderResource.SampleableSceneDepth) == 0 ||
                descriptor.Depth?.Format != SystemRenderAttachmentFormat.DepthTexture ||
                depthTarget.Texture.Format != SurfaceFormat.Depth ||
                !ReferenceEquals(rstate.RenderTarget, depthTarget))
                throw new InvalidOperationException(
                    $"Render pass '{descriptor.Name}' is not bound to its declared sampleable scene-depth target.");
        }

        private void SetupFramePass()
        {
            DebugRenderer.StartFrame(rstate);
            Commands.StartFrame(rstate);
            FxPool.StartFrame(camera);
            Polyline.StartFrame();
            rstate.DepthEnabled = true;
            LightEquipRenderer.FrameStart();
            billboards.Begin(camera, Commands);
            SystemLighting.NumberOfTilesX = -1;
        }

        private void ClearFramePass()
        {
            // Clears respect active write masks. The renderer owns these
            // attachments for the frame and restores caller state later.
            rstate.ColorWrite = true;
            rstate.DepthWrite = true;
            ExecuteGpuPass(SystemRenderPass.FrameClear, frameClearTarget, frameClearDrawCallback);
        }

        private void ClearFrameAttachments()
        {
            Color4 authoredClearColor;
            if (frameClearTransitioned)
                authoredClearColor = frameClearNebula!.Nebula.FogColor;
            else
                authoredClearColor = BackgroundOverride ?? starSystem?.BackgroundColor ?? NullColor;
            rstate.ClearColor = RenderHelpers.PrepareSceneClearColor(authoredClearColor,
                msaa?.HdrOutputEnabled == true);
            rstate.ClearAll();
        }

        private void DrawSampleableDepthPass()
        {
            var depthTarget = frameSampleableDepthTarget!;
            var savedTarget = rstate.RenderTarget;
            var savedColorWrite = rstate.ColorWrite;
            var savedDepthEnabled = rstate.DepthEnabled;
            var savedDepthWrite = rstate.DepthWrite;
            var savedDepthFunction = rstate.DepthFunction;
            var viewportPushed = false;
            var scissorPushed = false;
            try
            {
                rstate.PushViewport(new Rectangle(0, 0, frameRenderWidth, frameRenderHeight));
                viewportPushed = true;
                scissorPushed = rstate.PushScissor(
                    new Rectangle(0, 0, frameRenderWidth, frameRenderHeight), false);
                rstate.RenderTarget = depthTarget;
                rstate.SetCamera(camera);
                Commands.Camera = camera;
                rstate.DepthEnabled = true;
                rstate.DepthWrite = true;
                rstate.DepthFunction = DepthFunction.Less;
                rstate.ColorWrite = false;
                rstate.ClearDepth();
                ValidateSampleableDepthTarget(frameDepthPass, depthTarget);
                ExecuteGpuPass(frameDepthPass, depthTarget, depthOnlyDrawCallback);
            }
            finally
            {
                Commands.DepthOnlyPass = false;
                rstate.ColorWrite = savedColorWrite;
                rstate.DepthEnabled = savedDepthEnabled;
                rstate.DepthWrite = savedDepthWrite;
                rstate.DepthFunction = savedDepthFunction;
                rstate.SetCamera(camera);
                Commands.Camera = camera;
                if (scissorPushed) rstate.PopScissor();
                if (viewportPushed) rstate.PopViewport();
                rstate.RenderTarget = savedTarget;
            }
        }

        private void DrawDepthPrepass()
        {
            rstate.ColorWrite = false;
            rstate.DepthFunction = DepthFunction.Less;
            try
            {
                ExecuteGpuPass(SystemRenderPass.DepthPrepass, frameSceneTarget, depthOnlyDrawCallback);
            }
            finally
            {
                rstate.DepthFunction = DepthFunction.LessEqual;
                rstate.ColorWrite = true;
                Commands.DepthOnlyPass = false;
            }
        }

        private void DrawDepthOnly()
        {
            Commands.DepthOnlyPass = true;
            try
            {
                foreach (var obj in objects)
                    obj.DepthPrepass(camera, Commands, SystemLighting, frameDepthNebula!);
            }
            finally { Commands.DepthOnlyPass = false; }
        }

        private void DrawOpaquePass()
        {
            RenderMaterial.VertexLighting = !(AllowPerPixelLighting && Settings.PerPixelLighting);
            ExecuteGpuPass(SystemRenderPass.Opaque, frameSceneTarget, opaqueDrawCallback);
        }

        private void DrawOpaqueContent()
        {
            var profileDrawCalls = rstate.GpuTimingEnabled;
            var drawCallsBefore = profileDrawCalls ? VertexBuffer.TotalDrawcalls : 0;
            try
            {
                Beams.Begin(Commands, resman, camera);
                foreach (var obj in objects)
                {
                    Commands.ProfileDrawCallGroup = profileDrawCalls
                        ? GetTransparentObjectDrawCallGroup(obj)
                        : TransparentDrawCallGroup.Other;
                    obj.Draw(camera, Commands, SystemLighting, frameDepthNebula!);
                }
                Commands.ProfileDrawCallGroup = TransparentDrawCallGroup.Beams;
                Beams.End();
            }
            finally
            {
                Commands.ProfileDrawCallGroup = TransparentDrawCallGroup.Other;
            }
            if (profileDrawCalls)
                GpuPassProfile.SetOpaqueObjectDrawCalls(VertexBuffer.TotalDrawcalls - drawCallsBefore);

            drawCallsBefore = profileDrawCalls ? VertexBuffer.TotalDrawcalls : 0;
            Commands.ProfileDrawCallGroup = TransparentDrawCallGroup.Asteroids;
            try
            {
                for (var i = 0; i < AsteroidFields!.Count; i++)
                    AsteroidFields[i].Draw(resman, SystemLighting, Commands, frameDepthNebula!);
            }
            finally
            {
                Commands.ProfileDrawCallGroup = TransparentDrawCallGroup.Other;
            }
            if (profileDrawCalls)
                GpuPassProfile.SetOpaqueAsteroidDrawCalls(VertexBuffer.TotalDrawcalls - drawCallsBefore);

            drawCallsBefore = profileDrawCalls ? VertexBuffer.TotalDrawcalls : 0;
            Commands.ProfileDrawCallGroup = TransparentDrawCallGroup.Nebulae;
            try
            {
                if (DrawNebulae)
                {
                    if (frameDepthNebula == null)
                    {
                        foreach (var nebula in Nebulae)
                            nebula.Draw(Commands);
                    }
                    else frameDepthNebula.Draw(Commands);
                }
            }
            finally
            {
                Commands.ProfileDrawCallGroup = TransparentDrawCallGroup.Effects;
            }
            if (profileDrawCalls)
                GpuPassProfile.SetOpaqueNebulaDrawCalls(VertexBuffer.TotalDrawcalls - drawCallsBefore);
            billboards.End();
            FxPool.EndFrame();
            Commands.ProfileDrawCallGroup = TransparentDrawCallGroup.Other;
            Polyline.EndFrame();
            rstate.DepthEnabled = true;
            Commands.DrawOpaque(rstate);
        }

        private static TransparentDrawCallGroup GetTransparentObjectDrawCallGroup(ObjectRenderer obj) => obj switch
        {
            ModelRenderer => TransparentDrawCallGroup.ModelObjects,
            CharacterRenderer => TransparentDrawCallGroup.Characters,
            ProjectileRenderer => TransparentDrawCallGroup.Projectiles,
            ParticleEffectRenderer => TransparentDrawCallGroup.ParticleObjects,
            SunRenderer => TransparentDrawCallGroup.Suns,
            LightEquipRenderer => TransparentDrawCallGroup.LightEquipment,
            TractorBeamRenderer => TransparentDrawCallGroup.TractorBeams,
            GateTunnelRenderer => TransparentDrawCallGroup.GateTunnels,
            _ => TransparentDrawCallGroup.AuxiliaryObjects
        };

        private void DrawTransparentPass()
        {
            rstate.DepthWrite = false;
            RenderMaterial.ParticleSceneDepthTexture = frameSoftParticlesActive
                ? frameSampleableDepthTarget?.Texture
                : null;
            RenderMaterial.ParticleSoftness = Settings.SoftParticleDistance;
            var viewport = rstate.CurrentViewport;
            var viewportOriginY = frameSceneTarget == null
                ? rstate.DrawableSize.Y - viewport.Y - viewport.Height
                : viewport.Y;
            RenderMaterial.ParticleSceneDepthViewportOrigin = new Vector2(viewport.X, viewportOriginY);
            try
            {
                ExecuteGpuPass(SystemRenderPass.Transparent, frameSceneTarget, transparentDrawCallback);
            }
            finally
            {
                RenderMaterial.ParticleSceneDepthTexture = null;
                RenderMaterial.ParticleSoftness = 0f;
                RenderMaterial.ParticleSceneDepthViewportOrigin = Vector2.Zero;
            }
        }

        private void DrawTransparentContent()
        {
            var profileDrawCalls = rstate.GpuTimingEnabled;
            var drawCallsBefore = profileDrawCalls ? VertexBuffer.TotalDrawcalls : 0;
            Commands.DrawTransparent(rstate);
            if (profileDrawCalls)
                GpuPassProfile.SetTransparentDrawCalls(VertexBuffer.TotalDrawcalls - drawCallsBefore);
        }

        private void DrawStarsAndNebulaPass() =>
            ExecuteGpuPass(SystemRenderPass.StarsAndNebula, frameSceneTarget, starsAndNebulaDrawCallback);

        private void DrawStarsAndNebulaContent()
        {
            var previousDepthFunction = rstate.DepthFunction;
            var previousDepthRange = rstate.DepthRange;
            try
            {
                // Sky domes are placed at the far depth. They must pass against the
                // frame's clear depth whether or not a depth prepass is enabled.
                rstate.DepthFunction = DepthFunction.LessEqual;
                rstate.DepthRange = new Vector2(1, 1);
                if (camera is ThnCamera thn && !ZOverride)
                {
                    thnDefaultZActive = true;
                    thn.DefaultZ();
                    rstate.SetCamera(thn);
                }
                for (var i = 0; i < StarSphereModels.Length; i++)
                {
                    Matrix4x4 ssworld = Matrix4x4.CreateTranslation(camera.Position);
                    if (StarSphereWorlds != null)
                        ssworld = StarSphereWorlds[i] * ssworld;
                    var lighting = StarSphereLightings != null
                        ? StarSphereLightings[i]
                        : Lighting.Empty;
                    var mdl = StarSphereModels[i];
                    foreach (var part in mdl.AllParts)
                    {
                        if (!part.Active || part.Mesh == null)
                            continue;
                        var p = part;
                        var w = p.LocalTransform.Matrix() * ssworld;
                        var bsphere = new BoundingSphere(
                            Vector3.Transform(p.Mesh!.Center, w), p.Mesh.Radius);
                        if (camera.FrustumCheck(bsphere))
                            p.Mesh.DrawImmediate(0, resman, rstate, w, ref lighting,
                                mdl.MaterialAnims, BasicMaterial.ForceAlpha);
                    }
                }
                if (camera is ThnCamera thn2 && !ZOverride)
                {
                    thn2.CameraZ();
                    thnDefaultZActive = false;
                    rstate.SetCamera(thn2);
                }
                if (frameDepthNebula != null && DrawNebulae)
                    frameDepthNebula.RenderFogTransition(rstate);
            }
            finally
            {
                rstate.DepthRange = previousDepthRange;
                rstate.DepthFunction = previousDepthFunction;
            }
        }

        private void SetDepthStatePass()
        {
            rstate.DepthFunction = DepthFunction.Less;
            rstate.ColorWrite = true;
        }

        private void DrawShadowMapPass() => frameShadowMapReady = DrawShadowMap();

        private void InvokeOpaqueHookPass() => OpaqueHook?.Invoke();

        private void InvokePhysicsHookPass()
        {
            rstate.DepthWrite = true;
            rstate.DepthEnabled = true;
            PhysicsHook?.Invoke();
        }

        private void DrawDebugOverlayPass()
        {
            foreach (var point in debugPoints)
            {
                var lX = point + new Vector3(5, 0, 0);
                var lmX = point + new Vector3(-5, 0, 0);
                var lY = point + new Vector3(0, -5, 0);
                var lmY = point + new Vector3(0, 5, 0);
                var lZ = point + new Vector3(0, 0, 5);
                var lmZ = point + new Vector3(0, 0, -5);
                DebugRenderer.DrawLine(lX, lmX, Color4.Red);
                DebugRenderer.DrawLine(lY, lmY, Color4.Red);
                DebugRenderer.DrawLine(lZ, lmZ, Color4.Red);
            }

            foreach (var line in debugLines)
                DebugRenderer.DrawLine(line.Start, line.End, line.Color);

            debugPoints = [];
            debugLines = [];
            DebugRenderer.Render();
        }

        private bool DrawShadowMap()
        {
            RenderMaterial.ShadowLight = null;
            RenderMaterial.ShadowDepthTexture = null;
            if (!Settings.RenderShadows)
            {
                ShadowMapStatus = "disabled";
                shadowTargets = null;
                shadowTargetAllocationFailed = false;
                return false;
            }
            if (shadowTargetAllocationFailed)
            {
                ShadowMapStatus = "shadow target unavailable";
                return false;
            }

            DynamicLight? selectedLight = null;
            var selectedLightPriority = 0f;
            var requestedSource = Settings.RenderShadowSource?.Trim();
            var chooseByBrightness = string.IsNullOrEmpty(requestedSource) ||
                                     requestedSource.Equals("auto", StringComparison.OrdinalIgnoreCase);
            foreach (var light in SystemLighting.Lights)
            {
                if (!light.Active || light.Light.Kind != LightKind.Directional)
                    continue;
                if (!chooseByBrightness && !string.Equals(light.SourceNickname, requestedSource,
                        StringComparison.OrdinalIgnoreCase))
                    continue;

                var color = light.Light.Color;
                if (!float.IsFinite(color.R) || !float.IsFinite(color.G) || !float.IsFinite(color.B))
                    continue;

                if (!chooseByBrightness)
                {
                    selectedLight = light;
                    selectedLightPriority = Math.Max(0, color.R) * 0.2126f +
                                            Math.Max(0, color.G) * 0.7152f +
                                            Math.Max(0, color.B) * 0.0722f;
                    break;
                }

                // One shadow map can represent only one sun. Prefer the brightest
                // direct source instead of depending on the order of light entries.
                var priority = Math.Max(0, color.R) * 0.2126f +
                               Math.Max(0, color.G) * 0.7152f +
                               Math.Max(0, color.B) * 0.0722f;
                if (!float.IsFinite(priority) || priority <= selectedLightPriority)
                    continue;

                selectedLight = light;
                selectedLightPriority = priority;
            }
            if (selectedLight == null)
            {
                ShadowMapStatus = chooseByBrightness
                    ? "no active directional light"
                    : $"requested shadow source '{requestedSource}' is not an active directional light";
                return false;
            }
            if (!shadowCamera.Fit(camera, selectedLight.Light.Direction, ShadowNearDistance,
                    ShadowMapResolution, 512f, ShadowDepthPadding, out var fitFailure))
            {
                ShadowMapStatus = $"directional light frustum unavailable: {fitFailure}";
                return false;
            }
            if (!shadowFarCamera.Fit(camera, selectedLight.Light.Direction, ShadowMaxDistance,
                    ShadowMapResolution, 512f, ShadowDepthPadding, out fitFailure))
            {
                ShadowMapStatus = $"directional far-light frustum unavailable: {fitFailure}";
                return false;
            }

            if (shadowTarget == null)
            {
                try
                {
                    var graph = new SystemRenderPassGraph();
                    graph.AddPass(SystemRenderPass.ShadowMap, static () => { });
                    var allocations = SystemRenderResourceAllocationPlan.Create(
                        graph.AnalyzeResourceLifetimes(), includeConditional: true);
                    var extents = new SystemRenderResourceExtentContext(
                        ShadowMapResolution, ShadowMapResolution, ShadowMapResolution, ShadowMapResolution,
                        ShadowMapResolution, ShadowCascadeCount);
                    shadowTargets = SystemRenderResourceTargetSet.Create(rstate, allocations, extents);
                }
                catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException or
                                           ArgumentException or RenderResourceAllocationException)
                {
                    shadowTargetAllocationFailed = true;
                    ShadowMapStatus = "shadow target unavailable";
                    FLLog.Warning("Graphics", $"Directional shadow target is unavailable; shadows are disabled. {ex.Message}");
                    return false;
                }
            }

            var previousTarget = rstate.RenderTarget;
            var previousDepthEnabled = rstate.DepthEnabled;
            var previousDepthWrite = rstate.DepthWrite;
            var previousDepthFunction = rstate.DepthFunction;
            var previousDepthRange = rstate.DepthRange;
            var previousColorWrite = rstate.ColorWrite;
            var viewportPushed = false;
            var scissorPushed = false;
            try
            {
                rstate.RenderTarget = shadowTarget;
                rstate.DepthEnabled = true;
                rstate.DepthWrite = true;
                rstate.DepthFunction = DepthFunction.Less;
                rstate.DepthRange = new Vector2(0, 1);
                rstate.ColorWrite = false;
                Commands.ResetDepthOnlyDrawDiagnostics();
                Commands.DepthOnlyPass = true;
                ExecuteGpuPass(SystemRenderPass.ShadowMap, null, () =>
                {
                    for (var cascade = 0; cascade < ShadowCascadeCount; cascade++)
                    {
                        var y = cascade * ShadowMapResolution;
                        var cascadeCamera = cascade == 0 ? shadowCamera : shadowFarCamera;
                        rstate.PushViewport(0, y, ShadowMapResolution, ShadowMapResolution);
                        viewportPushed = true;
                        // OpenGL converts scissor Y from top-left while viewport Y is bottom-left.
                        var scissorY = ShadowMapResolution * ShadowCascadeCount - y - ShadowMapResolution;
                        scissorPushed = rstate.PushScissor(
                            new Rectangle(0, scissorY, ShadowMapResolution, ShadowMapResolution), false);
                        rstate.ClearDepth();
                        rstate.SetCamera(cascadeCamera);
                        Commands.Camera = cascadeCamera;
                        DrawShadowDepthContent(cascadeCamera);
                        if (scissorPushed)
                        {
                            rstate.PopScissor();
                            scissorPushed = false;
                        }
                        if (viewportPushed)
                        {
                            rstate.PopViewport();
                            viewportPushed = false;
                        }
                    }
                });
            }
            finally
            {
                try
                {
                    Commands.DepthOnlyPass = false;
                    rstate.RenderTarget = previousTarget;
                    if (scissorPushed) rstate.PopScissor();
                    if (viewportPushed) rstate.PopViewport();
                    rstate.DepthEnabled = previousDepthEnabled;
                    rstate.DepthWrite = previousDepthWrite;
                    rstate.DepthFunction = previousDepthFunction;
                    rstate.DepthRange = previousDepthRange;
                    rstate.ColorWrite = previousColorWrite;
                    rstate.SetCamera(camera);
                    Commands.Camera = camera;
                }
                finally { Commands.DepthOnlyPass = false; }
            }

            RenderMaterial.ShadowLight = selectedLight;
            RenderMaterial.ShadowDepthTexture = shadowTarget.Texture;
            RenderMaterial.ShadowViewProjection = shadowCamera.ViewProjection;
            RenderMaterial.ShadowFarViewProjection = shadowFarCamera.ViewProjection;
            RenderMaterial.ShadowCameraPosition = camera.Position;
            RenderMaterial.ShadowMapTexelSize = 1f / ShadowMapResolution;
            RenderMaterial.ShadowCascadeSplit = ShadowNearDistance;
            RenderMaterial.ShadowBias = Settings.RenderShadowBias;
            ShadowMapStatus = $"active '{selectedLight.SourceNickname ?? "<unnamed>"}' " +
                              $"dir rgb=({selectedLight.Light.Color.R:F3}," +
                              $"{selectedLight.Light.Color.G:F3},{selectedLight.Light.Color.B:F3}) " +
                              $"Y={selectedLightPriority:F3}; depth draws={Commands.DepthOnlyDrawCalls}, " +
                              $"alpha-test draws={Commands.DepthOnlyAlphaTestDrawCalls} " +
                              $"textures=[{Commands.DepthOnlyAlphaTestTextureNames}], " +
                              $"sources=[{Commands.DepthOnlyAlphaTestSources}]";
            var shadowCapturePath = Environment.GetEnvironmentVariable("LANCER_CAPTURE_SHADOW_DEPTH");
            if (!shadowDepthCaptureScheduled && !string.IsNullOrWhiteSpace(shadowCapturePath))
            {
                shadowDepthCaptureScheduled = true;
                _ = CaptureShadowDepthAsync(shadowTarget.Texture, shadowCamera.ViewProjection, shadowFarCamera.ViewProjection,
                    selectedLight.SourceNickname, shadowCapturePath);
            }
            if (!shadowCasterDiagnosticsLogged && Commands.DepthOnlyDrawCalls > 0)
            {
                shadowCasterDiagnosticsLogged = true;
                FLLog.Info("Graphics", $"Shadow map: {ShadowMapStatus}");
            }
            return true;
        }

        private static async Task CaptureShadowDepthAsync(Texture2D texture, Matrix4x4 viewProjection,
            Matrix4x4 farViewProjection,
            string? lightName, string path)
        {
            try
            {
                var depth = await texture.GetDataAsync().ConfigureAwait(false);
                await File.WriteAllBytesAsync(path, depth).ConfigureAwait(false);
                var matrix = new[]
                {
                    viewProjection.M11, viewProjection.M12, viewProjection.M13, viewProjection.M14,
                    viewProjection.M21, viewProjection.M22, viewProjection.M23, viewProjection.M24,
                    viewProjection.M31, viewProjection.M32, viewProjection.M33, viewProjection.M34,
                    viewProjection.M41, viewProjection.M42, viewProjection.M43, viewProjection.M44
                };
                await File.WriteAllTextAsync(path + ".json", JsonSerializer.Serialize(new
                {
                    width = ShadowMapResolution,
                    height = ShadowMapResolution * ShadowCascadeCount,
                    cascadeResolution = ShadowMapResolution,
                    nearDistance = ShadowNearDistance,
                    farDistance = ShadowMaxDistance,
                    format = "depth32f",
                    light = lightName ?? "<unnamed>",
                    viewProjection = matrix,
                    farViewProjection = new[]
                    {
                        farViewProjection.M11, farViewProjection.M12, farViewProjection.M13, farViewProjection.M14,
                        farViewProjection.M21, farViewProjection.M22, farViewProjection.M23, farViewProjection.M24,
                        farViewProjection.M31, farViewProjection.M32, farViewProjection.M33, farViewProjection.M34,
                        farViewProjection.M41, farViewProjection.M42, farViewProjection.M43, farViewProjection.M44
                    }
                })).ConfigureAwait(false);
                FLLog.Info("Graphics", $"Captured {ShadowMapResolution}x{ShadowMapResolution * ShadowCascadeCount} shadow depth atlas to {path}");
            }
            catch (Exception exception)
            {
                FLLog.Warning("Graphics", $"Shadow depth-map capture failed: {exception.Message}");
            }
        }

        private void DrawShadowDepthContent()
        {
            DrawShadowDepthContent(shadowCamera);
        }

        private void DrawShadowDepthContent(ICamera cascadeCamera)
        {
            foreach (var model in shadowCasters)
                model.ShadowDepthPrepass(cascadeCamera, camera, Commands);
        }

        private void EndGpuPass(SystemRenderPass pass)
        {
            try
            {
                var index = GpuPassProfile.GetQueryIndex(pass);
                if (index >= 0)
                    gpuPassQueries?[index]?.End();
            }
            finally
            {
                rstate.PopRenderDocMaterialMarker();
            }
        }

        private void MarkGpuSubpass(SystemRenderSubpass pass, SystemRenderSubpassEvent subpassEvent)
        {
            var index = GpuPassProfile.GetQueryIndex(pass);
            if (subpassEvent == SystemRenderSubpassEvent.Begin)
            {
                if (!subpassResourcesInitialized)
                {
                    activeFrameSubpasses.Reset(activeFramePasses.AvailableResources |
                        SystemRenderResource.PresentationColor | SystemRenderResource.SmaaLookupTextures |
                        SystemRenderResource.PostProcessColor);
                    subpassResourcesInitialized = true;
                }
                activeFrameSubpasses.Begin(pass);
                var markerPushed = false;
                try
                {
                    rstate.PushRenderDocMaterialMarker(SystemRenderPasses.GetSubpass(pass).Name);
                    markerPushed = true;
                    if (index >= 0)
                        gpuPassQueries?[index]?.Begin(currentGpuProfileFrame);
                }
                catch
                {
                    try
                    {
                        if (markerPushed)
                            rstate.PopRenderDocMaterialMarker();
                    }
                    finally
                    {
                        activeFrameSubpasses.Abort(pass);
                    }
                    throw;
                }
                return;
            }

            if (subpassEvent is not (SystemRenderSubpassEvent.End or SystemRenderSubpassEvent.Abort))
                throw new ArgumentOutOfRangeException(nameof(subpassEvent), subpassEvent,
                    "Unknown render subpass event.");

            try
            {
                if (index >= 0)
                    gpuPassQueries?[index]?.End();
            }
            finally
            {
                try
                {
                    if (subpassEvent == SystemRenderSubpassEvent.End)
                        activeFrameSubpasses.End(pass);
                    else
                        activeFrameSubpasses.Abort(pass);
                }
                finally
                {
                    rstate.PopRenderDocMaterialMarker();
                }
            }
        }

        private void DisposeGpuPassQueries()
        {
            if (gpuPassQueries == null)
                return;
            var queries = gpuPassQueries;
            gpuPassQueries = null;
            GpuPassProfile.Clear();
            RendererCleanup.DisposeAll(queries);
        }

        public void Dispose()
        {
            if (disposed)
                return;
            disposed = true;
            RenderMaterial.ShadowLight = null;
            RenderMaterial.ShadowDepthTexture = null;

            RendererCleanup.DisposeAll(
                new ActionDisposable(DisposeGpuPassQueries),
                Polyline,
                FxPool,
                DebugRenderer,
                QuadBuffer,
                Beams,
                rendererTargetResources);
        }

        private sealed class ActionDisposable(Action dispose) : IDisposable
        {
            public void Dispose() => dispose();
        }
    }
}
