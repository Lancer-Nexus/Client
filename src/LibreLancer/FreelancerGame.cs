// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using LibreLancer.Graphics;
using LibreLancer.Fx;
using LibreLancer.Input;
using LibreLancer.Interface;
using LibreLancer.Media;
using LibreLancer.Render;
using LibreLancer.Sounds;
using LibreLancer.Data;
using LibreLancer.Data.IO;
using LibreLancer.Physics;
using LibreLancer.Resources;

namespace LibreLancer
{
	public class FreelancerGame : Game
    {
		private static readonly string? shadowAbCapturePrefix =
			Environment.GetEnvironmentVariable("LANCER_CAPTURE_SHADOW_AB_PREFIX");
		private static readonly bool shadowAbDebugSequence =
			Environment.GetEnvironmentVariable("LANCER_SHADOW_AB_DEBUG_SEQUENCE") == "1";
		public GameDataManager GameData = null!;
        public DebugView Debug = null!;
        public UiContext Ui = null!;
        public CommandBuffer Commands = null!;
		public AudioManager Audio = null!;
		public FontManager Fonts = null!;
		public SoundManager Sound = null!;
        public Typewriter Typewriter = null!;
		public GameResourceManager ResourceManager = null!;
		public Billboards Billboards = null!;
		public ScreenshotManager Screenshots = null!;
        public SaveGameFolder Saves = null!;
        public LineRenderer Lines = null!;
		public bool InitialLoadComplete = false;
        public Stopwatch? LoadTimer;
        public InputMap InputMap = null!;
        private GameState? currentState;

		public GameConfig Config => _cfg;

#if DEBUG
        public string? DebugLoginEmail { get; set; }
        public string? DebugLoginPassword { get; set; }
        public string? DebugCharacterName { get; set; }
#endif

        public bool StartNewGameOnLaunch { get; set; }
        public string? LoadSaveOnLaunch { get; set; }
        public bool StartInvulnerableOnLaunch { get; set; }
        public bool PauseAfterSpaceLoad { get; set; }
        public string? ScreenshotOnFirstSpaceFrame { get; set; }
        public bool DeterministicSpaceFrameCapture { get; set; }
        public bool CaptureTimeFrozen { get; private set; }
        public bool DeterministicCaptureWarmup { get; private set; }
        private bool screenshotOnFirstSpaceFrameQueued;
        private int shadowAbCaptureStage;
        private int shadowAbCaptureDelay;
        private bool shadowAbOriginalShadows;
        public const int CaptureParticleFrameTarget = 120;
        private int screenshotSpaceFrameDelay;
        public int CaptureParticleFrames { get; private set; }
        public long DroppedSimulationTicks { get; private set; }

        public bool RecordCaptureParticleFrame()
        {
            if (!DeterministicSpaceFrameCapture || CaptureTimeFrozen)
                return false;
            if (CaptureParticleFrames < CaptureParticleFrameTarget)
                CaptureParticleFrames++;
            if (CaptureParticleFrames < CaptureParticleFrameTarget)
                return false;
            FreezeCaptureScene();
            return true;
        }

        public void BeginCaptureWarmup() => DeterministicCaptureWarmup = true;

        private void FreezeCaptureScene()
        {
            DeterministicCaptureWarmup = false;
            FreezeCaptureTime();
        }

        public void CompleteDeterministicCapture()
        {
            if (!DeterministicSpaceFrameCapture)
                return;
            FxRandom.EndDeterministicCapture();
            DeterministicSpaceFrameCapture = false;
            CaptureTimeFrozen = false;
            UnfreezeTimeForCapture();
        }

        public void RecordDroppedSimulationTicks(long count)
        {
            if (count > 0)
                DroppedSimulationTicks = long.MaxValue - DroppedSimulationTicks < count
                    ? long.MaxValue
                    : DroppedSimulationTicks + count;
        }

        public bool IsSpaceFrameCaptureReady()
        {
            if (DeterministicSpaceFrameCapture)
                return CaptureTimeFrozen;
            return ++screenshotSpaceFrameDelay >= 120;
        }

        public void FreezeCaptureTime()
        {
            if (ScreenshotOnFirstSpaceFrame is null || CaptureTimeFrozen)
                return;
            FreezeTimeForCapture();
            CaptureTimeFrozen = true;
            FLLog.Info("Screenshot", $"Froze render clock at {TotalTime:F3}s for repeatable capture");
        }

        private GameConfig _cfg;
		public FreelancerGame(GameConfig config, GraphicsBackend graphicsBackend = GraphicsBackend.OpenGL) :
			base(config.BufferWidth, config.BufferHeight, false, GameConfiguration.SDL(graphicsBackend))
		{
			// DO NOT RUN CODE HERE. IT CAUSES THE STUPIDEST CRASH ON OSX KNOWN TO MAN
			_cfg = config;
            _cfg.Saved += CfgOnSaved;
			ScreenshotSave += FreelancerGame_ScreenshotSave;
            LoadTimer = Stopwatch.StartNew();
        }

        private void CfgOnSaved(GameConfig config)
        {
            Audio.MasterVolume = config.Settings.MasterVolume;
            Audio.Music.Volume = config.Settings.MusicVolume;
            Audio.SetVolume(SoundCategory.Sfx, config.Settings.SfxVolume);
            Audio.SetVolume(SoundCategory.Interface, config.Settings.InterfaceVolume);
            Audio.SetVolume(SoundCategory.Voice, config.Settings.VoiceVolume);
            currentState?.OnSettingsChanged();
        }

        public void ChangeState(GameState state)
		{
            Audio.StopAllSfx();
            currentState?.Unload();
            currentState = state;
		}

        public volatile bool InisLoaded = false;
		protected override void Load()
        {
            Thread.CurrentThread.Name = "FreelancerGame UIThread";
            // Hacky but reduces load time by initing XmlSerializer
            // as well JIT'ing the lua hardwire on a background thread.
            Task.Run(() =>
            {
                new InterfaceResources().ToXml();
                LuaContext.Initialize();
            });
			// Move to stop _TSGetMainThread error on OSX
			MinimumWindowSize = new Point(640, 480);
            Config.Settings.RenderContext = RenderContext;
            var vfs = _cfg.CreateFreelancerFileSystem();
            _cfg.ApplyFreelancerRendererOptions(vfs);
            SetFullScreen(Config.Settings.FullScreen);
            SetVSync(Config.Settings.VSync);
            Config.Settings.Validate();
            // Cache
			ResourceManager = new GameResourceManager(this, vfs);
            ResourceManager.SurfaceNormalMapsEnabled = _cfg.Settings.SurfaceNormalMapsEnabled;
            ResourceManager.SurfacePbrMapsEnabled = _cfg.Settings.SurfacePbrMapsEnabled;
            ResourceManager.PbrEnvironmentMapsEnabled = _cfg.Settings.PbrEnvironmentMapsEnabled;
            ResourceManager.LegacyEnvironmentMapsEnabled = _cfg.Settings.RenderLegacyEnvironmentMaps;
            ResourceManager.PbrDiffuseIblEnabled = _cfg.Settings.PbrDiffuseIblEnabled;
            ResourceManager.SurfaceGeneratedTangentsEnabled = _cfg.Settings.SurfaceGeneratedTangentsEnabled;
			// Init Audio
			FLLog.Info("Audio", "Initialising Audio");
			Audio = new AudioManager(this)
            {
                MasterVolume = _cfg.Settings.MasterVolume,
                Music =
                {
                    Volume = _cfg.Settings.MusicVolume
                }
            };
            Audio.SetVolume(SoundCategory.Sfx, _cfg.Settings.SfxVolume);
            Audio.SetVolume(SoundCategory.Interface, _cfg.Settings.InterfaceVolume);
            Audio.SetVolume(SoundCategory.Voice, _cfg.Settings.VoiceVolume);
			// Load data
			FLLog.Info("Game", "Loading game data");
			GameData = new GameDataManager(new GameItemDb(vfs), ResourceManager);
            GameData.Items.Ini.SurfaceProfile = _cfg.Settings.SurfaceProfile;
            Saves = new SaveGameFolder();
            InputMap = new InputMap(Path.Combine(GetSaveFolder(), "keymap.ini"));
            var saveLoadTask = Task.Run(() => Saves.Load(GetSaveFolder()));
            Thread GameDataLoaderThread = new Thread(() =>
            {
                GameData.LoadData(this, true,() =>
                {
                    Sound = new SoundManager(GameData, Audio, this);
                    InputMap.LoadFromKeymap(GameData.Items.Ini.Keymap, GameData.Items.Ini.KeyList);
                    InputMap.LoadMapping();
                    Services.Add(Sound);
                    InisLoaded = true;
                });
                FLLog.Info("Game", "Finished loading game data");
                saveLoadTask.Wait();
                Saves.Infocards = GameData.Items.Ini.Infocards;
                InitialLoadComplete = true;
            })
            {
                Name = "GamedataLoader"
            };
            GameDataLoaderThread.Start();
            Task.Run(() => PhysicsWarmup.Warmup());
            //
            Fonts = new FontManager();
			Billboards = new Billboards (RenderContext);
			RenderContext.PushViewport(0, 0, Width, Height);
			Screenshots = new ScreenshotManager(this);
            Typewriter = new Typewriter(this);
            Lines = new LineRenderer(RenderContext);
            Commands = new CommandBuffer(RenderContext);
            Services.Add(Commands);
            Services.Add(Billboards);
            Services.Add(ResourceManager);
            Services.Add(Config);
            Services.Add(Config.Settings);
            Services.Add(Fonts);
            Services.Add(GameData);
            Services.Add(Sound);
            Services.Add(Typewriter);
            Debug = new DebugView(this)
            {
                Enabled = Config.Settings.Debug
            };
            ChangeState(new LoadingDataState(this));
        }

        public string GetSaveFolder()
        {
            var dir = GetSaveDirectory("Librelancer");
            try
            {
                SDLIOStream.CreateDirectory(dir);
            }
            catch (Exception e)
            {
                FLLog.Error("Save", $"Could not create save directory {dir}. {e.Message}");
            }
            return dir;
        }

        protected override void OnResize()
        {
            if (currentState != null)
                currentState.OnResize();
        }

		protected override void Cleanup()
		{
            if (currentState != null)
            {
                currentState.Exiting();
                currentState.Unload();
            }
			Audio.Music.Stop (0);
			Audio.Dispose ();
		}

		protected override void Update (double elapsed)
        {
			if (currentState != null)
				currentState.Update (elapsed);
            Typewriter.Update(elapsed);
        }

        private const double FPS_INTERVAL = 0.25;
        private double fps_updatetimer = 0;
        private int drawCallsPerFrame = 0;
		protected override void Draw (double elapsed)
		{
			RenderContext.GpuTimingEnabled = Debug.Enabled || Config.Settings.RenderProfileCapture;
			RenderContext.ReplaceViewport(0, 0, Width, Height);
			fps_updatetimer -= elapsed;
			if (fps_updatetimer <= 0) {
                // Title = string.Format ("LibreLancer: {0:00.00}fps/ {2:00.00}ms - {1} Drawcalls", RenderFrequency, drawCallsPerFrame, FrameTime * 1000.0);
				fps_updatetimer = FPS_INTERVAL;
			}
			RenderContext.ClearAll ();
			var drawnState = currentState;
			var shadowAbReady = shadowAbCapturePrefix is not null &&
				drawnState is SpaceGameplay { IsReadyForSpaceFrameCapture: true } && currentState == drawnState;
			if (shadowAbReady && shadowAbCaptureStage is 2 or 3)
				Config.Settings.RenderShadows = false;
			else if (shadowAbReady && shadowAbCaptureStage == 4)
				Config.Settings.RenderShadows = shadowAbOriginalShadows;
			if (shadowAbReady && shadowAbDebugSequence)
			{
				var visualizeCoordinates = shadowAbCaptureStage is 0 or 4;
				RenderMaterial.VisualizeShadowCoordinates = visualizeCoordinates;
				RenderMaterial.VisualizeShadowComparison = shadowAbCaptureStage == 1;
				RenderMaterial.VisualizeShadowReceiverDepth = false;
				RenderMaterial.VisualizeShadowVisibility = false;
			}
			if (drawnState != null)
				drawnState.Draw (elapsed);
            Typewriter.Render();
            if (!screenshotOnFirstSpaceFrameQueued && ScreenshotOnFirstSpaceFrame is { } screenshotPath &&
                drawnState is SpaceGameplay spaceCapture && spaceCapture.IsReadyForSpaceFrameCapture &&
                !spaceCapture.CaptureFadeActive && currentState == drawnState &&
                IsSpaceFrameCaptureReady())
            {
                screenshotOnFirstSpaceFrameQueued = true;
                try
                {
                    var directory = Path.GetDirectoryName(screenshotPath);
                    if (!string.IsNullOrEmpty(directory)) SDLIOStream.CreateDirectory(directory);
                    if (drawnState is SpaceGameplay spaceGameplay)
                        FLLog.Info("Screenshot", $"Capture state: {spaceGameplay.CaptureDiagnosticSummary()}");
                    FLLog.Info("Screenshot", $"Capturing first space-game frame to {screenshotPath}");
                    Screenshot(screenshotPath);
                }
                catch (Exception e)
                {
                    FLLog.Error("Screenshot", $"Could not prepare first space-game frame capture: {e.Message}");
                }
                finally
                {
                    if (drawnState is SpaceGameplay spaceGameplay)
                        spaceGameplay.ResumeAfterCapture();
                    CompleteDeterministicCapture();
                }
            }
			if (shadowAbReady && shadowAbCaptureStage < 5 &&
				(shadowAbCaptureStage > 0 || ++shadowAbCaptureDelay >= 120))
			{
				if (shadowAbCaptureStage == 0)
					shadowAbOriginalShadows = Config.Settings.RenderShadows;
				var suffix = shadowAbCaptureStage switch
				{
					0 => "-on-a.png",
					1 => "-on-b.png",
					2 => "-off-a.png",
					3 => "-off-b.png",
					_ => "-on-final.png"
				};
				CaptureShadowAbFrame(shadowAbCapturePrefix + suffix, (SpaceGameplay)drawnState!);
				shadowAbCaptureStage++;
			}
			drawCallsPerFrame = VertexBuffer.TotalDrawcalls;
			VertexBuffer.TotalDrawcalls = 0;
        }

		private void CaptureShadowAbFrame(string path, SpaceGameplay spaceGameplay)
		{
			try
			{
				var directory = Path.GetDirectoryName(path);
				if (!string.IsNullOrEmpty(directory)) SDLIOStream.CreateDirectory(directory);
				FLLog.Info("Screenshot", $"Capturing paused shadow A/B frame to {path}; " +
					$"renderShadows={Config.Settings.RenderShadows}; shadowMap={spaceGameplay.ShadowMapStatus}");
				Screenshot(path);
			}
			catch (Exception e)
			{
				FLLog.Error("Screenshot", $"Could not capture paused shadow A/B frame: {e.Message}");
			}
		}

        private void FreelancerGame_ScreenshotSave(string? filename, int width, int height, Bgra8[] data)
		{
            if (filename is null)
            {
                return;
            }

			FLLog.Info("Screenshot", $"Read back {width}x{height} frame to {filename}");
			Screenshots.Save(filename, width, height, data, RenderContext.ReadbackIsBottomUp);
		}
    }
}
