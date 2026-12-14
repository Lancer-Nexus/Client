using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using LibreLancer.Data.GameData;
using LibreLancer.Data.Schema.Pilots;
using LibreLancer.Data.Schema.Ships;
using LibreLancer.Data.Schema.Solar;
using LibreLancer.Missions;
using LibreLancer.Server.Ai;
using LibreLancer.World;
using LibreLancer.World.Components;
using LibreLancer.World.Equipments;
using Pilot = LibreLancer.Data.GameData.Pilot;

namespace LibreLancer.Server.Components
{
    public class SNPCComponent : SRepComponent
    {
        public Bodypart? CommHead;
        public Bodypart? CommBody;
        public Accessory? CommHelmet;

        public AiState? CurrentDirective;
        private string previousDirectiveId = "none";
        private double directiveElapsedSeconds;
        private NPCManager manager;
        public MissionRuntime? MissionRuntime;

        public Pilot? Pilot;
        public StateGraph? StateGraph;

        public Guid NpcId { get; set; }
        public bool TerminalCheckpointPending { get; set; }
        public long OwnershipVersion { get; set; }
        public bool PopulationFleeing { get; set; }
        public ulong? TradeCargoUnitPrice { get; set; }

        private readonly SnapshotableRandom random = new();

        /// <summary>Capture or restore the random stream as part of an NPC runtime snapshot.</summary>
        public ulong TransferRandomState
        {
            get => random.State;
            set => random.State = value;
        }

        public string TransferPreviousDirectiveId => previousDirectiveId;
        public double TransferDirectiveElapsedSeconds => directiveElapsedSeconds;
        public double TransferMissileTimer => missileTimer;

        public void RestoreTransferTimers(string previousDirective, double elapsedSeconds, double missileCooldown)
        {
            previousDirectiveId = string.IsNullOrWhiteSpace(previousDirective) ? "none" : previousDirective;
            directiveElapsedSeconds = Math.Max(0, elapsedSeconds);
            missileTimer = Math.Max(0, missileCooldown);
        }

        public float GetStateValue(StateGraphEntry row, StateGraphEntry column, float defaultVal = 0.0f)
        {
            if (StateGraph == null)
            {
                return defaultVal;
            }

            if ((int) row >= StateGraph.Data.Count)
            {
                return defaultVal;
            }

            var tableRow = StateGraph.Data[(int) row];

            if ((int) column >= tableRow.Length)
            {
                return defaultVal;
            }

            return tableRow[(int) column];
        }


        public SNPCComponent(GameObject parent, NPCManager manager, StateGraph stateGraph) : base(parent)
        {
            this.manager = manager;
            StateGraph = stateGraph;
        }

        public void StartTradelane()
        {
            if (Parent.TryGetComponent<ShipPhysicsComponent>(out var component))
            {
                component.Active = false;
            }
        }

        public void Docked()
        {
            if (MissionRuntime != null)
            {
                if (Parent.TryGetComponent<AutopilotComponent>(out var autopilot))
                    autopilot.Cancel();
                if (Parent.TryGetComponent<ShipSteeringComponent>(out var steering))
                {
                    steering.InThrottle = 0;
                    steering.Cruise = false;
                }
                return;
            }
            if (MissionRuntime is null && NpcId != Guid.Empty && OwnershipVersion > 0 &&
                !TerminalCheckpointPending &&
                manager.World.Server.TryQueueNpcTerminalCheckpoint(manager.World, Parent,
                    LancerNexus.Protocol.NpcRetirementReasonV1.Docked, () => manager.Despawn(Parent, false)))
            {
                TerminalCheckpointPending = true;
                return;
            }
            manager.Despawn(Parent, false);
        }

        public void Attack(GameObject tgt, GameWorld world)
        {
            SetState(new AiAttackState(tgt), world);
        }

        public void SetState(AiState? state, GameWorld world)
        {
            previousDirectiveId = CurrentDirective?.GetType().Name ?? "none";
            this.CurrentDirective = state;
            directiveElapsedSeconds = 0;
            lastStateChangeReason = state == null ? "directive cleared" : $"directive set: {state.GetDebugInfo()}";
            lastBlockReason = state == null ? "none" : "directive active";
            state?.OnStart(Parent, world, this);
        }

        private Dictionary<AttackTarget, int> attackPref = new();
        private GameObject? stayInRangeObject;
        private Vector3 stayInRangePoint;
        private float stayInRangeRadius;

        public void SetPilot(Pilot? pilot)
        {
            Pilot = pilot;
            attackPref = new Dictionary<AttackTarget, int>();

            if (pilot == null)
            {
                return;
            }

            if (Pilot!.Job == null)
            {
                return;
            }

            for (int i = 0; i < Pilot.Job.AttackPreferences.Count; i++)
            {
                int weight = Pilot.Job.AttackPreferences.Count - i;

                attackPref[Pilot.Job.AttackPreferences[i].Target] = weight;
            }
        }

        public void SetStayInRange(GameObject? target, Vector3 point, float radius)
        {
            stayInRangeObject = target;
            stayInRangePoint = point;
            stayInRangeRadius = MathF.Max(0, radius);
        }

        public void ClearStayInRange()
        {
            stayInRangeObject = null;
            stayInRangePoint = Vector3.Zero;
            stayInRangeRadius = 0;
        }

        internal NpcAiTransferExtensionV1 CaptureTransferState()
        {
            var directiveTarget = CurrentDirective switch
            {
                AiAttackState attack => attack.Target,
                AiDockState dock => dock.Target,
                _ => null
            };
            var selectedTarget = Parent.GetComponent<SelectedTargetComponent>()?.Selected;
            return new NpcAiTransferExtensionV1
            {
                DirectiveTarget = CaptureObjectReference(directiveTarget),
                SelectedTarget = CaptureObjectReference(selectedTarget),
                SteeringRollController = Parent.GetComponent<ShipSteeringComponent>()?.CaptureRollControllerTransferState()
                    ?? throw new InvalidDataException("NPC steering controller is missing during transfer capture."),
                Steering = Parent.GetComponent<ShipSteeringComponent>()?.CaptureNpcTransferState()
                    ?? throw new InvalidDataException("NPC steering component is missing during transfer capture."),
                Physics = Parent.GetComponent<ShipPhysicsComponent>()?.CaptureNpcTransferState()
                    ?? throw new InvalidDataException("NPC physics component is missing during transfer capture."),
                GotoKind = CurrentDirective is AiDockState dockDirective ? (int)dockDirective.GotoKind : null,
                CurrentState = currentState.ToString(),
                PreviousState = previousState.ToString(),
                TimeInState = timeInState,
                MissileTimer = missileTimer,
                FireTimer = fireTimer,
                BurstTimer = burstTimer,
                InBurst = inBurst,
                FireCycle = fireCycle,
                WeaponGroupIndex = weaponGroupIndex,
                DamageTimer = damageTimer,
                DamageTaken = damageTaken,
                EvadeX = evadeX,
                EvadeY = evadeY,
                EvadeZ = evadeZ,
                EvadeThrust = evadeThrust,
                BuzzDirection = new NpcTransferVectorV1(buzzDirection.X, buzzDirection.Y, buzzDirection.Z),
                StayInRangeTarget = CaptureObjectReference(stayInRangeObject),
                StayInRangePoint = new NpcTransferVectorV1(stayInRangePoint.X, stayInRangePoint.Y, stayInRangePoint.Z),
                StayInRangeRadius = stayInRangeRadius,
                PopulationFleeing = PopulationFleeing,
                TradeCargoUnitPrice = TradeCargoUnitPrice,
                AutoTurret = Parent.TryGetComponent<SAutoTurretComponent>(out var autoTurret)
                    ? autoTurret.CaptureTransferState()
                    : null
            };
        }

        internal void RestoreTransferState(NpcAiTransferExtensionV1 state,
            Func<NpcTransferObjectReferenceV1, GameObject?> resolveReference)
        {
            ValidateTransferState(state);

            var stayTarget = state.StayInRangeTarget is null ? null : resolveReference(state.StayInRangeTarget)
                ?? throw new InvalidDataException("NPC stay-in-range target could not be resolved.");
            // Selected targets are transient AI/UI state. They can point to an NPC
            // from a checkpoint that has not been restored yet, so drop stale references.
            var selectedTarget = state.SelectedTarget is null ? null : resolveReference(state.SelectedTarget);
            if (state.SteeringRollController is null)
                throw new InvalidDataException("NPC steering controller transfer state is missing.");
            (Parent.GetComponent<ShipSteeringComponent>() ??
                throw new InvalidDataException("NPC steering component is missing during transfer restore."))
                .RestoreRollControllerTransferState(state.SteeringRollController);
            (Parent.GetComponent<ShipSteeringComponent>() ??
                throw new InvalidDataException("NPC steering component is missing during transfer restore."))
                .RestoreNpcTransferState(state.Steering ??
                    throw new InvalidDataException("NPC steering runtime state is missing."));
            (Parent.GetComponent<ShipPhysicsComponent>() ??
                throw new InvalidDataException("NPC physics component is missing during transfer restore."))
                .RestoreNpcTransferState(state.Physics ??
                    throw new InvalidDataException("NPC physics runtime state is missing."));
            if ((CurrentDirective is AiAttackState or AiDockState) && state.DirectiveTarget is null)
                throw new InvalidDataException("NPC directive target reference is missing.");

            currentState = Enum.Parse<StateGraphEntry>(state.CurrentState);
            previousState = Enum.Parse<StateGraphEntry>(state.PreviousState);
            timeInState = state.TimeInState;
            missileTimer = state.MissileTimer;
            fireTimer = state.FireTimer;
            burstTimer = state.BurstTimer;
            inBurst = state.InBurst;
            fireCycle = state.FireCycle;
            weaponGroupIndex = state.WeaponGroupIndex;
            damageTimer = state.DamageTimer;
            damageTaken = state.DamageTaken;
            evadeX = state.EvadeX;
            evadeY = state.EvadeY;
            evadeZ = state.EvadeZ;
            evadeThrust = state.EvadeThrust;
            buzzDirection = new Vector3(state.BuzzDirection.X, state.BuzzDirection.Y, state.BuzzDirection.Z);
            stayInRangeObject = stayTarget;
            stayInRangePoint = new Vector3(state.StayInRangePoint.X, state.StayInRangePoint.Y, state.StayInRangePoint.Z);
            stayInRangeRadius = state.StayInRangeRadius;
            PopulationFleeing = state.PopulationFleeing;
            TradeCargoUnitPrice = state.TradeCargoUnitPrice;
            if (state.AutoTurret is { } autoTurretState)
            {
                if (!Parent.TryGetComponent<SAutoTurretComponent>(out var autoTurret))
                    throw new InvalidDataException("NPC auto-turret transfer state has no target component.");
                autoTurret.RestoreTransferState(autoTurretState);
            }
            Parent.GetComponent<SelectedTargetComponent>()!.Selected = selectedTarget;
        }

        internal static void ValidateTransferState(NpcAiTransferExtensionV1 state)
        {
            if (state.SchemaVersion != 3 || state.SteeringRollController is null ||
                state.Steering is null || state.Physics is null ||
                !Enum.TryParse<StateGraphEntry>(state.CurrentState, out var restoredCurrent) ||
                !Enum.IsDefined(restoredCurrent) || !Enum.TryParse<StateGraphEntry>(state.PreviousState, out var restoredPrevious) ||
                !Enum.IsDefined(restoredPrevious) || !double.IsFinite(state.TimeInState) || state.TimeInState < 0 ||
                !double.IsFinite(state.MissileTimer) || !float.IsFinite(state.FireTimer) ||
                !float.IsFinite(state.BurstTimer) || state.FireCycle < 0 || state.WeaponGroupIndex < 0 ||
                !double.IsFinite(state.DamageTimer) || !float.IsFinite(state.DamageTaken) || state.DamageTaken < 0 ||
                !float.IsFinite(state.EvadeX) || !float.IsFinite(state.EvadeY) || !float.IsFinite(state.EvadeZ) ||
                state.BuzzDirection is null || !float.IsFinite(state.BuzzDirection.X) ||
                !float.IsFinite(state.BuzzDirection.Y) || !float.IsFinite(state.BuzzDirection.Z) ||
                state.StayInRangePoint is null || !float.IsFinite(state.StayInRangePoint.X) ||
                !float.IsFinite(state.StayInRangePoint.Y) || !float.IsFinite(state.StayInRangePoint.Z) ||
                !float.IsFinite(state.StayInRangeRadius) || state.StayInRangeRadius < 0 ||
                state.TradeCargoUnitPrice is 0)
                throw new InvalidDataException("NPC AI transfer state is invalid or unsupported.");
            state.AutoTurret?.Validate();
            state.SteeringRollController.Validate();
            state.Steering.Validate();
            state.Physics.Validate();
            if (state.DirectiveTarget is not null && !IsValidTransferReference(state.DirectiveTarget) ||
                state.SelectedTarget is not null && !IsValidTransferReference(state.SelectedTarget) ||
                state.StayInRangeTarget is not null && !IsValidTransferReference(state.StayInRangeTarget))
                throw new InvalidDataException("NPC AI transfer target reference is invalid.");
        }

        internal static bool IsValidTransferReference(NpcTransferObjectReferenceV1 reference) => reference switch
        {
            { Kind: "npc", NpcId: { } id, CharacterId: null, Nickname: null } => id != Guid.Empty,
            { Kind: "character", NpcId: null, CharacterId: > 0, Nickname: null } => true,
            { Kind: "nickname", NpcId: null, CharacterId: null, Nickname: { Length: > 0 and <= 96 } } => true,
            _ => false
        };

        internal static NpcTransferObjectReferenceV1? CaptureObjectReference(GameObject? target)
        {
            if (target is null)
                return null;
            if (target.TryGetComponent<SNPCComponent>(out var npc))
            {
                if (npc.NpcId == Guid.Empty)
                    throw new InvalidDataException("NPC AI target has no Coordinator-issued NPC identity.");
                return new NpcTransferObjectReferenceV1("npc", NpcId: npc.NpcId);
            }
            if (target.TryGetComponent<SPlayerComponent>(out var player))
            {
                if (player.Player.Character is not { ID: > 0 } character)
                    throw new InvalidDataException("NPC AI player target has no stable character identity.");
                return new NpcTransferObjectReferenceV1("character", CharacterId: character.ID);
            }
            if (!string.IsNullOrWhiteSpace(target.Nickname))
                return new NpcTransferObjectReferenceV1("nickname", Nickname: target.Nickname);
            throw new InvalidDataException("NPC AI target has no stable transfer identity.");
        }

        private bool TryGetStayInRangeCenter(out Vector3 center)
        {
            if (stayInRangeRadius <= 0)
            {
                center = Vector3.Zero;
                return false;
            }
            center = stayInRangeObject?.Transform.Position ?? stayInRangePoint;
            return stayInRangeObject == null || stayInRangeObject.Flags.HasFlag(GameObjectFlags.Exists);
        }

        public static AttackTarget ClassifyAttackTarget(GameObject obj)
        {
            if (obj.TryGetComponent<ShipComponent>(out var ship))
            {
                return ship.Ship.ShipType switch
                {
                    ShipType.Fighter => AttackTarget.Fighter,
                    ShipType.Freighter => AttackTarget.Freighter,
                    ShipType.Gunboat => AttackTarget.Gunboat,
                    ShipType.Cruiser => AttackTarget.Cruiser,
                    ShipType.Transport => AttackTarget.Transport,
                    ShipType.Capital => AttackTarget.Capital,
                    _ => AttackTarget.Anything
                };
            }

            return obj.SystemObject?.Archetype?.Type switch
            {
                ArchetypeType.jump_gate or ArchetypeType.jump_hole or ArchetypeType.jumphole => AttackTarget.Jumpgate,
                ArchetypeType.weapons_platform => AttackTarget.Weapons_Platform,
                ArchetypeType.destroyable_depot => AttackTarget.Destroyable_Depot,
                ArchetypeType.tradelane_ring => AttackTarget.Tradelane,
                _ when obj.Kind == GameObjectKind.Solar => AttackTarget.Solar,
                _ => AttackTarget.Anything
            };
        }

        private int GetHostileWeight(GameObject obj)
        {
            if (manager.HostileClamp &&
                "player".Equals(obj.Nickname, StringComparison.OrdinalIgnoreCase))
            {
                if (manager.AttackingPlayer >= manager.PlayerEnemyClampMax)
                    return -100;
                if (manager.AttackingPlayer < manager.PlayerEnemyClampMin)
                    return 100;
            }

            var target = ClassifyAttackTarget(obj);
            if (attackPref.TryGetValue(target, out var weight))
                return weight;
            return attackPref.GetValueOrDefault(AttackTarget.Anything);
        }

        private double missileTimer;

        public bool ShouldFireMissiles(double time)
        {
            missileTimer -= time;

            if (missileTimer <= 0)
            {
                missileTimer = ValueWithVariance(Pilot?.Missile?.LaunchIntervalTime,
                    Pilot?.Missile?.LaunchVariancePercent);
                return true;
            }

            return false;
        }

        private float ValueWithVariance(float? value, float? variance)
        {
            if (value == null)
            {
                return 0;
            }

            var b = value.Value;
            var v = variance.HasValue ? random.NextFloat(-variance.Value, variance.Value) : 0;
            return b + (b * v);
        }

        private bool inBurst = false;
        private float burstTimer = 0;
        private float fireTimer = 0;
        private int fireCycle = 0; // Track cycles for weapon grouping
        private int weaponGroupIndex = 0; // Track which weapon group to fire

        public bool RunFireTimers(float dt)
        {
            if (inBurst)
            {
                burstTimer -= dt;

                if (burstTimer <= 0)
                {
                    inBurst = false;
                    burstTimer = Pilot?.Gun?.FireNoBurstIntervalTime ?? 0;
                }
                else
                {
                    // Handle regular guns
                    fireTimer -= dt;

                    if (fireTimer <= 0)
                    {
                        var interval = Pilot?.Gun?.FireIntervalTime ?? 0;
                        if (interval == 0)
                            interval = 0.1f;

                        fireTimer = ValueWithVariance(interval,
                            Pilot?.Gun?.FireIntervalVariancePercent);
                        return true;
                    }
                }
            }
            else
            {
                burstTimer -= dt;

                if (burstTimer <= 0)
                {
                    inBurst = true;
                    burstTimer = ValueWithVariance(Pilot?.Gun?.FireBurstIntervalTime ?? 1f,
                        Pilot?.Gun?.FireBurstIntervalVariancePercent);
                    // Reset timer when starting new burst
                    fireTimer = 0;
                }
            }

            return false;
        }

        public void FireWeaponGroups(WeaponControlComponent weapons, GameWorld world)
        {
            var regularGuns = Parent.EquipmentOfType<Gun>()
                .Where(x => !x.GunEquipment.Def.AutoTurret).ToList();
            if (regularGuns.Count == 0)
                return;

            var burstInterval = Pilot?.Gun?.FireBurstIntervalTime ?? 1f;
            var weaponsToFire = burstInterval < 0.3f
                ? Math.Max(1, regularGuns.Count / 2)
                : burstInterval < 1f ? Math.Max(1, regularGuns.Count / 3)
                : Math.Max(1, regularGuns.Count / 4);
            for (var i = 0; i < weaponsToFire && i < regularGuns.Count; i++)
            {
                var weaponIndex = (weaponGroupIndex + i) % regularGuns.Count;
                regularGuns[weaponIndex].Fire(weapons.AimPoint, world);
            }
            weaponGroupIndex = (weaponGroupIndex + weaponsToFire) % regularGuns.Count;
        }

        private Vector3 AddInaccuracy(Vector3 target, Vector3 myPos, float distance, float maxRange,
            bool isAutoTurret = false)
        {
            if (Pilot?.Gun == null || distance <= 0)
            {
                return target;
            }

            float angleDeg = Pilot.Gun.FireAccuracyConeAngle;

            if (angleDeg <= 0)
            {
                return target;
            }

            float cone = angleDeg * MathF.PI / 180f;

            Vector3 dir = Vector3.Normalize(target - myPos);

            Vector3 randomVec = random.NextUnitVector();

            float dot = Vector3.Dot(dir, randomVec);
            float currentAngle = MathF.Acos(dot);

            if (currentAngle > cone)
            {
                float t = cone / currentAngle;
                randomVec = Vector3.Normalize(Vector3.Lerp(dir, randomVec, t));
            }

            return myPos + randomVec * distance;
        }


        private GameObject? lastShootAt;

        public Vector3 GetAimPosition(GameObject other, WeaponControlComponent weapons, bool isAutoTurret = false)
        {
            var (myPos, myVelocity) = GetAimTargetMotion(Parent);
            var (otherPos, otherVelocity) = GetAimTargetMotion(other);
            var avgSpeed = weapons.GetAverageGunSpeed();
            var maxRange = weapons.GetGunMaxRange();

            if (Aiming.GetTargetLeading((otherPos - myPos), (otherVelocity - myVelocity), avgSpeed, out var t))
            {
                var predictedPos = otherPos + otherVelocity * t;
                var leadDist = Vector3.Distance(myPos, predictedPos);
                return AddInaccuracy(predictedPos, myPos, leadDist, maxRange, isAutoTurret);
            }

            var staticDist = Vector3.Distance(myPos, otherPos);
            return AddInaccuracy(otherPos, myPos, staticDist, maxRange, isAutoTurret);
        }

        internal static (Vector3 Position, Vector3 Velocity) GetAimTargetMotion(GameObject obj)
        {
            var body = obj.PhysicsComponent?.Body;
            return body is { IsDisposed: false }
                ? (body.Position, body.LinearVelocity)
                : (obj.Transform.Position, Vector3.Zero);
        }

        private GameObject? GetHostileAndFire(double time, GameWorld world)
        {
            // Get hostile
            GameObject? shootAt = null;
            int shootAtWeight = -1000;
            float shootAtDistance = float.MaxValue;
            var myPos = Parent.Transform.Position;
            var hasStayInRange = TryGetStayInRangeCenter(out var stayInRangeCenter);

            foreach (var other in world.SpatialLookup
                         .GetNearbyObjects(Parent, myPos, 5000))
            {
                // SpatialLookup can retain a removed object until its next rebuild.
                // A removed ship's physics body may already have been freed while
                // the stale object reference is still present in this result.
                if (!IsAvailableAttackTarget(other))
                {
                    continue;
                }

                if ((other.Flags & GameObjectFlags.Cloaked) == GameObjectFlags.Cloaked)
                {
                    continue;
                }

                if (other.TryGetComponent<STradelaneMoveComponent>(out _))
                {
                    continue;
                }

                if (!(Vector3.Distance(other.Transform.Position, myPos) < 5000) ||
                    !IsHostileTo(other))
                {
                    continue;
                }

                if (hasStayInRange &&
                    Vector3.DistanceSquared(other.Transform.Position, stayInRangeCenter) >
                    stayInRangeRadius * stayInRangeRadius)
                {
                    continue;
                }

                int weight = GetHostileWeight(other);
                var distance = Vector3.DistanceSquared(other.Transform.Position, myPos);

                if (weight > shootAtWeight || weight == shootAtWeight && distance < shootAtDistance)
                {
                    shootAtWeight = weight;
                    shootAtDistance = distance;
                    shootAt = other;
                }
            }

            Parent.GetComponent<SelectedTargetComponent>()!.Selected = shootAt;

            // Shoot at hostile
            if (shootAt != null && Parent.TryGetComponent<WeaponControlComponent>(out var weapons))
            {
                if ("player".Equals(shootAt.Nickname, StringComparison.OrdinalIgnoreCase))
                {
                    manager.AttackingPlayer++;
                }

                var dist = Vector3.Distance(shootAt.Transform.Position, myPos);

                var gunRange = weapons.GetGunMaxRange() * 0.95f;
                weapons.AimPoint = GetAimPosition(shootAt, weapons, false); // Regular guns aim

                var missileMax = weapons.GetMissileMaxRange();
                var missileRange = Pilot?.Missile?.LaunchRange ?? missileMax;

                if (missileMax < missileRange)
                {
                    missileRange = missileMax;
                }

                // Fire Missiles
                if ((Pilot?.Missile?.MissileLaunchAllowOutOfRange ?? false) ||
                    dist <= missileRange)
                {
                    missileTimer -= time;

                    if (missileTimer <= 0)
                    {
                        weapons.FireMissiles(world);
                        missileTimer = ValueWithVariance(Pilot?.Missile?.LaunchIntervalTime,
                            Pilot?.Missile?.LaunchVariancePercent);
                        missileTimer = Pilot?.Missile?.LaunchIntervalTime ?? 0;
                    }
                }

                // Fire guns
                if (dist < gunRange)
                {
                    if (RunFireTimers((float) time))
                        FireWeaponGroups(weapons, world);
                }
            }
            else
            {
                // fireTimer = Pilot?.Gun?.FireIntervalTime ?? 0;
                // missileTimer = Pilot?.Missile?.LaunchIntervalTime ?? 0;
            }

            return shootAt;
        }

        internal static bool IsAvailableAttackTarget(GameObject other) =>
            (other.Flags & GameObjectFlags.Exists) != 0;

        private StateGraphEntry currentState = StateGraphEntry.NULL;
        private StateGraphEntry previousState = StateGraphEntry.NULL;

        private double timeInState = 0;
        private string lastTransitionTrace = "none";
        private string lastStateChangeReason = "initial";
        private string lastBlockReason = "none";

        public string GetDebugInfo()
        {
            string ls = lastShootAt == null ? "none" : lastShootAt.Nickname ?? "no nickname";
            var maxRange = 0f;

            if (Parent.TryGetComponent<WeaponControlComponent>(out var wp))
            {
                maxRange = wp.GetGunMaxRange() * 0.95f;
            }

            bool physActive = false;

            if (Parent.TryGetComponent<ShipPhysicsComponent>(out var ps))
            {
                physActive = ps.Active;
            }

            var formation = "";

            if (Parent.Formation != null)
            {
                formation = Parent.Formation.ToString();
            }

            // Debug weapon counts
            int totalGuns = 0;
            int autoTurrets = 0;
            int regularGuns = 0;

            foreach (var gun in Parent.EquipmentOfType<Gun>())
            {
                totalGuns++;

                if (gun.GunEquipment.Def.AutoTurret)
                {
                    autoTurrets++;
                }
                else
                {
                    regularGuns++;
                }
            }

            AutopilotBehaviors beh = AutopilotBehaviors.None;

            if (Parent.TryGetComponent<AutopilotComponent>(out var ap))
            {
                beh = ap.CurrentBehavior;
            }

            var directive = CurrentDirective?.GetDebugInfo() ?? "null";
            var directiveRunnerActive = Parent.TryGetComponent<DirectiveRunnerComponent>(out var directiveRunner) && directiveRunner.Active;
            var selectedTarget = Parent.GetComponent<SelectedTargetComponent>()?.Selected;
            var target = selectedTarget ?? lastShootAt;
            var targetLabel = target == null ? "none" : string.IsNullOrWhiteSpace(target.Nickname) ? $"#{target.NetID}" : $"{target.Nickname} #{target.NetID}";
            var graphWeights =
                $"Face={GetStateValue(currentState, StateGraphEntry.Face):0.###}, " +
                $"Trail={GetStateValue(currentState, StateGraphEntry.Trail):0.###}, " +
                $"Buzz={GetStateValue(currentState, StateGraphEntry.Buzz):0.###}, " +
                $"Evade={GetStateValue(currentState, StateGraphEntry.Evade):0.###}";

            // Show accuracy info for debugging
            float npcPower = Pilot?.Gun?.FireAccuracyPowerNpc ?? 0;
            float npcAngle = Pilot?.Gun?.FireAccuracyConeAngle ?? 0;
            var autoTurretController = Parent.GetComponent<SAutoTurretComponent>();
            var autoTurretsTracking = autoTurretController?.TrackingCount ?? 0;
            var autoTurretFireTimer = autoTurretController?.FireTimer ?? 0;
            var autoTurretInBurst = autoTurretController?.InBurst ?? false;

            return
                $"Autopilot: {beh}\nShooting At: {ls}\n" +
                $"NPC AI\n" +
                $"Target: {targetLabel}\nBlock Reason: {lastBlockReason}\n" +
                $"Directive: {directive}\nDirective Runner Active: {directiveRunnerActive}\n" +
                $"State: {currentState} (previous {previousState}, {timeInState:F2}s)\n" +
                $"State Change: {lastStateChangeReason}\nTransition Weights: {graphWeights}\n" +
                $"Transition Trace: {lastTransitionTrace}\n" +
                $"Max Range: {maxRange}\nPhys Active: {physActive}\n" +
                $"Weapons: {totalGuns} total ({regularGuns} regular, {autoTurrets} auto-turrets)\n" +
                $"Fire Timer: {fireTimer:F2}\n" +
                $"Auto-Turrets Tracking: {autoTurretsTracking}, Fire Timer: {autoTurretFireTimer:F2}\n" +
                $"NPC Base Power: {npcPower} (higher=more inaccuracy)\n" +
                $"NPC Base Angle: {npcAngle}\n" +
                $"InBurst: {inBurst}, Auto-Turret InBurst: {autoTurretInBurst}\n{formation}";
        }

        private void Transition(params StateGraphEntry[] possible)
        {
            var from = currentState;
            var trace = new List<string>();

            foreach (var e in possible)
            {
                var weight = GetStateValue(currentState, e);
                var roll = random.NextSingle();
                var selected = roll < weight;
                trace.Add($"{e}: roll={roll:0.###}, weight={weight:0.###}, {(selected ? "selected" : "rejected")}");

                if (selected)
                {
                    EnterState(e, $"transition from {from}");
                    lastTransitionTrace = string.Join("; ", trace);
                    break;
                }
            }

            if (from == currentState)
            {
                lastTransitionTrace = trace.Count == 0 ? "no candidates" : string.Join("; ", trace);
            }
        }

        private float evadeX = 0;
        private float evadeY = 0;
        private float evadeZ = 0;
        private Vector3 buzzDirection;
        private bool evadeThrust = false;

        private void EnterState(StateGraphEntry e, string reason)
        {
            previousState = currentState;
            currentState = e;
            timeInState = 0;
            lastStateChangeReason = reason;

            if (e == StateGraphEntry.Evade)
            {
                var turnThrottle = Pilot?.EvadeBreak?.TurnThrottle ?? 1;
                var rollThrottle = Pilot?.EvadeBreak?.RollThrottle ?? 1;
                evadeX = turnThrottle * random.Next(-1, 2);
                evadeY = turnThrottle * random.Next(-1, 2);
                evadeZ = rollThrottle * random.Next(-1, 2);
                evadeThrust = random.Next(0, 2) == 1;
            }
            else if (e == StateGraphEntry.Buzz)
            {
                buzzDirection = random.NextUnitVector();
            }
        }

        private void ResetStateGraphState(string reason)
        {
            if (currentState != StateGraphEntry.NULL)
            {
                previousState = currentState;
            }

            currentState = StateGraphEntry.NULL;
            timeInState = 0;
            lastStateChangeReason = reason;
        }

        private double damageTimer = 3;
        private float damageTaken = 0;

        public void TakingDamage(float amount)
        {
            damageTimer = 3;
            damageTaken += amount;

            if (damageTaken > 100 &&
                currentState != StateGraphEntry.Evade &&
                GetStateValue(currentState, StateGraphEntry.Evade) > 0)
            {
                lastTransitionTrace = $"damage trigger: damage={damageTaken:0.#}, evadeWeight={GetStateValue(currentState, StateGraphEntry.Evade):0.###}";
                EnterState(StateGraphEntry.Evade, $"damage trigger: {damageTaken:0.#}");
            }
        }

        public override void Update(double time, GameWorld world)
        {
            directiveElapsedSeconds += Math.Max(0, time);
            if (!Parent.TryGetComponent<AutopilotComponent>(out var ap))
            {
                lastBlockReason = "missing autopilot";
                return;
            }

            if (ap.CurrentBehavior == AutopilotBehaviors.Undock)
            {
                lastBlockReason = "undocking";
                return; // no npc yet
            }

            damageTimer -= time;

            if (damageTimer < 0)
            {
                damageTimer = 0;
                damageTaken = 0;
            }

            CurrentDirective?.Update(Parent, world, this, time);

            var shootAt = GetHostileAndFire(time, world);
            lastShootAt = shootAt;

            var runningDirective = Parent.TryGetComponent<DirectiveRunnerComponent>(out var directiveRunner) &&
                                   directiveRunner.Active;

            if (CurrentDirective != null ||
                runningDirective ||
                shootAt == null ||
                ap.CurrentBehavior == AutopilotBehaviors.Formation)
            {
                if (CurrentDirective != null)
                {
                    lastBlockReason = "directive active";
                }
                else if (runningDirective)
                {
                    lastBlockReason = "directive runner active";
                }
                else if (shootAt == null)
                {
                    lastBlockReason = "no hostile target";
                }
                else
                {
                    lastBlockReason = "formation";
                }

                ResetStateGraphState(lastBlockReason);
                return;
            }

            lastBlockReason = "none";

            var si = Parent.GetComponent<ShipSteeringComponent>()!;
            timeInState += time;

            bool canTransition = false;

            var mypos = Parent.Transform.Position;

            si.InThrottle = 0;
            si.InPitch = 0;
            si.InYaw = 0;
            si.InRoll = 0;
            si.Cruise = false;
            si.Thrust = false;

            switch (currentState)
            {
                case StateGraphEntry.NULL:
                    ap.Cancel();
                    canTransition = true;
                    break;
                case StateGraphEntry.Evade:
                    ap.Cancel();
                    si.InThrottle = 1;
                    si.Cruise = false;
                    si.Thrust = evadeThrust;
                    si.InPitch = evadeX;
                    si.InYaw = evadeY;
                    si.InRoll = evadeZ;
                    canTransition = timeInState >= (Pilot?.EvadeBreak?.Time ?? 5);
                    break;
                case StateGraphEntry.Buzz:
                {
                    var dist = Pilot?.BuzzPassBy?.DistanceToPassBy ?? 100;
                    var dest = shootAt.Transform.Transform(buzzDirection * dist);
                    ap.GotoVec(dest, GotoKind.GotoNoCruise, 1, 0);
                    canTransition = timeInState >= (Pilot?.BuzzPassBy?.PassByTime ?? 5) ||
                                    Vector3.DistanceSquared(dest, mypos) < 16;
                    break;
                }
                case StateGraphEntry.Face:
                case StateGraphEntry.Trail:
                    ap.GotoObject(shootAt, GotoKind.GotoNoCruise, 1, Pilot?.Trail?.Distance ?? 150);
                    canTransition = timeInState >= 5;
                    break;
                default:
                    canTransition = true;
                    break;
            }

            if (canTransition)
            {
                Transition(StateGraphEntry.Face, StateGraphEntry.Trail, StateGraphEntry.Buzz);
            }
        }

        public void DockWith(GameObject tgt, GameWorld world)
        {
            SetState(new AiDockState(tgt, GotoKind.Goto), world);
        }
    }
}
