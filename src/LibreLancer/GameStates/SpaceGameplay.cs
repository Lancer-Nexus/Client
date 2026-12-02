// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using LibreLancer.Client;
using LibreLancer.Client.Components;
using LibreLancer.Data.GameData;
using LibreLancer.Data.GameData.Items;
using LibreLancer.Data.GameData.World;
using LibreLancer.Data.Schema;
using LibreLancer.Data.Schema.Solar;
using LibreLancer.Fx;
using LibreLancer.Graphics;
using LibreLancer.Input;
using LibreLancer.Interface;
using LibreLancer.Media;
using LibreLancer.Net;
using LibreLancer.Render;
using LibreLancer.Render.Cameras;
using LibreLancer.Resources;
using LibreLancer.Sounds.VoiceLines;
using LibreLancer.Thn;
using AnmScript = LibreLancer.Utf.Anm.Script;
using LibreLancer.World;
using LibreLancer.World.Components;
using LibreLancer.World.Equipments;
using WattleScript.Interpreter;

namespace LibreLancer
{
    public partial class SpaceGameplay : GameState
    {
        private sealed record PendingJumpRingEffect(
            double StartTime,
            GameObject Gate,
            ResolvedFx Effect,
            Hardpoint Hardpoint);

        private StarSystem sys;
        public GameWorld world = null!;
        public FreelancerGame FlGame => Game;

        private SystemRenderer sysrender = null!;
        public GameObject player = null!;
        private ShipPhysicsComponent control = null!;
        private ShipSteeringComponent steering = null!;
        private ShipInputComponent shipInput = null!;
        private WeaponControlComponent weapons = null!;
        private CHealthComponent playerHealth = null!;
        public DirectiveRunnerComponent Directives = null!;
        public SelectedTargetComponent Selection = null!;
        private ContactList contactList = null!;

        private ChaseCamera _chaseCamera = null!;
        private TurretViewCamera _turretViewCamera = null!;
        private ICamera activeCamera = null!;
        private bool isTurretView = false;

        public float Velocity = 0f;
        private const float CRUISE_CAMERA_LAG_SPEED_BAND = 150f;
        private const float CRUISE_CAMERA_LAG_PER_BAND = 6f;
        private const float CRUISE_CAMERA_LAG_MAX = CRUISE_CAMERA_LAG_PER_BAND * 2f;
        private const float CRUISE_CAMERA_LAG_HALFLIFE = 0.18f;
        private float cruiseCameraLag = 0f;
        private float cruiseCameraLagVelocity = 0f;
        private Cursor cur_arrow = null!;
        private Cursor cur_cross = null!;
        private Cursor cur_reticle = null!;
        private Cursor current_cur = null!;
        private CGameSession session;
        private CPlayerCargoComponent cargo = null!;
        private bool loading = true;
        private enum EnvironmentalWarningState
        {
            Clear,
            Atmosphere,
            Radiation,
            SunCorona
        }
        private EnvironmentalWarningState environmentalWarningState;
        private bool environmentalWarningInitialized;
        private bool environmentalInAtmosphere;
        private bool atmosphereBurnActive;
        private AttachedEffect? atmosphereBurnEffect;
        private LoadingScreen? loader;
        public bool IsReadyForSpaceFrameCapture => !loading && player != null && Thn is not { Running: true };
        private readonly List<ParticleEffectRenderer> transientShipEffects = [];
        private ParticleEffectRenderer? previousSpaceDustRenderer;
        private ParticleEffectRenderer? currentSpaceDustRenderer;
        private string? currentSpaceDustName;
        private int previousSpaceDustMaxParticles;
        private int currentSpaceDustMaxParticles;
        private ParticleEffectRenderer? systemSpaceDustRenderer;
        private string? systemSpaceDustName;

        private sealed class SpaceDustEffectRenderer(ParticleEffect? effect, Func<ICamera> getCamera)
            : ParticleEffectRenderer(effect)
        {
            public override void Update(double time, Transform3D parentTransform)
            {
                var camera = getCamera();
                if (Matrix4x4.Invert(camera.View, out var cameraTransform))
                    parentTransform = Transform3D.FromMatrix(cameraTransform);
                base.Update(time, parentTransform);
            }
        }
        private SoundInstance? jumpTunnelSound;
        private double jumpTunnelSoundRemaining;
        private bool jumpTunnelStarted;
        private GateTunnelRenderer? gateTunnelRenderer;
        private double jumpSequenceElapsed;
        private readonly List<PendingJumpRingEffect> pendingJumpRingEffects = [];
        private readonly List<(GameObject Gate, ParticleEffectRenderer Renderer)> activeJumpRingEffects = [];
        private TradelaneEquipment? activeTradelaneEquipment;
        private ParticleEffectRenderer? tradelaneTravelRenderer;
        private SoundInstance? tradelaneTravelSound;
        public Cutscene? Thn;

        private bool pausemenu = false;
        private bool paused = false;
        private int nextObjectiveUpdate = 0;
        private bool objectiveObjectsDirty = true;

        private int updateStartDelay = -1;
        private double systemAnnouncementDelay = -1;
        private DockCameraInfo? dockCameraInfo = null;
        private bool fadeToRoom;
        public AutopilotComponent? pilotComponent = null;


        // Set to true when the mission system selection.Selected music on launch
        public bool RtcMusic = false;
        public bool RtcMusicOneShot = false;
        private bool musicTriggered = false;
        private Vector3 tractorOrigin;
        private bool canTractorAny;
        private bool canTractorAll;
        private float maxTractorDistance;

        private bool crosshairHit = false;
        private const float UserWaypointReachDistance = 100f;
        private GameObject? missionWaypoint;
        private GameObject? userWaypoint;
        private int userWaypointCounter;
        private const float WaypointSelectionStartSize = 52f;
        private const float ShipPickHalfSize = 12f;
        private const float LootPickHalfSize = 10f;
        private const float WaypointPickHalfSize = WaypointSelectionStartSize / 2f;
        private const float SolarPickHalfSize = 24f;
        private bool showPickRects = false;
        private const float WaypointSelectionEndSize = 150f;
        private const double WaypointSelectionAnimationDuration = 0.18;
        private int selectedWaypointAnimationObject;
        private double selectedWaypointAnimationStart;
        private double bestPathRecheckTimer;
        private TargetShipWireframe targetWireframe = new();
        private double accum = 0;
        // Avoid a catch-up spiral when a fixed world tick takes longer than its time budget.
        private const int MaxFixedUpdatesPerFrame = 1;
        private double nextSimulationOverloadWarning;

        private EnvironmentalWarningState GetEnvironmentalWarningState(out bool inAtmosphere)
        {
            var position = player.Transform.Position;
            inAtmosphere = world.InAtmosphere(position);
            var hasDamage = false;
            var inSunDeathZone = false;
            world.Zones?.ZonesAtPosition(position, zone =>
            {
                if (zone.Damage <= 0)
                    return;
                hasDamage = true;
                if (zone.Nickname.Contains("sun", StringComparison.OrdinalIgnoreCase) &&
                    zone.Nickname.Contains("death", StringComparison.OrdinalIgnoreCase))
                    inSunDeathZone = true;
            });

            if (inSunDeathZone)
                return EnvironmentalWarningState.SunCorona;
            if (inAtmosphere)
                return EnvironmentalWarningState.Atmosphere;
            return hasDamage ? EnvironmentalWarningState.Radiation : EnvironmentalWarningState.Clear;
        }

        private void UpdateEnvironmentalWarnings()
        {
            var current = GetEnvironmentalWarningState(out var inAtmosphere);
            if (!environmentalWarningInitialized)
            {
                environmentalWarningState = current;
                environmentalInAtmosphere = inAtmosphere;
                environmentalWarningInitialized = true;
                return;
            }

            if (environmentalWarningState == current)
            {
                environmentalInAtmosphere = inAtmosphere;
                return;
            }

            environmentalWarningState = current;
            var voiceLine = current switch
            {
                EnvironmentalWarningState.Atmosphere when !environmentalInAtmosphere =>
                    VoiceLines.NnVoice.EnteringAtmosphere,
                EnvironmentalWarningState.Radiation => VoiceLines.NnVoice.RadiationDamageDetected,
                EnvironmentalWarningState.SunCorona => VoiceLines.NnVoice.EnteringSunCorona,
                _ => 0U
            };
            environmentalInAtmosphere = inAtmosphere;
            if (voiceLine != 0)
                Game.Sound.PlayVoiceLine(VoiceLines.NnVoiceName, voiceLine);
        }

        private void UpdateAtmosphereBurn()
        {
            var inside = world.InAtmosphere(player.Transform.Position);
            if (inside)
            {
                if (atmosphereBurnActive)
                    return;

                var effect = Game.GameData.Items.Effects.Get("atmosphere_burn");
                if (effect == null)
                    return;

                Game.Sound.LoadSound(effect.Sound?.Nickname);
                var attachedEffect = new AttachedEffect(player, null,
                    new EffectEquipment { Effect = effect }, EquipmentType.LocalPlayer,
                    Game.ResourceManager, Game.Sound);
                player.AddChild(attachedEffect);
                atmosphereBurnEffect = attachedEffect;
                atmosphereBurnActive = true;
            }
            else
            {
                atmosphereBurnActive = false;
                if (atmosphereBurnEffect != null)
                {
                    player.RemoveChild(atmosphereBurnEffect);
                    atmosphereBurnEffect.OnRemoved();
                    atmosphereBurnEffect = null;
                }
            }
        }

        private static float GetSpaceDustZoneWeight(Zone zone, Vector3 position)
        {
            if (zone.Shape is not (ShapeKind.Sphere or ShapeKind.Ellipsoid))
                return 1f;

            // Retail returns a spatial zone weight. Until its exact edge formula is recovered,
            // use edge_fraction as a linear fade band at the outer edge of these zone shapes.
            var edgeFraction = zone.EdgeFraction;
            if (!float.IsFinite(edgeFraction) || edgeFraction <= 0)
                return 1f;

            var normalizedDistance = zone.ScaledDistance(position);
            if (!float.IsFinite(normalizedDistance))
                return 1f;

            edgeFraction = Math.Clamp(edgeFraction, 0f, 1f);
            var fadeStart = 1f - edgeFraction;
            var fade = Math.Clamp((normalizedDistance - fadeStart) / edgeFraction, 0f, 1f);
            return 1f - fade;
        }

        private ParticleEffectRenderer? CreateSpaceDustRenderer(string? effectName)
        {
            if (string.IsNullOrWhiteSpace(effectName) ||
                Game.GameData.Items.Effects.Get(effectName) is not { } effect)
                return null;

            var particle = effect.GetEffect(Game.ResourceManager);
            if (particle == null)
                return null;

            var renderer = new SpaceDustEffectRenderer(particle, GetCurrentCamera);
            player.ExtraRenderers.Add(renderer);
            return renderer;
        }

        private void RemoveSpaceDustRenderer(ParticleEffectRenderer? renderer)
        {
            if (renderer != null)
                player?.ExtraRenderers.Remove(renderer);
        }

        private void UpdateSpaceDust()
        {
            if (player == null)
                return;

            var dustDetail = Math.Clamp(Game.Config.Settings.SpaceDustDetail, 0f, 1f);
            if (dustDetail <= 0.75f)
            {
                RemoveSpaceDustRenderer(previousSpaceDustRenderer);
                RemoveSpaceDustRenderer(currentSpaceDustRenderer);
                previousSpaceDustRenderer = null;
                currentSpaceDustRenderer = null;
                currentSpaceDustName = null;
                previousSpaceDustMaxParticles = 0;
                currentSpaceDustMaxParticles = 0;

                var disabledSystemEffect = sys.Spacedust;
                if (!StringComparer.OrdinalIgnoreCase.Equals(systemSpaceDustName, disabledSystemEffect))
                {
                    RemoveSpaceDustRenderer(systemSpaceDustRenderer);
                    systemSpaceDustRenderer = CreateSpaceDustRenderer(disabledSystemEffect);
                    systemSpaceDustName = disabledSystemEffect;
                }
                if (systemSpaceDustRenderer != null)
                    systemSpaceDustRenderer.SParam =
                        GameSettings.GetSpaceDustSystemParticleCount(dustDetail) * 0.002f;
                return;
            }

            var position = GetCurrentCamera().Position;
            Zone? dustZone = null;
            if (world?.Zones is { } zones)
            {
                zones.ZonesAtPosition(position, zone =>
                {
                    if (string.IsNullOrWhiteSpace(zone.Spacedust))
                        return;

                    if (dustZone == null || zone.Sort > dustZone.Sort)
                        dustZone = zone;
                });
            }

            var effectName = dustZone?.Spacedust;
            var maxParticles = Math.Max(0, dustZone?.SpacedustMaxParticles ?? 0);
            var zoneWeight = dustZone == null ? 1f : GetSpaceDustZoneWeight(dustZone, position);

            if (!StringComparer.OrdinalIgnoreCase.Equals(currentSpaceDustName, effectName))
            {
                RemoveSpaceDustRenderer(previousSpaceDustRenderer);
                previousSpaceDustRenderer = currentSpaceDustRenderer;
                previousSpaceDustMaxParticles = currentSpaceDustMaxParticles;
                currentSpaceDustName = effectName;
                currentSpaceDustMaxParticles = maxParticles;
                currentSpaceDustRenderer = CreateSpaceDustRenderer(effectName);
            }
            else
            {
                currentSpaceDustMaxParticles = maxParticles;
            }

            if (previousSpaceDustRenderer != null)
            {
                previousSpaceDustRenderer.SParam = previousSpaceDustMaxParticles * 0.002f * (1f - zoneWeight);
                if (previousSpaceDustRenderer.SParam <= 1e-5f)
                {
                    RemoveSpaceDustRenderer(previousSpaceDustRenderer);
                    previousSpaceDustRenderer = null;
                    previousSpaceDustMaxParticles = 0;
                }
            }

            if (currentSpaceDustRenderer != null)
                currentSpaceDustRenderer.SParam = currentSpaceDustMaxParticles * 0.002f * zoneWeight;

            // Retail updates the system-level effect independently of the active
            // property-filtered zone effect; both can be visible at once.
            var systemEffectName = sys.Spacedust;
            if (!StringComparer.OrdinalIgnoreCase.Equals(systemSpaceDustName, systemEffectName))
            {
                RemoveSpaceDustRenderer(systemSpaceDustRenderer);
                systemSpaceDustRenderer = CreateSpaceDustRenderer(systemEffectName);
                systemSpaceDustName = systemEffectName;
            }

            if (systemSpaceDustRenderer != null)
                systemSpaceDustRenderer.SParam =
                    GameSettings.GetSpaceDustSystemParticleCount(dustDetail) * 0.002f;
        }

        public bool Dead = false;
        private readonly MouseTargetingGesture mouseTargeting = new();
        private bool mouseFlight = false;

        public SpaceGameplay(FreelancerGame g, CGameSession session) : base(g)
        {
            FLLog.Info("Game", "Entering system " + session.PlayerSystem);
            g.ResourceManager.ClearTextures(); // Do before loading things
            g.ResourceManager.ClearMeshes();
            Game.Ui.MeshDisposeVersion++;
            this.session = session;
            sys = g.GameData.Items.Systems.Get(session.PlayerSystem)!;
            CreateHud();
            nextObjectiveUpdate = session.CurrentObjective.Ids;
            session.ObjectiveUpdated = () =>
            {
                nextObjectiveUpdate = session.CurrentObjective.Ids;
                objectiveObjectsDirty = true;
                UpdateObjectiveRoute();
            };
            session.OnUpdateInventory = session.OnUpdatePlayerShip = null; // we should clear these handlers better
            loader = new LoadingScreen(g, g.GameData.LoadSystemResources(sys)!);
            loader.Init();
        }

        private void FinishLoad()
        {
            Game.Saves.Selected = -1;
            // Set up player object + camera
            player = new GameObject(session.PlayerShip!, Game.ResourceManager, true, true)
            {
                Nickname = "player",
                NetID = session.PlayerNetID
            };

            control = new ShipPhysicsComponent(player, session.PlayerShip!);
            shipInput = new ShipInputComponent(player) { BankLimit = session.PlayerShip!.MaxBankAngle };
            weapons = new WeaponControlComponent(player);
            pilotComponent = new AutopilotComponent(player) { LocalPlayer = true };
            steering = new ShipSteeringComponent(player);
            Selection = new SelectedTargetComponent(player);
            targetWireframe.PartSelected = part => Selection.SelectedPart = part;
            Directives = new DirectiveRunnerComponent(player);
            player.AddComponent(Selection);

            // Order components in terms of inputs (very important)
            player.AddComponent(pilotComponent);
            player.AddComponent(shipInput);

            // takes input from pilot and shipinput
            player.AddComponent(steering);

            // takes input from steering
            player.AddComponent(control);
            player.AddComponent(weapons);
            player.AddComponent(new CExplosionComponent(player, session.PlayerShip.Explosion!));

            cargo = new CPlayerCargoComponent(player, session);
            player.AddComponent(cargo);
            player.AddComponent(Directives);

            FLLog.Debug("Client", $"Spawning self with rotation {session.PlayerOrientation}");
            player.SetTransform(new Transform3D(session.PlayerPosition, session.PlayerOrientation));
            playerHealth = new CHealthComponent(player)
            {
                MaxHealth = session.PlayerShip.Hitpoints,
                CurrentHealth = session.PlayerShip.Hitpoints
            };

            player.AddComponent(playerHealth);
            player.AddComponent(new CLocalPlayerComponent(player, session));
            player.Flags |= GameObjectFlags.Player;

            if (session.PlayerShip.Mass < 0)
            {
                FLLog.Error("Ship", "Mass < 0");
            }

            foreach (var equipment in session.Items.Where(x =>
                         !string.IsNullOrEmpty(x.Hardpoint) || x.Equipment is PowerEquipment))
            {
                EquipmentObjectManager.InstantiateEquipment(player, Game.ResourceManager, Game.Sound,
                    EquipmentType.LocalPlayer, equipment.Hardpoint, equipment.Equipment!);
            }

            foreach (var part in session.PlayerDestroyedParts)
            {
                player.DisableCmpPart(part, null, Game.ResourceManager, out _);
            }

            player.ResolveReferences();

            if (player.CoreEquipment.Power == null)
            {
                var receivedEquipment = string.Join(", ", session.Items.Select(x =>
                    $"{x.Equipment?.Nickname ?? "<unresolved>"}@{x.Hardpoint ?? "<none>"}:{x.Equipment?.GetType().Name ?? "<unresolved>"}"));
                FLLog.Error("Client", $"No powercore component after mounting player equipment. Ship: {session.PlayerShip.Nickname}; received equipment: {receivedEquipment}");
                session.QuitToMenu();
                return;
            }

            _chaseCamera = new ChaseCamera(Game.RenderContext.CurrentViewport, Game.GameData.Items.Ini.Cameras);
            _turretViewCamera =
                new TurretViewCamera(Game.RenderContext.CurrentViewport, Game.GameData.Items.Ini.Cameras)
                {
                    CameraOffset = new Vector3(0, 0, 2 * player.Model!.RigidModel.GetRadius())
                };

            _chaseCamera.ChasePosition = session.PlayerPosition;
            _chaseCamera.ChaseOrientation = Matrix4x4.CreateFromQuaternion(player.Transform.Orientation);
            var offset = session.PlayerShip.ChaseOffset;

            _chaseCamera.DesiredPositionOffset = offset;

            if (session.PlayerShip.CameraHorizontalTurnAngle > 0)
            {
                _chaseCamera.HorizontalTurnAngle = session.PlayerShip.CameraHorizontalTurnAngle;
            }

            if (session.PlayerShip.CameraVerticalTurnUpAngle > 0)
            {
                _chaseCamera.VerticalTurnUpAngle = session.PlayerShip.CameraVerticalTurnUpAngle;
            }

            if (session.PlayerShip.CameraVerticalTurnDownAngle > 0)
            {
                _chaseCamera.VerticalTurnDownAngle = session.PlayerShip.CameraVerticalTurnDownAngle;
            }

            _chaseCamera.Reset();

            activeCamera = _chaseCamera;

            sysrender = new SystemRenderer(_chaseCamera, Game.ResourceManager, Game);
            sysrender.ZOverride = true; // Draw all with regular Z
            world = new GameWorld(sysrender, Game.Sound, Game.ResourceManager, () => session.WorldTime);
            // Game.GameData.PreloadObjects(session.Preloads);
            world.LoadSystem(sys, Game.ResourceManager, Game.Sound);
            session.WorldReady();
            world.AddObject(player);
            player.Register(world);
            world.Projectiles.Player = player; // For sending projectile spawns over the network
            StartJumpArrival();
            RefreshActiveUserWaypoint(false);
            UpdateObjectiveRoute();
            cur_arrow = Game.ResourceManager.GetCursor("arrow")!;
            cur_cross = Game.ResourceManager.GetCursor("cross")!;
            cur_reticle = Game.ResourceManager.GetCursor("fire_neutral")!;
            current_cur = cur_cross;
            Game.Keyboard.TextInput += Game_TextInput;
            Game.Keyboard.KeyDown += Keyboard_KeyDown;
            Game.Mouse.MouseDown += Mouse_MouseDown;
            Game.Mouse.MouseUp += Mouse_MouseUp;
            pilotComponent.BehaviorChanged += BehaviorChanged;
            Game.Sound.ResetListenerVelocity();
            contactList = new ContactList(this);
            ui.OpenScene("hud");
            FadeIn(0.5, 0.5);
            if (session.ConsumeSystemEntryAnnouncement())
                systemAnnouncementDelay = 5;
            GC.Collect();
            updateStartDelay = 3;
            if (Game.PauseAfterSpaceLoad && !session.Multiplayer && !Game.DeterministicSpaceFrameCapture)
            {
                paused = true;
                session.Pause();
                FLLog.Info("Game", "Paused standalone simulation after space load");
            }
        }

        public override void OnSettingsChanged() =>
            sysrender.Settings = Game.Config.Settings;

        public string ShadowMapStatus => sysrender.ShadowMapStatus;

        private bool CanRecharge()
        {
            var first = cargo.FirstOf<ShieldBatteryEquipment>();

            if (first == null)
            {
                return false;
            }

            var shield = player.CoreEquipment.Shield;

            if (shield == null)
            {
                return false;
            }

            if (shield.Equipment.Def.MaxCapacity - shield.ShieldHealth < 100)
            {
                return false;
            }

            return true;
        }

        private void UseShieldBatteries()
        {
            if (CanRecharge())
            {
                session.SpaceRpc.UseShieldBatteries();
                Game.Sound.PlayOneShot("ui_use_shield_battery_success");
            }
            else
            {
                Game.Sound.PlayOneShot("ui_use_shield_battery_failure");
            }
        }

        private bool CanRepair()
        {
            var first = cargo.FirstOf<RepairKitEquipment>();

            if (first == null)
            {
                return false;
            }

            if (playerHealth.MaxHealth - playerHealth.CurrentHealth < 100)
            {
                return false;
            }

            return true;
        }

        private void UseRepairKits()
        {
            if (CanRepair())
            {
                session.SpaceRpc.UseRepairKits();
                Game.Sound.PlayOneShot("ui_use_nanobots_success");
            }
            else
            {
                Game.Sound.PlayOneShot("ui_use_nanobots_failure");
            }
        }

        protected override void OnActionDown(InputAction obj)
        {
            if (ui.KeyboardGrabbed)
            {
                return;
            }

            switch (obj)
            {
                case InputAction.USER_CRUISE:
                    steering.Cruise = !steering.Cruise;
                    steering.EngineKill = false;
                    break;
                case InputAction.USER_MANEUVER_DOCK:
                    ManeuverSelect("Dock");
                    break;
                case InputAction.USER_MANEUVER_GOTO:
                    ManeuverSelect("Goto");
                    break;
                case InputAction.USER_SCREEN_SHOT:
                    Game.Screenshots.TakeScreenshot();
                    break;
                case InputAction.USER_FULLSCREEN:
                    Game.SetFullScreen(!Game.IsFullScreen);
                    break;
                case InputAction.USER_REPAIR_HEALTH:
                    UseRepairKits();
                    break;
                case InputAction.USER_REPAIR_SHIELD:
                    UseShieldBatteries();
                    break;
                case InputAction.USER_CHAT:
                    ui.ChatboxEvent();
                    break;
                case InputAction.USER_TRACTOR_BEAM:
                    {
                        TractorSelected();
                        break;
                    }
                case InputAction.USER_COLLECT_LOOT:
                    {
                        TractorAll();
                        break;
                    }
            }
        }

        private RepAttitude GetRepToPlayer(GameObject obj)
        {
            if ((obj.Flags & GameObjectFlags.Friendly) == GameObjectFlags.Friendly)
            {
                return RepAttitude.Friendly;
            }

            if ((obj.Flags & GameObjectFlags.Neutral) == GameObjectFlags.Neutral)
            {
                return RepAttitude.Neutral;
            }

            if ((obj.Flags & GameObjectFlags.Hostile) == GameObjectFlags.Hostile)
            {
                return RepAttitude.Hostile;
            }

            if (obj.SystemObject == null)
            {
                return RepAttitude.Neutral;
            }

            var rep = session.PlayerReputations.GetReputation(obj.SystemObject.Reputation);

            return rep switch
            {
                <= Faction.HostileThreshold => RepAttitude.Hostile,
                >= Faction.FriendlyThreshold => RepAttitude.Friendly,
                _ => RepAttitude.Neutral
            };

        }

        [WattleScriptUserData]
        public class ContactList : IContactListData
        {
            private readonly record struct Contact(
                GameObject Obj,
                float Distance,
                string DistanceString,
                string Label,
                ContactIcon Icon);

            private Contact[] Contacts = [];
            private SpaceGameplay game = null!;
            private Vector3 playerPos;
            private Func<GameObject, bool> contactFilter;
            private double timer = 0;
            private GameObject? lastSelected = null;

            private const double UpdateInterval = 1.0; // 1 second

            public ContactList()
            {
                contactFilter = AllFilter;
            }

            private string FormatDistance(float distance)
            {
                if (distance < 1000)
                {
                    return $"{(int)distance}";
                }
                else if (distance < 10000)
                {
                    return $"{distance / 1000:F1}k";
                }
                else if (distance < 90000)
                {
                    return $"{((int)distance) / 1000}k";
                }
                else
                {
                    return "FAR";
                }
            }

            private Contact GetContact(GameObject obj)
            {
                var distance = Vector3.Distance(playerPos, obj.Transform.Position);
                var name = obj.Name?.GetName(game.Game.GameData, playerPos);

                ContactIcon icon = ContactIcon.WeaponPlatform;
                if (obj.SystemObject != null)
                {
                    icon = obj.SystemObject.Archetype?.Type switch
                    {
                        ArchetypeType.airlock_gate => ContactIcon.Jumpgate,
                        ArchetypeType.jump_gate => ContactIcon.Jumpgate,
                        ArchetypeType.jump_hole => ContactIcon.Jumpgate,
                        ArchetypeType.jumphole => ContactIcon.Jumpgate,
                        ArchetypeType.destroyable_depot => ContactIcon.LootableDepot,
                        ArchetypeType.planet => ContactIcon.Planet,
                        ArchetypeType.tradelane_ring => ContactIcon.Tradelane,
                        ArchetypeType.station => ContactIcon.Station,
                        ArchetypeType.docking_ring => ContactIcon.Station,
                        _ => ContactIcon.WeaponPlatform
                    };
                }
                else if (obj.Kind == GameObjectKind.Waypoint)
                {
                    icon = ContactIcon.Waypoint;
                }
                else if (obj.Kind == GameObjectKind.Loot)
                {
                    icon = ContactIcon.Loot;
                }
                else if (obj.Kind == GameObjectKind.Ship)
                {
                    icon = obj.NetID > 0 ? ContactIcon.OtherPlayer : ContactIcon.Ship;
                }

                if (obj.Kind != GameObjectKind.Ship || !obj.TryGetComponent<CFactionComponent>(out var fac))
                {
                    return new Contact(obj, distance, FormatDistance(distance), name ?? "-", icon);
                }

                var fn = game.Game.GameData.GetString(fac.Faction.IdsShortName);

                if (!string.IsNullOrWhiteSpace(fn))
                {
                    name = $"{fn} - {name}";
                }

                return new Contact(obj, distance, FormatDistance(distance), name ?? "-", icon);
            }

            private bool AllFilter(GameObject o) => true;
            private bool ShipFilter(GameObject o) => o.Kind == GameObjectKind.Ship;
            private bool StationFilter(GameObject o) => o.Kind == GameObjectKind.Solar;

            private bool LootFilter(GameObject o) => o.Kind == GameObjectKind.Loot;

            private bool ImportantFilter(GameObject o)
            {
                return game.Selection.Selected == o ||
                       (o.Flags & GameObjectFlags.Important) == GameObjectFlags.Important ||
                       o.NetID > 0 || // remote player
                       o.Kind == GameObjectKind.Waypoint ||
                       game.GetRepToPlayer(o) == RepAttitude.Hostile;
            }

            public void SetFilter(string filter)
            {
                contactFilter = AllFilter;

                switch (filter)
                {
                    case "important":
                        contactFilter = ImportantFilter;
                        break;
                    case "ship":
                        contactFilter = ShipFilter;
                        break;
                    case "station":
                        contactFilter = StationFilter;
                        break;
                    case "loot":
                        contactFilter = LootFilter;
                        break;
                    case "all":
                        break;
                    default:
                        FLLog.Warning("Ui", $"Unknown contact list filter {filter}, defaulting to all");
                        break;
                }
                UpdateList();
            }

            public void Update(double delta)
            {
                timer -= delta;
                if (timer <= 0 ||
                    lastSelected != game.Selection.Selected ||
                    Contacts.Any(x => (x.Obj.Flags & GameObjectFlags.Exists) == 0))
                {
                    UpdateList();
                }
            }

            void UpdateList()
            {
                playerPos = game.player.Transform.Position;
                Contacts = game.world.Objects.Where(game.IsContact)
                    .Where(contactFilter)
                    .Select(GetContact)
                    .OrderBy(x => x.Distance).ToArray();
                lastSelected = game.Selection.Selected;
                timer = UpdateInterval;
            }

            public ContactList(SpaceGameplay game) : this()
            {
                this.game = game;
            }

            public int Count => Contacts.Length;

            public bool IsSelected(int index)
            {
                return game.Selection.Selected == Contacts[index].Obj;
            }

            public void SelectIndex(int index)
            {
                game.Selection.Selected = Contacts[index].Obj;
            }

            public string GetLabel(int index)
            {
                return Contacts[index].Label;
            }

            public string GetDistanceString(int index)
            {
                return Contacts[index].DistanceString;
            }

            public RepAttitude GetAttitude(int index)
            {
                return game.GetRepToPlayer(Contacts[index].Obj);
            }

            public ContactIcon GetIcon(int index) => Contacts[index].Icon;

            public bool IsWaypoint(int index)
            {
                return Contacts[index].Obj.Kind == GameObjectKind.Waypoint;
            }
        }

        public class WidgetTemplate
        {
            public UiWidget Template;
            public Closure Callback;

            public WidgetTemplate(UiWidget template, Closure cb)
            {
                Template = template;
                Callback = cb;
            }

            public void Draw(UiContext context,
                double delta,
                DrawList2D drawList,
                RectangleF canvasRectangle,
                float x, float y, params object[] args)
            {
                Callback?.Call(args);
                Template.X = x;
                Template.Y = y;
                Template.OnLayout(context, new Layout(canvasRectangle), delta);
                Template.Update(context, delta);
                Template.Render(context, delta, drawList);
            }
        }

        private int frameCount = 0;

        private void BehaviorChanged(AutopilotBehaviors newBehavior, AutopilotBehaviors oldBehavior)
        {
            FLLog.Debug("Player", $"Behavior swap new: {newBehavior} old: {oldBehavior}");
            uiApi.SetManeuver(newBehavior switch
            {
                AutopilotBehaviors.Dock => "Dock",
                AutopilotBehaviors.Formation => "Formation",
                AutopilotBehaviors.Goto => "Goto",
                _ => "FreeFlight"
            });

            if (newBehavior != AutopilotBehaviors.Formation &&
                player.Formation != null &&
                player.Formation.LeadShip != player)
            {
                session.SpaceRpc.LeaveFormation();
            }

            if (oldBehavior == AutopilotBehaviors.Undock)
            {
                shipInput.Throttle = 1;
                systemAnnouncementDelay = 5;
            }
        }

        public void SetDockCam(DockCameraInfo info)
        {
            this.dockCameraInfo = info;
        }

        public void FadeToRoom(Action changeState)
        {
            FadeOut(0.5, changeState);
        }

        public bool ShouldFadeToRoom => fadeToRoom;

        protected override void OnUnload()
        {
            Game.Keyboard.TextInput -= Game_TextInput;
            Game.Keyboard.KeyDown -= Keyboard_KeyDown;
            Game.Mouse.MouseDown -= Mouse_MouseDown;
            foreach (var effect in transientShipEffects)
                player?.ExtraRenderers.Remove(effect);
            transientShipEffects.Clear();
            RemoveSpaceDustRenderer(previousSpaceDustRenderer);
            RemoveSpaceDustRenderer(currentSpaceDustRenderer);
            previousSpaceDustRenderer = null;
            currentSpaceDustRenderer = null;
            StopAtmosphereBurn();
            if (gateTunnelRenderer != null)
            {
                player?.ExtraRenderers.Remove(gateTunnelRenderer);
                gateTunnelRenderer.Dispose();
                gateTunnelRenderer = null;
            }
            jumpTunnelSound?.Stop();
            jumpTunnelSound = null;
            foreach (var (gate, renderer) in activeJumpRingEffects)
                gate.ExtraRenderers.Remove(renderer);
            activeJumpRingEffects.Clear();
            pendingJumpRingEffects.Clear();
            StopTradelaneEffects(null);
            sysrender?.Dispose();
            world?.Dispose();
        }

        private void StopAtmosphereBurn()
        {
            atmosphereBurnActive = false;
            if (atmosphereBurnEffect == null)
                return;
            player?.RemoveChild(atmosphereBurnEffect);
            atmosphereBurnEffect.OnRemoved();
            atmosphereBurnEffect = null;
        }

        private (ParticleEffectRenderer? Renderer, SoundInstance? Sound)
            AttachShipEffect(
                ResolvedFx? effect,
                bool loopSound = false,
            bool playSound = true)
        {
            if (effect == null)
                return (null, null);

            var particle = effect.GetEffect(Game.ResourceManager);
            var renderer = particle == null
                ? null
                : new ParticleEffectRenderer(particle);
            if (renderer != null)
            {
                renderer.SetEffectLight(effect.DynamicLightAnimation, effect.LightRadius,
                    effect.LightTimeScale);
                player.ExtraRenderers.Add(renderer);
            }

            SoundInstance? sound = null;
            if (playSound && effect.Sound != null)
            {
                sound = Game.Sound.GetInstance(effect.Sound.Nickname, 0, -1, -1, null);
                sound?.Play(loopSound);
            }

            return (renderer, sound);
        }

        private void AttachTransientShipEffect(ResolvedFx? effect)
        {
            var attached = AttachShipEffect(effect);
            if (attached.Renderer != null)
                transientShipEffects.Add(attached.Renderer);
        }

        public void StartJumpTunnel(string targetSystem)
        {
            if (jumpTunnelStarted || player == null || world == null || !Game.Config.Settings.RenderJumpGateEffects)
                return;
            jumpTunnelStarted = true;

            var sourceGate = world.Objects
                .Where(x => x.SystemObject?.Dock is { Kind: DockKinds.Jump, Target: not null } dock &&
                            dock.Target.Equals(targetSystem, StringComparison.OrdinalIgnoreCase) &&
                            x.SystemObject.JumpEffectData != null)
                .OrderBy(x => Vector3.DistanceSquared(x.Transform.Position, player.Transform.Position))
                .FirstOrDefault();
            var jumpEffect = sourceGate?.SystemObject?.JumpEffectData;
            if (sourceGate == null || jumpEffect == null)
            {
                FLLog.Debug("Jump", $"No configured jump effect profile for destination {targetSystem}");
                return;
            }

            session.SetPendingJumpArrival(session.PlayerSystem, targetSystem, jumpEffect,
                sourceGate.SystemObject.GateTunnelData);
            jumpSequenceElapsed = 0;
            ScheduleJumpRingEffects(sourceGate, jumpEffect);
            StartGateTunnelRenderer(sourceGate.SystemObject.GateTunnelData, jumpEffect, outbound: true);
            var tunnelEffectName = jumpEffect?.JumpTunnelEffect;
            if (tunnelEffectName == null)
            {
                FLLog.Debug("Jump", $"No configured jump tunnel interior effect for destination {targetSystem}");
                return;
            }

            var effect = Game.GameData.Items.Effects.Get(tunnelEffectName);
            if (effect == null)
            {
                FLLog.Warning("Jump", $"Jump tunnel effect '{tunnelEffectName}' was not found");
                return;
            }

            var attached = AttachShipEffect(effect, loopSound: true);
            if (attached.Renderer != null)
                transientShipEffects.Add(attached.Renderer);
            jumpTunnelSound = attached.Sound;
            jumpTunnelSoundRemaining = Math.Max(0.1,
                jumpEffect!.JumpOutTime + jumpEffect.JumpOutTunnelTime);
        }

        private void StartGateTunnelRenderer(LibreLancer.Data.Schema.Effects.GateTunnel? tunnel,
            LibreLancer.Data.Schema.Effects.JumpGateEffect profile, bool outbound)
        {
            if (tunnel == null || player == null || !Game.Config.Settings.RenderJumpGateEffects)
                return;
            if (gateTunnelRenderer != null)
            {
                player.ExtraRenderers.Remove(gateTunnelRenderer);
                gateTunnelRenderer.Dispose();
            }
            var fadeIn = outbound ? profile.JumpOutTime : 0.25;
            var fadeOut = outbound ? 0.5 : profile.JumpInTime;
            var duration = outbound
                ? profile.JumpOutTime + profile.JumpOutTunnelTime
                : profile.JumpInTunnelTime + profile.JumpInTime;
            gateTunnelRenderer = new GateTunnelRenderer(Game.RenderContext, Game.ResourceManager,
                tunnel, duration, fadeIn, fadeOut);
            player.ExtraRenderers.Add(gateTunnelRenderer);
        }

        private void StartJumpArrival()
        {
            if (!session.TryConsumeJumpArrival(session.PlayerSystem, out var sourceSystem,
                    out var storedProfile, out var storedTunnel))
                return;

            var arrivalGate = world.Objects
                .Where(x => x.SystemObject?.Dock is { Kind: DockKinds.Jump, Target: not null } dock &&
                            dock.Target.Equals(sourceSystem, StringComparison.OrdinalIgnoreCase) &&
                            x.SystemObject.JumpEffectData != null)
                .OrderBy(x => Vector3.DistanceSquared(x.Transform.Position, player.Transform.Position))
                .FirstOrDefault();
            var profile = arrivalGate?.SystemObject?.JumpEffectData ?? storedProfile;
            var tunnel = arrivalGate?.SystemObject?.GateTunnelData ?? storedTunnel;
            if (profile == null)
                return;

            jumpSequenceElapsed = 0;
            if (arrivalGate != null && Game.Config.Settings.RenderJumpGateEffects)
                ScheduleJumpRingEffects(arrivalGate, profile);
            StartGateTunnelRenderer(tunnel, profile, outbound: false);
            if (profile.JumpTunnelEffect is { } effectName &&
                Game.GameData.Items.Effects.Get(effectName) is { } effect)
            {
                var attached = AttachShipEffect(effect, loopSound: true);
                if (attached.Renderer != null)
                    transientShipEffects.Add(attached.Renderer);
                jumpTunnelSound = attached.Sound;
                jumpTunnelSoundRemaining = Math.Max(0.1, profile.JumpInTunnelTime + profile.JumpInTime);
            }
        }

        private void ScheduleJumpRingEffects(GameObject gate, LibreLancer.Data.Schema.Effects.JumpGateEffect profile)
        {
            var effects = profile.GlowRingEffects ?? Array.Empty<string>();
            var hardpoints = profile.GlowRingHardpoints ?? Array.Empty<string>();
            if (effects.Length != hardpoints.Length)
                FLLog.Warning("Jump", $"Jump gate profile '{profile.Nickname}' has {effects.Length} ring effects but {hardpoints.Length} hardpoints");
            if (profile.GlowCreateTimes != null && profile.GlowCreateTimes.Length != effects.Length)
                FLLog.Warning("Jump", $"Jump gate profile '{profile.Nickname}' has {profile.GlowCreateTimes.Length} ring times for {effects.Length} effects");
            var count = Math.Min(effects.Length, hardpoints.Length);
            for (var i = 0; i < count; i++)
            {
                var effect = Game.GameData.Items.Effects.Get(effects[i]);
                if (effect == null)
                {
                    FLLog.Warning("Jump", $"Jump gate ring effect '{effects[i]}' was not found");
                    continue;
                }

                var hardpoint = gate.GetHardpoint(hardpoints[i]);
                if (hardpoint == null)
                {
                    FLLog.Warning("Jump", $"Jump gate hardpoint '{hardpoints[i]}' was not found on {gate.Nickname}");
                    continue;
                }

                var configuredTime = profile.GlowCreateTimes != null && i < profile.GlowCreateTimes.Length
                    ? profile.GlowCreateTimes[i]
                    : 0f;
                var startTime = float.IsFinite(configuredTime) ? Math.Max(0, configuredTime) : 0;
                pendingJumpRingEffects.Add(new PendingJumpRingEffect(startTime, gate, effect, hardpoint));
            }

            pendingJumpRingEffects.Sort((a, b) => a.StartTime.CompareTo(b.StartTime));
        }

        private void StartPendingJumpRingEffects(double delta)
        {
            jumpSequenceElapsed += delta;
            while (pendingJumpRingEffects.Count > 0 &&
                   pendingJumpRingEffects[0].StartTime <= jumpSequenceElapsed)
            {
                var pending = pendingJumpRingEffects[0];
                pendingJumpRingEffects.RemoveAt(0);
                var particles = pending.Effect.GetEffect(Game.ResourceManager);
                if (particles == null)
                    continue;

                var renderer = new ParticleEffectRenderer(particles) { Attachment = pending.Hardpoint };
                renderer.SetEffectLight(pending.Effect.DynamicLightAnimation,
                    pending.Effect.LightRadius, pending.Effect.LightTimeScale);
                pending.Gate.ExtraRenderers.Add(renderer);
                activeJumpRingEffects.Add((pending.Gate, renderer));
                if (pending.Effect.Sound != null)
                {
                    var sound = Game.Sound.GetInstance(pending.Effect.Sound.Nickname, 0, -1, -1,
                        pending.Gate.Transform.Position);
                    sound?.Play();
                }
            }
        }

        private TradelaneEquipment? GetTradelaneEquipment(ObjNetId ring)
        {
            var obj = world.GetObject(ring);
            if (obj?.TryFindEquipment<Tradelane>(out var lane) ?? false)
                return lane.Equipment;

            var fromLoadout = obj?.SystemObject?.Loadout?.Items
                .Select(x => x.Equipment)
                .OfType<TradelaneEquipment>()
                .FirstOrDefault();
            return fromLoadout ??
                   Game.GameData.Items.Equipment.Get("basic_trade_lane_eq")
                       as TradelaneEquipment;
        }

        private void StopTradelaneEffects(ResolvedFx? endEffect)
        {
            if (tradelaneTravelRenderer != null)
            {
                player?.ExtraRenderers.Remove(tradelaneTravelRenderer);
                tradelaneTravelRenderer = null;
            }
            tradelaneTravelSound?.Stop();
            tradelaneTravelSound = null;
            activeTradelaneEquipment = null;
            if (endEffect != null && player != null)
                AttachTransientShipEffect(endEffect);
        }

        private void UpdateTransientShipEffects(double delta)
        {
            if (gateTunnelRenderer != null &&
                (!Game.Config.Settings.RenderJumpGateEffects || gateTunnelRenderer.Finished))
            {
                player?.ExtraRenderers.Remove(gateTunnelRenderer);
                gateTunnelRenderer.Dispose();
                gateTunnelRenderer = null;
            }

            StartPendingJumpRingEffects(delta);
            if (jumpTunnelSound != null)
            {
                jumpTunnelSoundRemaining -= delta;
                if (jumpTunnelSoundRemaining <= 0)
                {
                    jumpTunnelSound.Stop();
                    jumpTunnelSound = null;
                }
            }

            for (var i = transientShipEffects.Count - 1; i >= 0; i--)
            {
                if (!transientShipEffects[i].Finished)
                    continue;
                player.ExtraRenderers.Remove(transientShipEffects[i]);
                transientShipEffects.RemoveAt(i);
            }

            for (var i = activeJumpRingEffects.Count - 1; i >= 0; i--)
            {
                var (gate, renderer) = activeJumpRingEffects[i];
                if (!renderer.Finished)
                    continue;
                gate.ExtraRenderers.Remove(renderer);
                activeJumpRingEffects.RemoveAt(i);
            }
        }

        private void Keyboard_KeyDown(KeyEventArgs e)
        {
            if (e.Key == Keys.F9 && Game.Debug.TryStartManualProfileCapture(paused))
                return;

            var armedProfileCapture = Game.Config.Settings.RenderProfileCapture &&
                                      Game.Config.Settings.RenderProfileCaptureManualStart;
            if (armedProfileCapture && e.Key == Keys.F1 && !pausemenu)
            {
                pausemenu = true;
                if (!session.Multiplayer)
                    paused = true;
                session.Pause();
                ui.Event("Pause");
                return;
            }

            if (ui.KeyboardGrabbed)
            {
                ui.OnKeyDown(e.Key, (e.Modifiers & KeyModifiers.Control) != 0);
            }
            else if (e.Key == Keys.Escape && ui.WantsEscape())
            {
                ui.OnEscapePressed();
            }
            else
            {
                if (!pausemenu && e.Key == Keys.F1)
                {
                    pausemenu = true;

                    if (!session.Multiplayer)
                    {
                        paused = true;
                    }

                    session.Pause();
                    ui.Event("Pause");
                }
                if (e.Key == Keys.R && (e.Modifiers & KeyModifiers.Control) != 0)
                {
                    world.RenderAutopilotDebug = !world.RenderAutopilotDebug;
#if DEBUG
                    world.RenderDebugPoints = world.RenderAutopilotDebug;
#endif
                }
            }
        }

        private void Game_TextInput(string text)
        {
            ui.OnTextEntry(text);
        }

        private bool ManeuverSelect(string e)
        {
            if (!session.IsManeuverEnabled(e))
                return false;

            switch (e)
            {
                case "FreeFlight":
                    if (session.InTradelane)
                    {
                        session.SpaceRpc.ExitTradelane();
                    }

                    pilotComponent!.Cancel();
                    return true;
                case "Dock":
                    if (Selection.Selected == null)
                    {
                        return false;
                    }

                    if (!Selection.Selected.TryGetComponent<DockInfoComponent>(out var dock))
                    {
                        return false;
                    }

                    if (!session.DockAllowed(Selection.Selected))
                    {
                        Game.Sound.PlayVoiceLine(VoiceLines.NnVoiceName, VoiceLines.NnVoice.DockingNotAllowed);
                        return false;
                    }

                    var tradelaneHardpoint = string.Empty;
                    if (dock.Action.Kind == DockKinds.Tradelane)
                    {
                        tradelaneHardpoint = dock.GetDockHardpoints(
                                player.PhysicsComponent!.Body.Position)
                            .FirstOrDefault()?.Name ?? string.Empty;
                    }

                    pilotComponent!.StartDock(
                        Selection.Selected,
                        GotoKind.Goto,
                        tradelaneHardpoint: tradelaneHardpoint);
                    var dockCam = dock.GetDockCamera(0);
                    if (dockCam != null)
                    {
                        SetDockCam(dockCam);
                    }
                    session.RegisterRouteDock(Selection.Selected.NicknameCRC, sys.CRC);
                    session.SpaceRpc.RequestDock(Selection.Selected, tradelaneHardpoint);
                    return true;

                case "Goto":
                    if (Selection.Selected == null)
                    {
                        return false;
                    }

                    pilotComponent!.GotoObject(Selection.Selected, GotoKind.Goto);
                    return true;
                case "Formation":
                    session.SpaceRpc.EnterFormation(Selection.Selected!.NetID);
                    return true;
            }

            return false;
        }

        private void TimeDilatedUpdate(double delta)
        {
            accum += delta;
            double updateInterval = 1 / 60.0 * session.AdjustedInterval;
            var fixedUpdates = 0;

            while (accum >= updateInterval && fixedUpdates < MaxFixedUpdatesPerFrame)
            {
                accum -= updateInterval;
                fixedUpdates++;
                double FixedDelta = 1 / 60.0;

                world.Update(paused ? 0 : FixedDelta);
                UpdateTransientShipEffects(FixedDelta);
                if (session.Update(FixedDelta))
                {
                    return;
                }

                if (updateStartDelay == 0)
                {
                    session.GameplayUpdate(this, FixedDelta);

                    if (musicTriggered)
                    {
                        if (RtcMusicOneShot && !Game.Sound.MusicPlaying)
                        {
                            RtcMusic = false;
                            RtcMusicOneShot = false;
                            if (!string.IsNullOrWhiteSpace(sys.MusicSpace))
                                Game.Sound.PlayMusic(sys.MusicSpace!, 0);
                        }
                        continue;
                    }

                    if (!RtcMusic)
                    {
                        Game.Sound.PlayMusic(sys.MusicSpace!, 0);
                    }

                    musicTriggered = true;
                }
            }

            if (accum >= updateInterval)
            {
                var droppedTicks = (long)(accum / updateInterval);
                accum -= droppedTicks * updateInterval;
                Game.RecordDroppedSimulationTicks(droppedTicks);
                if (Game.TimerTick >= nextSimulationOverloadWarning)
                {
                    FLLog.Warning("Client", $"Simulation overload: dropped {droppedTicks} stale client simulation ticks to keep the game responsive.");
                    nextSimulationOverloadWarning = Game.TimerTick + 5.0;
                }
            }

            var fraction = accum / updateInterval;

            world.UpdateInterpolation((float)fraction);
            if (!Game.CaptureTimeFrozen && !Game.DeterministicCaptureWarmup)
                UpdateCamera(delta);
        }

        private LookAtCamera undockCamera = new()
        {
            ZRange = new(3f, 10000000f),
            GameFOV = true
        };

        private ICamera GetCurrentCamera()
        {
            if (Thn != null && Thn.Running)
            {
                return Thn.CameraHandle;
            }
            else if (UseDockCamera())
            {
                return undockCamera;
            }
            else
            {
                return activeCamera;
            }
        }

        private bool UseDockCamera()
        {
            var dockCameraActive = pilotComponent?.DockCameraActive == true;
            if (dockCameraActive && pilotComponent?.CurrentBehavior == AutopilotBehaviors.Dock)
                fadeToRoom = true;

            return dockCameraInfo != null &&
                   (pilotComponent?.CurrentBehavior == AutopilotBehaviors.Undock ||
                    dockCameraActive);
        }

        private bool IsSpecialCamera() => GetCurrentCamera() != activeCamera;

        private static float HalfLifeToDamping(float halfLife) =>
            2.7725887f / (halfLife + 1e-5f);

        private static void CriticalSpringDamper(
            ref float position,
            ref float velocity,
            float goal,
            float halfLife,
            float delta)
        {
            var y = HalfLifeToDamping(halfLife) * 0.5f;
            var j0 = position - goal;
            var j1 = velocity + j0 * y;
            var eydt = (float)Math.Exp(-y * delta);
            position = eydt * (j0 + j1 * delta) + goal;
            velocity = eydt * (velocity - j1 * y * delta);
        }

        private float CalculateCruiseCameraLag(double delta)
        {
            var targetLag = 0f;
            if (!Dead && activeCamera == _chaseCamera && !IsSpecialCamera() &&
                control.EngineState == EngineStates.Cruise &&
                player.PhysicsComponent?.Body != null)
            {
                var speed = player.PhysicsComponent.Body.LinearVelocity.Length();
                var speedBand = MathHelper.Clamp(speed / CRUISE_CAMERA_LAG_SPEED_BAND, 0, 2);
                targetLag = Math.Min(CRUISE_CAMERA_LAG_MAX, speedBand * CRUISE_CAMERA_LAG_PER_BAND);
            }

            CriticalSpringDamper(
                ref cruiseCameraLag,
                ref cruiseCameraLagVelocity,
                targetLag,
                CRUISE_CAMERA_LAG_HALFLIFE,
                (float)delta);
            return cruiseCameraLag;
        }

        public override void Update(double delta)
        {
            if (loading)
            {
                if (loader!.Update(delta))
                {
                    loading = false;
                    loader = null;
                    FinishLoad();
                }

                return;
            }

            if (systemAnnouncementDelay >= 0)
            {
                systemAnnouncementDelay -= delta;
                if (systemAnnouncementDelay <= 0)
                {
                    systemAnnouncementDelay = -1;
                    Game.Typewriter.PlayString($"{Game.GameData.GetString(sys.IdsName)} SYSTEM.",
                        TypewriterStyle.LocationEntry);
                }
            }

            contactList.Update(delta);
            if (ShowHud && !IsSpecialCamera())
            {
                uiApi.ShieldBatteries =
                    session.Items.FirstOrDefault(x => x.Equipment is ShieldBatteryEquipment)?.Count ?? 0;
                uiApi.RepairKits =
                    session.Items.FirstOrDefault(x => x.Equipment is RepairKitEquipment)?.Count ?? 0;
            }

            ui.Update(Game, delta);
            Game.TextInputEnabled = ui.KeyboardGrabbed;
            TimeDilatedUpdate(delta);
            UpdateEnvironmentalWarnings();
            UpdateAtmosphereBurn();
            UpdateSpaceDust();
            UpdateBestPathRoute(delta);
            UpdateUserWaypointRoute();
            sysrender.Camera = GetCurrentCamera();

            if (frameCount < 2)
            {
                frameCount++;

                if (frameCount == 2)
                {
                    session.BeginUpdateProcess();
                }
            }
            else
            {
                if (session.Popups.Count > 0 && session.Popups.TryDequeue(out var popup))
                {
                    FLLog.Debug("Space", "Displaying popup");

                    if (!session.Multiplayer)
                    {
                        paused = true;
                    }

                    session.Pause();
                    ui.Event("Popup", popup.Title, popup.Contents, popup.ID);
                }
            }

            if (Selection.Selected != null && !Selection.Selected.Flags.HasFlag(GameObjectFlags.Exists))
            {
                Selection.Selected = null; // Object has been blown up/despawned
            }

            DrawSelectedFormationLine();

            // do tractor beam things
            if (player.CoreEquipment.Tractor != null)
            {
                var tractor = player.CoreEquipment.Tractor;
                tractorOrigin = tractor.WorldOrigin;
                maxTractorDistance = tractor.Equipment.Def.MaxLength;
                canTractorAny = true;

                if (tractor.ClientBeamCount > 0)
                {
                    canTractorAll = false;
                }
                else
                {
                    canTractorAll = world.SpatialLookup.GetNearbyObjects(player, tractorOrigin, maxTractorDistance)
                        .Any(x => x.Kind == GameObjectKind.Loot);
                }
            }
            else
            {
                canTractorAny = false;
                canTractorAll = false;
            }
            // query scanner
        }

        private void TractorSelected()
        {
            if (!canTractorAny)
            {
                return;
            }

            session.SpaceRpc.Tractor(Selection.Selected!);
        }

        private void TractorAll()
        {
            if (!canTractorAll)
            {
                return;
            }

            foreach (var obj in world.SpatialLookup
                         .GetNearbyObjects(player, tractorOrigin, maxTractorDistance)
                         .Where(x => x.Kind == GameObjectKind.Loot))
            {
                session.SpaceRpc.Tractor(obj);
            }
        }

        private void UpdateCamera(double delta)
        {
            activeCamera = isTurretView ? _turretViewCamera : _chaseCamera;
            _chaseCamera.Viewport = Game.RenderContext.CurrentViewport;
            _turretViewCamera.Viewport = Game.RenderContext.CurrentViewport;

            if (!IsSpecialCamera())
            {
                ProcessInput(delta);
            }
            else if (ui.HasModal)
            {
                current_cur = cur_arrow;
            }

            // Has to be here or glitches
            if (!Dead)
            {
                if (UseDockCamera())
                {
                    var tr = dockCameraInfo.DockHardpoint.Transform * dockCameraInfo.Parent.Transform;
                    undockCamera.Update(Game.Width, Game.Height, tr.Position, player.Transform.Position);
                }

                _turretViewCamera.ChasePosition = player.Transform.Position;
                _chaseCamera.ChaseOrientation = Matrix4x4.CreateFromQuaternion(player.Transform.Orientation);
                var cruiseLag = CalculateCruiseCameraLag(delta);
                var playerForward = Vector3.Transform(-Vector3.UnitZ, player.Transform.Orientation);
                _chaseCamera.ChasePosition = player.Transform.Position - (playerForward * cruiseLag);
            }

            _turretViewCamera.Update(delta);
            _chaseCamera.Update(delta);

            if (Thn is not
                {
                    Running: true
                }) // HACK: Cutscene also updates the listener so we don't do it if one is running
            {
                Game.Sound.UpdateListener(delta, _chaseCamera.Position, _chaseCamera.CameraForward,
                    _chaseCamera.CameraUp);
            }
            else
            {
                Thn.Update(paused ? 0 : delta);
                ((ThnCamera)Thn.CameraHandle).DefaultZ(); // using Thn Z here is just asking for trouble
            }
        }

        internal void ResumeAfterCapture()
        {
            if (!captureSimulationPaused)
                return;
            captureSimulationPaused = false;
            paused = false;
            session.Resume();
            FLLog.Info("Game", "Resumed standalone simulation after particle capture");
        }

        internal string CaptureDiagnosticSummary()
        {
            var ship = player.Transform;
            var camera = _chaseCamera;
            var atka = world.Objects.FirstOrDefault(x =>
                string.Equals(x.Nickname, "Iw02_planet_Atka", StringComparison.OrdinalIgnoreCase));
            var atkaModel = atka?.RenderComponent as ModelRenderer;
            var atmosphereBurnEquipment = atmosphereBurnEffect?.Equipment as EffectEquipment;
            var atmosphereBurnParticles = atmosphereBurnEquipment?.Effect?.GetEffect(Game.ResourceManager);
            var nearby = world.Objects
                .Where(x => x != player && Vector3.DistanceSquared(x.Transform.Position, camera.Position) < 5000f * 5000f)
                .OrderBy(x => Vector3.DistanceSquared(x.Transform.Position, camera.Position))
                .Take(12)
                .Select(x => $"{x.Nickname ?? x.Kind.ToString()}@{FormatCaptureVector(x.Transform.Position)}")
                .ToArray();
            return $"ship pos={FormatCaptureVector(ship.Position)} rot={FormatCaptureQuaternion(ship.Orientation)}; " +
                   $"fade=[{CaptureFadeSummary()}]; " +
                   $"colorPipeline=[{sysrender.CaptureColorPipelineSummary()}]; " +
                   $"sunProbes=[{string.Join("|", world.Objects.Select(x => x.RenderComponent).OfType<SunRenderer>().Select(x => x.CaptureProbeSummary()))}]; " +
                   $"atmosphereBurn(active={atmosphereBurnActive}, attached={atmosphereBurnEffect != null}, " +
                   $"effect={atmosphereBurnEquipment?.Effect?.AlePath ?? "missing"}, " +
                   $"emitters={atmosphereBurnParticles?.Emitters.Count ?? 0}); " +
                   $"camera pos={FormatCaptureVector(camera.Position)} forward={FormatCaptureVector(camera.CameraForward)} " +
                   $"up={FormatCaptureVector(camera.CameraUp)} targetPos={FormatCaptureVector(camera.ChasePosition)} " +
                   $"targetRot={FormatCaptureMatrix(camera.ChaseOrientation)}; " +
                   $"Atka pos={FormatCaptureVector(atka?.Transform.Position ?? Vector3.Zero)} " +
                   $"rot={FormatCaptureQuaternion(atka?.Transform.Orientation ?? Quaternion.Identity)} " +
                   $"spin={FormatCaptureVector(atkaModel?.Spin ?? Vector3.Zero)} " +
                   $"spinAngles={FormatCaptureVector(atkaModel?.SpinAngles ?? Vector3.Zero)}; " +
                   $"worldObjects={world.Objects.Count} nearby=[{string.Join("|", nearby)}]";
        }

        private static string FormatCaptureVector(Vector3 value) =>
            $"({FormatCaptureFloat(value.X)},{FormatCaptureFloat(value.Y)},{FormatCaptureFloat(value.Z)})";

        private static string FormatCaptureQuaternion(Quaternion value) =>
            $"({FormatCaptureFloat(value.X)},{FormatCaptureFloat(value.Y)},{FormatCaptureFloat(value.Z)},{FormatCaptureFloat(value.W)})";

        private static string FormatCaptureMatrix(Matrix4x4 value) =>
            $"({FormatCaptureFloat(value.M11)},{FormatCaptureFloat(value.M12)},{FormatCaptureFloat(value.M13)};" +
            $"{FormatCaptureFloat(value.M21)},{FormatCaptureFloat(value.M22)},{FormatCaptureFloat(value.M23)};" +
            $"{FormatCaptureFloat(value.M31)},{FormatCaptureFloat(value.M32)},{FormatCaptureFloat(value.M33)})";

        private static string FormatCaptureFloat(float value) =>
            value.ToString("F4", System.Globalization.CultureInfo.InvariantCulture);

        protected override void OnActionUp(InputAction action)
        {
            if (ui.KeyboardGrabbed || paused)
            {
                return;
            }

            switch (action)
            {
                case InputAction.USER_TURN_SHIP:
                    mouseFlight = !mouseFlight;
                    break;
                case InputAction.USER_AUTO_TURRET:
                    isTurretView = !isTurretView;
                    break;
                case InputAction.USER_MANEUVER_ENGINEKILL:
                    steering.Cruise = false;
                    steering.EngineKill = true;
                    break;
            }
        }

        private void Mouse_MouseDown(MouseEventArgs e)
        {
            if ((e.Buttons & MouseButtons.Left) <= 0)
            {
                return;
            }

            if (!(Game.Debug.CaptureMouse) && !ui.MouseWanted(Game.Mouse.X, Game.Mouse.Y))
            {
                mouseTargeting.LeftMouseDown(pointerAvailable: true);
            }
            else
            {
                mouseTargeting.LeftMouseDown(pointerAvailable: false);
            }
        }

        private void Mouse_MouseUp(MouseEventArgs e)
        {
            if ((e.Buttons & MouseButtons.Left) > 0)
            {
                if (mouseTargeting.LeftMouseUp(mouseFlight,
                        !Game.Debug.CaptureMouse && !ui.MouseWanted(Game.Mouse.X, Game.Mouse.Y)))
                {
                    var newSelection = GetMouseSelection();
                    if (newSelection != null)
                    {
                        Selection.Selected = newSelection;
                    }
                }

            }
        }

        public void Killed()
        {
            Dead = true;
            Explode(player);
            world.RemoveObject(player);
            ui.Event("Killed");
        }

        public void StoryFail(int failIds)
        {
            Dead = true;
            ui.Event("Killed", failIds);
        }

        public void Explode(GameObject obj)
        {
            if (!obj.TryGetComponent<CExplosionComponent>(out var df) ||
                df.Explosion?.Effect == null)
            {
                return;
            }
            world.SpawnTempFx(df.Explosion.Effect, obj.Transform.Position);
        }

        public void Explode(EquipmentObject obj)
        {
            if (obj.Equipment.Explosion?.Effect == null)
            {
                return;
            }
            world.SpawnTempFx(obj.Equipment.Explosion.Effect, obj.GetTransform().Position);
        }

        public void StopShip()
        {
            shipInput.Throttle = 0;
            shipInput.AutopilotThrottle = 0;
            shipInput.MouseFlight = false;
            _chaseCamera.MouseFlight = false;
            _turretViewCamera.PanControls = Vector2.Zero;
            pilotComponent?.Cancel();
            steering.Thrust = false;
            shipInput.Reverse = false;
            steering.Cruise = false;
            steering.EngineKill = false;
        }

        private bool GetCrosshair(out Vector2 screenPos, out Vector3 worldPos)
        {
            screenPos = Vector2.Zero;
            worldPos = Vector3.Zero;

            if (Selection.Selected?.PhysicsComponent == null)
            {
                return false;
            }

            if (Selection.Selected.Kind != GameObjectKind.Ship ||
                (Selection.Selected.Flags & GameObjectFlags.Exists) != GameObjectFlags.Exists)
            {
                return false;
            }

            var myPos = player.Transform.Position;
            var myVel = player.PhysicsComponent!.Body.LinearVelocity;
            var otherPos = GetSelectedTargetPosition();
            var otherVel = Selection.Selected.PhysicsComponent.Body.LinearVelocity;
            var offset = otherPos - Selection.Selected.Transform.Position;
            otherVel += Vector3.Cross(Selection.Selected.PhysicsComponent.Body.AngularVelocity, offset);
            var speed = weapons.GetAverageGunSpeed();
            if (speed <= float.Epsilon)
                return false;
            Aiming.GetTargetLeading(otherPos - myPos, otherVel - myVel, speed, out var t);
            worldPos = (otherPos + otherVel * t);
            bool vis;
            (screenPos, vis) = ScreenPosition(worldPos);
            return vis;
        }

        private Vector3 GetSelectedTargetPosition()
        {
            var selected = Selection.Selected!;
            if (Selection.SelectedPart is uint partCrc &&
                selected.Model?.TryGetCollisionGroup(partCrc, out var collisionGroup) == true &&
                collisionGroup.ModelPart.Active)
            {
                var part = collisionGroup.ModelPart;
                var localPosition = part.LocalTransform.Transform(part.Mesh?.Center ?? Vector3.Zero);
                return selected.Transform.Transform(localPosition);
            }

            Selection.SelectedPart = null;
            return selected.Transform.Position;
        }

        private Vector3 GetAimPoint()
        {
            crosshairHit = false;
            var m = new Vector2(Game.Mouse.X, Game.Mouse.Y);

            if (GetCrosshair(out var crosshairScreen, out var crosshairAim))
            {
                if (Vector2.Distance(m, crosshairScreen) < CrosshairSize())
                {
                    crosshairHit = true;
                    return crosshairAim;
                }
            }

            GetCameraMatrices(out var cameraView, out var cameraProjection);

            var end = Vector3Ex.UnProject(new Vector3(Game.Mouse.X, Game.Mouse.Y, 1f), cameraProjection, cameraView,
                new Vector2(Game.Width, Game.Height));
            var start = Vector3Ex.UnProject(new Vector3(Game.Mouse.X, Game.Mouse.Y, 0), cameraProjection, cameraView,
                new Vector2(Game.Width, Game.Height));
            var dir = (end - start).Normalized();
            var tgt = start + (dir * 400);

            if (world.Physics!.PointRaycast(player.PhysicsComponent!.Body, start, dir, 1000, true, out var contactPoint,
                    out _, out _))
            {
                return contactPoint;
            }

            return tgt;
        }

        private void ProcessInput(double delta)
        {
            if (Dead)
            {
                current_cur = cur_arrow;
                return;
            }

            if (paused)
            {
                return;
            }

            mouseTargeting.Update(delta);

            Input.Update();

            if (!ui.MouseWanted(Game.Mouse.X, Game.Mouse.Y))
            {
                shipInput.Throttle = MathHelper.Clamp(shipInput.Throttle + (Game.Mouse.Wheel / 3f), 0, 1);
            }

            shipInput.Reverse = false;

            if (!ui.KeyboardGrabbed)
            {
                if (Input.IsActionDown(InputAction.USER_INC_THROTTLE))
                {
                    shipInput.Throttle += (float)(delta);
                    shipInput.Throttle = MathHelper.Clamp(shipInput.Throttle, 0, 1);
                    steering.EngineKill = false;
                }

                else if (Input.IsActionDown(InputAction.USER_DEC_THROTTLE))
                {
                    shipInput.Throttle -= (float)(delta);
                    shipInput.Throttle = MathHelper.Clamp(shipInput.Throttle, 0, 1);
                    steering.EngineKill = false;
                }

                steering.Thrust = Input.IsActionDown(InputAction.USER_AFTERBURN);
                shipInput.Reverse = Input.IsActionDown(InputAction.USER_MANEUVER_BRAKE_REVERSE);
            }

            StrafeControls strafe = StrafeControls.None;

            if (!ui.KeyboardGrabbed)
            {
                if (Input.IsActionDown(InputAction.USER_MANEUVER_SLIDE_EVADE_LEFT))
                {
                    strafe |= StrafeControls.Left;
                }

                if (Input.IsActionDown(InputAction.USER_MANEUVER_SLIDE_EVADE_RIGHT))
                {
                    strafe |= StrafeControls.Right;
                }

                if (Input.IsActionDown(InputAction.USER_MANEUVER_SLIDE_EVADE_UP))
                {
                    strafe |= StrafeControls.Up;
                }

                if (Input.IsActionDown(InputAction.USER_MANEUVER_SLIDE_EVADE_DOWN))
                {
                    strafe |= StrafeControls.Down;
                }
            }

            var pc = player.PhysicsComponent;
            shipInput.Viewport = new Vector2(Game.Width, Game.Height);
            shipInput.Camera = _chaseCamera;

            if ((mouseTargeting.MouseFlightFromHold || mouseFlight) && control.Active)
            {
                var mX = Game.Mouse.X;
                var mY = Game.Mouse.Y;

                if (isTurretView)
                {
                    _turretViewCamera.PanControls = new Vector2(
                        2f * (mX / (float)Game.Width) - 1f, -(2f * (mY / (float)Game.Height) - 1f)
                    );
                    shipInput.MouseFlight = false;
                    _chaseCamera.MouseFlight = false;
                }
                else
                {
                    _chaseCamera.MousePosition = new Vector2(
                        mX, Game.Height - mY
                    );
                    shipInput.MouseFlight = true;
                    shipInput.MousePosition = new Vector2(mX, mY);
                    _chaseCamera.MouseFlight = true;
                    _turretViewCamera.PanControls = Vector2.Zero;
                }
            }
            else
            {
                shipInput.MouseFlight = false;
                _chaseCamera.MouseFlight = false;
                _turretViewCamera.PanControls = Vector2.Zero;
            }

            steering.CurrentStrafe = strafe;

            var obj = GetMouseSelection();

            if (ui.MouseWanted(Game.Mouse.X, Game.Mouse.Y))
            {
                current_cur = cur_arrow;
            }
            else
            {
                current_cur = obj == null ? cur_cross : cur_reticle;
            }

            weapons.AimPoint = GetAimPoint();

            if (Input.IsActionDown(InputAction.USER_FIRE_WEAPONS))
            {
                weapons.FireAll(world);
            }

            if (Input.IsActionDown(InputAction.USER_LAUNCH_MISSILES))
            {
                weapons.FireMissiles(world);
            }

            if (Input.IsActionDown(InputAction.USER_LAUNCH_COUNTERMEASURES))
            {
                weapons.FireCountermeasures(world);
            }

            if (Input.IsActionDown(InputAction.USER_LAUNCH_MINES))
            {
                weapons.FireMines(world);
            }

            for (int i = 0; i < 10; i++)
            {
                if (Input.IsActionDown(InputAction.USER_FIRE_WEAPON1 + i))
                {
                    weapons.FireIndex(i, world);
                }
            }

            if (world.Projectiles.HasMissilesQueued)
            {
                session.SpaceRpc.FireMissiles(world.Projectiles.GetMissileQueue());
            }
        }

        public void ClearComm()
        {
            ui.Event("Comm", [null]);
        }

        public void ClearScan()
        {
            uiApi.ScanHandler?.Call(false);
        }

        public void UpdateScan()
        {
            uiApi.ScanHandler?.Call(true);
        }

        public void OpenComm(GameObject obj, string voice)
        {
            if (!obj.TryGetComponent<CostumeComponent>(out var costume))
            {
                ClearComm();
                return;
            }

            if (!Game.GameData.Items.Ini.Voices.Voices.TryGetValue(voice, out var voiceData))
            {
                ClearComm();
                return;
            }

            var scripts = new List<AnmScript>();
            var canim = Game.GameData.GetCharacterAnimations();

            foreach (var s in voiceData.Scripts)
            {
                if (canim.Scripts.TryGetValue(s, out var sc))
                {
                    scripts.Add(sc);
                }
            }

            Accessory? acc = costume.Helmet;
            RigidModel? accModel = null;

            if (acc != null)
            {
                accModel = (costume.Helmet?.ModelFile!.LoadFile(Game.ResourceManager)!.Drawable as IRigidModelFile)
                    ?.CreateRigidModel(true, Game.ResourceManager);
            }

            var app = new CommAppearance()
            {
                Head = costume.Head?.LoadModel(Game.ResourceManager)!,
                Body = costume.Body?.LoadModel(Game.ResourceManager)!,
                Accessory = acc,
                AccessoryModel = accModel,
                Male = costume.Body?.Sex != FLGender.female,
                Scripts = scripts
            };

            string? factionName = null;

            if (obj.TryGetComponent<CFactionComponent>(out var fac) && fac?.Faction != null)
            {
                factionName = Game.GameData.GetString(fac.Faction.IdsName);
            }

            ui.Event("Comm", new CommData()
            {
                Source = obj.Name!.GetName(Game.GameData, Vector3.Zero)!,
                Affiliation = factionName,
                Appearance = app
            });
        }

        public void StartTradelane(ObjNetId ring, Quaternion orientation)
        {
            StopTradelaneEffects(null);
            activeTradelaneEquipment = GetTradelaneEquipment(ring);
            if (activeTradelaneEquipment != null)
            {
                AttachTransientShipEffect(activeTradelaneEquipment.ShipEnter);
                var travel = AttachShipEffect(
                    activeTradelaneEquipment.PlayerTravel,
                    loopSound: true);
                tradelaneTravelRenderer = travel.Renderer;
                tradelaneTravelSound = travel.Sound;
            }

            var body = player.PhysicsComponent!.Body;
            var speed = body.LinearVelocity.Length();
            body.LinearVelocity = TradelaneMotion.Forward(orientation) * speed;
            body.AngularVelocity = Vector3.Zero;
            player.GetComponent<ShipPhysicsComponent>()!.Active = false;
            player.GetComponent<WeaponControlComponent>()!.Enabled = false;
            if (!player.TryGetComponent<CTradelaneMoveComponent>(out var tradelane))
            {
                tradelane = new CTradelaneMoveComponent(player);
                player.AddComponent(tradelane);
            }
            tradelane.BeginEntryOrientation(orientation);
            pilotComponent?.Cancel();
            RefreshActiveUserWaypoint(false);
        }

        public void TradelaneRing(ObjNetId ring)
        {
            activeTradelaneEquipment ??= GetTradelaneEquipment(ring);
            AttachTransientShipEffect(activeTradelaneEquipment?.PlayerSplash);
        }

        public void TradelaneDisrupted()
        {
            Game.Sound.PlayVoiceLine(VoiceLines.NnVoiceName, VoiceLines.NnVoice.TradeLaneDisrupted);
            var disruptEffect = activeTradelaneEquipment?.ShipDisrupt;
            StopTradelaneEffects(disruptEffect);
            RestoreAfterTradelane();
        }

        public void EndTradelane()
        {
            var exitEffect = activeTradelaneEquipment?.ShipExit;
            StopTradelaneEffects(exitEffect);
            RestoreAfterTradelane();
        }

        private void RestoreAfterTradelane()
        {
            player.GetComponent<ShipPhysicsComponent>()!.Active = true;
            player.GetComponent<WeaponControlComponent>()!.Enabled = true;
            if (player.TryGetComponent<CTradelaneMoveComponent>(out var tradelane))
            {
                player.RemoveComponent(tradelane);
            }
        }

        private void GetCameraMatrices(out Matrix4x4 view, out Matrix4x4 projection)
        {
            view = activeCamera.View;
            projection = activeCamera.Projection;
        }

        private void GetViewProjection(out Matrix4x4 vp)
        {
            vp = activeCamera.ViewProjection;
        }

        private (Vector2 pos, bool visible) ScreenPosition(Vector3 worldPos)
        {
            GetViewProjection(out var vp);
            var clipSpace = Vector4.Transform(new Vector4(worldPos, 1), vp);
            var ndc = clipSpace / clipSpace.W;
            var windowSpace = new Vector2(
                ((ndc.X + 1.0f) / 2.0f) * Game.Width,
                ((1.0f - ndc.Y) / 2.0f) * Game.Height
            );

            var visible =
                windowSpace.X >= 0 &&
                windowSpace.X <= Game.Width &&
                windowSpace.Y >= 0 &&
                windowSpace.Y <= Game.Height;

            if (clipSpace.Z < 0)
            {
                windowSpace *= -1;
            }

            return (windowSpace, visible && ndc.Z < 1);
        }

        private (Vector2 pos, bool visible) ScreenPosition(GameObject obj)
        {
            return ScreenPosition(obj.Transform.Position);
        }

        private GameObject? GetMouseSelection()
        {
            return GetReticleScreenSelection(Game.Mouse.X, Game.Mouse.Y) ??
                   world.GetSelection(activeCamera, player, Game.Mouse.X, Game.Mouse.Y, Game.Width, Game.Height);
        }

        private bool IsContact(GameObject obj) =>
            obj != player &&
            obj.Kind is GameObjectKind.Ship or GameObjectKind.Solar or GameObjectKind.Waypoint
                or GameObjectKind.Loot &&
            !string.IsNullOrWhiteSpace(obj.Name?.GetName(Game.GameData, Vector3.Zero));

        private bool IsSelectionCandidate(GameObject obj) =>
            obj != player &&
            (obj.Flags & GameObjectFlags.Hidden) == 0 &&
            (obj.Kind == GameObjectKind.Waypoint || IsContact(obj));

        private float PickHalfSize(GameObject obj) => obj.Kind switch
        {
            GameObjectKind.Ship => ShipPickHalfSize,
            GameObjectKind.Loot => LootPickHalfSize,
            GameObjectKind.Waypoint => WaypointPickHalfSize,
            _ => SolarPickHalfSize
        };

        private bool TryGetPickRect(GameObject obj, out RectangleF rect)
        {
            var (pos, visible) = ScreenPosition(obj);
            if (!visible)
            {
                rect = default;
                return false;
            }

            var halfSize = PickHalfSize(obj) * ui.PointsToPixelsF(Vector2.One).X;
            rect = new RectangleF(pos.X - halfSize, pos.Y - halfSize, halfSize * 2, halfSize * 2);
            return true;
        }

        private GameObject? GetReticleScreenSelection(float mouseX, float mouseY)
        {
            GameObject? result = null;
            var bestDistance = float.MaxValue;
            var cameraPosition = activeCamera.Position;
            foreach (var obj in world.Objects)
            {
                if (!IsSelectionCandidate(obj) ||
                    !TryGetPickRect(obj, out var rect) ||
                    !rect.Contains(mouseX, mouseY))
                {
                    continue;
                }

                var distance = Vector3.DistanceSquared(cameraPosition, obj.Transform.Position);
                if (distance < bestDistance)
                {
                    result = obj;
                    bestDistance = distance;
                }
            }

            return result;
        }

        private void RemoveUserWaypoint()
        {
            if (userWaypoint == null)
            {
                return;
            }

            if (Selection.Selected == userWaypoint)
            {
                Selection.Selected = null;
            }

            world.RemoveObject(userWaypoint);
            userWaypoint = null;
        }

        private void ClearUserWaypoints()
        {
            session.ClearUserWaypoints();
            RemoveUserWaypoint();
        }

        private void CreateUserWaypoint(StarSystem system, Vector3 pos)
        {
            session.AddUserWaypoint(system, pos);
            RefreshActiveUserWaypoint(false);
        }

        private bool ComputeBestPathToSelection(StarSystem system, Vector3 pos)
        {
            var cruiseSpeed = player.CoreEquipment.Engine?.Equipment.CruiseSpeed ?? 300f;
            if (!session.ComputeBestPathToSelection(sys, player.Transform.Position, system, pos, cruiseSpeed))
                return false;
            RefreshActiveUserWaypoint(false, false);
            return true;
        }

        private void RefreshActiveUserWaypoint(bool continueGoto, bool selectWaypoint = true)
        {
            RemoveUserWaypoint();
            if (session.TryGetActiveUserWaypoint(sys.CRC, out var waypoint))
                ActivateUserWaypoint(waypoint.Position, continueGoto, selectWaypoint);
        }

        private void ActivateUserWaypoint(Vector3 pos, bool continueGoto, bool selectWaypoint)
        {
            var waypointArch = Game.GameData.Items.Archetypes.Get("waypoint")!;
            userWaypoint = new GameObject(waypointArch, null, Game.ResourceManager)
            {
                Nickname = $"user_waypoint_{userWaypointCounter++}",
                Name = new ObjectName(1090) // Waypoint
            };
            userWaypoint.SetTransform(new Transform3D(pos, Quaternion.Identity));
            world.AddObject(userWaypoint);
            userWaypoint.Register(world);

            if (selectWaypoint)
                Selection.Selected = userWaypoint;
            if (continueGoto)
            {
                pilotComponent!.GotoObject(userWaypoint, GotoKind.Goto);
            }
        }

        private void UpdateUserWaypointRoute()
        {
            if (paused || Dead || userWaypoint == null)
            {
                return;
            }

            if (!session.TryGetActiveUserWaypoint(sys.CRC, out var activeWaypoint) ||
                (activeWaypoint.Kind != UserWaypointKind.ManualDestination &&
                 activeWaypoint.Kind != UserWaypointKind.TradelaneExit))
            {
                return;
            }

            var playerPosition = player.Transform.Position;
            var waypointPosition = userWaypoint.Transform.Position;
            if (Vector3.Distance(playerPosition, waypointPosition) > UserWaypointReachDistance)
            {
                return;
            }

            // found it interesting that it could
            // follow the next waypoint if the player is on goto mode, which could be convenient
            // so their ship doesnt stop at the waypoints. False for now since its not vanilla,
            // left it here because its interesting for testing.
            const bool continueGoto = false;
            session.RemoveActiveUserWaypoint();
            RefreshActiveUserWaypoint(continueGoto);
        }

        private void UpdateBestPathRoute(double delta)
        {
            if (paused || Dead || session.InTradelane || !session.BestPathActive)
                return;

            bestPathRecheckTimer += delta;
            if (bestPathRecheckTimer < 1.0)
                return;
            bestPathRecheckTimer = 0;

            var cruiseSpeed = player.CoreEquipment.Engine?.Equipment.CruiseSpeed ?? 300f;
            if (session.RecalculateBestPath(sys, player.Transform.Position, cruiseSpeed))
                RefreshActiveUserWaypoint(false, false);
        }

        private void UpdateWaypointRenderStyle()
        {
            var playerPosition = player.Transform.Position;
            foreach (var obj in world.Objects)
            {
                if (obj.Kind != GameObjectKind.Waypoint)
                {
                    continue;
                }

                var selected = obj == Selection.Selected;
                var distance = Vector3.Distance(playerPosition, obj.Transform.Position);
                var scale = selected ? MathHelper.Clamp(distance / 5000f, 1.5f, 18f) : 1f;
                if (obj.RenderComponent is ModelRenderer renderer)
                {
                    renderer.RenderScale = scale;
                    renderer.NoFog = selected;
                    renderer.ColorOverride = new Color4(0.55f, 0f, 1f, 1f);
                    renderer.Spin = new Vector3(0f, 5f, 0f);
                }
            }
        }

        private void UpdateObjectiveObjects()
        {
            if (missionWaypoint != null)
            {
                if (Selection.Selected == missionWaypoint)
                {
                    Selection.Selected = null;
                }

                world.RemoveObject(missionWaypoint);
                missionWaypoint = null;
            }

            if (TryGetMissionWaypointPosition(out var pos))
            {
                if (pos != Vector3.Zero)
                {
                    var waypointArch = Game.GameData.Items.Archetypes.Get("waypoint")!;
                    missionWaypoint = new GameObject(waypointArch, null, Game.ResourceManager)
                    {
                        Name = new ObjectName(1091) // Mission Waypoint
                    };
                    missionWaypoint.SetTransform(new Transform3D(pos, Quaternion.Identity));
                    world.AddObject(missionWaypoint);
                    missionWaypoint.Register(world);
                }
            }
        }

        private void UpdateObjectiveRoute()
        {
            var objective = session.CurrentObjective;
            if (objective.Kind != ObjectiveKind.NavMarker ||
                string.IsNullOrWhiteSpace(objective.System))
            {
                if (session.BestPathActive)
                    ClearUserWaypoints();
                return;
            }

            var destination = Game.GameData.Items.Systems.Get(objective.System);
            if (destination == null || player == null || sys == null)
            {
                if (session.BestPathActive)
                    ClearUserWaypoints();
                return;
            }

            var cruiseSpeed = player.CoreEquipment.Engine?.Equipment.CruiseSpeed ?? 300f;
            if (session.ComputeBestPathToSelection(
                    sys,
                    player.Transform.Position,
                    destination,
                    objective.Position,
                    cruiseSpeed))
            {
                RefreshActiveUserWaypoint(false, false);
            }
        }

        private bool TryGetMissionWaypointPosition(out Vector3 position)
        {
            position = Vector3.Zero;
            var objective = session.CurrentObjective;
            if (objective.Kind != ObjectiveKind.Object && objective.Kind != ObjectiveKind.NavMarker)
                return false;

            if (objective.Kind == ObjectiveKind.Object && !string.IsNullOrWhiteSpace(objective.Object))
            {
                var currentObject = world.GetObject(objective.Object);
                if (currentObject != null)
                {
                    position = currentObject.Transform.Position;
                    return true;
                }
            }

            var objectiveSystem = objective.System;
            if (string.IsNullOrWhiteSpace(objectiveSystem))
                return false;

            if (sys.Nickname.Equals(objectiveSystem, StringComparison.OrdinalIgnoreCase))
            {
                position = objective.Kind == ObjectiveKind.NavMarker
                    ? objective.Position
                    : (world.GetObject(objective.Object)?.Transform ?? Transform3D.Identity).Position;
                return position != Vector3.Zero;
            }

            var targetSystem = Game.GameData.Items.Systems.Get(objectiveSystem);
            if (targetSystem == null ||
                !sys.ShortestPathsAny.TryGetValue(targetSystem, out var path) ||
                path.Count < 2)
                return false;

            var nextSystem = path[1].Nickname;
            var jumpObject = sys.Objects.FirstOrDefault(x =>
                x.Dock is { Kind: DockKinds.Jump } &&
                x.Dock.Target?.Equals(nextSystem, StringComparison.OrdinalIgnoreCase) == true);
            if (jumpObject == null)
                return false;

            position = world.GetObject(jumpObject.Nickname)?.Transform.Position ?? jumpObject.Position;
            return position != Vector3.Zero;
        }

        private int CrosshairSize()
        {
            float size = 14;
            float ratio = (Game.Height / 480f);
            return (int)(size * ratio);
        }

        private bool showObjectList = false;

        // RigidBody debugDrawBody;
        private int waitObjectiveFrames = 120;
        private bool captureSimulationPaused;

        public override unsafe void Draw(double delta)
        {
            if (loading)
            {
                loader!.Draw(delta);
                return;
            }

            if (Thn is { Running: true })
            {
                // Viewport FOV calculations unaffected by letterboxing
                Game.RenderContext.ClearColor = Color4.Black;
                Game.RenderContext.ClearAll();
                var newRatio = ((double)Game.Width / Game.Height) * 1.39;
                var newHeight = Game.Width / newRatio;
                var diff = (Game.Height - newHeight);
                var vp = Game.RenderContext.CurrentViewport;
                vp.Y = (int)(vp.Y + (diff / 2));
                vp.Height = (int)(vp.Height - (diff));
                Game.RenderContext.PushViewport(vp.X, vp.Y, vp.Width, vp.Height);
                Thn.UpdateViewport(Game.RenderContext.CurrentViewport, (float)Game.Width / Game.Height);
            }

            if (Selection.Selected?.Model != null)
            {
                targetWireframe.Model = Selection.Selected.Model.RigidModel;
                var lookAt = Matrix4x4.CreateLookAt(player.Transform.Position,
                    Vector3.Transform(Vector3.UnitZ * 4, player.Transform.Matrix()), Vector3.UnitY);

                targetWireframe.Matrix = (lookAt * Selection.Selected.Transform.Matrix()).ClearTranslation();
                targetWireframe.ChildModels.Clear();
                targetWireframe.Parts.Clear();

                foreach (var collisionGroup in Selection.Selected.Model.CollisionGroups)
                {
                    if (!collisionGroup.ModelPart.Active)
                    {
                        continue;
                    }

                    targetWireframe.Parts[collisionGroup.ModelPart] = new TargetShipWireframe.PartModel(
                        collisionGroup.CRC,
                        collisionGroup.HealthFraction,
                        Selection.SelectedPart == collisionGroup.CRC);
                }

                if (Selection.SelectedPart is uint selectedPart &&
                    targetWireframe.Parts.Values.All(x => x.CRC != selectedPart))
                {
                    Selection.SelectedPart = null;
                }

                foreach (var child in Selection.Selected.AllEquipment)
                {
                    if (!child.TryGetModel(out var model))
                    {
                        continue;
                    }

                    var childMatrix = child.GetTransform().Matrix();
                    if (child.Attachment != null)
                    {
                        childMatrix *= child.Attachment.Transform.Matrix();
                    }

                    var healthPct = 1f;
                    if (!child.Invincible)
                    {
                        healthPct = MathHelper.Clamp(child.Health / child.MaxHealth, 0, 1);
                    }

                    targetWireframe.ChildModels.Add(new TargetShipWireframe.ChildModel(
                        model,
                        childMatrix * targetWireframe.Matrix,
                        healthPct));
                }
            }
            else
            {
                targetWireframe.Model = null;
                targetWireframe.ChildModels.Clear();
                targetWireframe.Parts.Clear();
                Selection.SelectedPart = null;
            }

            if (updateStartDelay > 0)
            {
                updateStartDelay--;

                if (updateStartDelay == 0)
                {
                    session.UpdateStart(this);
                }
            }

            if (Game.DeterministicSpaceFrameCapture && !paused && updateStartDelay == 0)
            {
                paused = true;
                captureSimulationPaused = true;
                session.Pause();
                accum = 0;
                Game.BeginCaptureWarmup();
                FLLog.Info("Game", "Paused standalone simulation before deterministic particle capture warm-up");
            }

            if (waitObjectiveFrames > 0)
            {
                waitObjectiveFrames--;
            }

            if (objectiveObjectsDirty)
            {
                objectiveObjectsDirty = false;
                UpdateObjectiveObjects();
            }

            UpdateWaypointRenderStyle();
            var renderDelta = Game.CaptureTimeFrozen
                ? 0
                : Game.DeterministicSpaceFrameCapture ? 1.0 / 60.0 : delta;
            world.RenderUpdate(renderDelta);
            if (Game.DeterministicSpaceFrameCapture && Game.RecordCaptureParticleFrame())
            {
                FLLog.Info("Game", $"Froze particle capture scene after {Game.CaptureParticleFrames} fixed render updates");
            }
            sysrender.DebugRenderer.StartFrame(Game.RenderContext);

            sysrender.Draw(Game.RenderContext.CurrentViewport.Width, Game.RenderContext.CurrentViewport.Height);

            sysrender.DebugRenderer.Render();

            if (GetCrosshair(out var crosshairScreen, out _))
            {
                var sz = CrosshairSize();
                var r0 = new Rectangle((int)(crosshairScreen.X - sz / 2), (int)crosshairScreen.Y, sz, 1);
                var r1 = new Rectangle((int)crosshairScreen.X, (int)crosshairScreen.Y - (sz / 2), 1, sz);
                var dl = Game.RenderContext.Renderer2D.CreateDrawList();
                dl.FillRectangle(r0, Color4.Red);
                dl.FillRectangle(r1, Color4.Red);
                dl.Render();
            }

            if (!IsSpecialCamera() && ShowHud)
            {
                ui.Visible = true;

                if (nextObjectiveUpdate != 0 && waitObjectiveFrames <= 0)
                {
                    ui.Event("ObjectiveUpdate", nextObjectiveUpdate);
                    nextObjectiveUpdate = 0;
                }
            }
            else
            {
                ui.Visible = false;
            }

            if (Thn is { Running: true })
            {
                Game.RenderContext.PopViewport();
            }

            ui.RenderWidget(delta);
            DrawClusterDebugHud();
            session.SetDebug(Game.Debug.Enabled);
            DrawDebugWindow(delta);

            if ((!IsSpecialCamera() && ShowHud) || Game.Debug.Enabled || ui.HasModal)
            {
                var dlist = Game.RenderContext.Renderer2D.CreateDrawList();
                current_cur.Draw(dlist, Game.Mouse, Game.TotalTime);
                dlist.Render();
            }

            DoFade(delta);
        }

        public override void Exiting()
        {
            ui.TextScale = previousTextScale;
            clusterDebugText?.Dispose();
            clusterDebugText = null;
            session.OnExit();
        }
    }
}
