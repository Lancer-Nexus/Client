// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Threading.Tasks.Dataflow;
using MessagePack;
using LibreLancer.Client;
using LibreLancer.Data;
using LibreLancer.Data.GameData;
using LibreLancer.Data.GameData.Items;
using LibreLancer.Data.GameData.World;
using LibreLancer.Data.Ini;
using LibreLancer.Data.Schema.MBases;
using LibreLancer.Data.Schema.Save;
using LibreLancer.Data.Schema.Solar;
using LibreLancer.Data.Schema.Ships;
using LibreLancer.Missions;
using LibreLancer.Net;
using LibreLancer.Net.Protocol;
using LibreLancer.Net.Protocol.RpcPackets;
using LibreLancer.Server.Components;
using LibreLancer.Server.RandomMissions;
using LibreLancer.World;
using LiteNetLib;
using DisconnectReason = LibreLancer.Net.DisconnectReason;
using Ship = LibreLancer.Data.GameData.Ship;
using StarSystem = LibreLancer.Data.GameData.World.StarSystem;
using SystemObject = LibreLancer.Data.GameData.World.SystemObject;

namespace LibreLancer.Server
{
    public class Player : IServerPlayer
    {
        public const float DefaultVisitDistance = 10000f;

        internal static bool CanLoadCharacterSystem(bool clusterTransfersEnabled, string? savedSystem,
            Func<string, bool> ownsSystem) =>
            !clusterTransfersEnabled ||
            (!string.IsNullOrWhiteSpace(savedSystem) && ownsSystem(savedSystem));

        // ID
        public int ID = 0;

        private static int _gid = 0;

        // Reference
        public IPacketClient Client;
        public GameServer Game;
        public SpacePlayer? Space;
        public BasesidePlayer? Baseside;

        private MissionRuntime? msnRuntime;
        private PreloadObject[] msnPreload = null!;
        private readonly DynamicThn thns = new();
        private bool jumpPending;
        private JumperNpc[]? pendingClusterJumpers;
        private ServerWorld? pendingClusterJumpSourceWorld;

        private ConcurrentQueue<Action> saveActions = new();
        private readonly object transferSync = new();
        private readonly object saveSync = new();
        private readonly SemaphoreSlim packetProcessingGate = new(1, 1);
        private Guid transferId;
        private long transferCharacterId;
        private Task<byte[]>? transferSnapshotTask;
        private int transferState;
        private int sourceDisconnected;
        private readonly long? transferLoginCharacterId;
        private readonly SaveGame? transferLoginSaveGame;
        private readonly LancerNexus.Protocol.NpcTransferSnapshot? transferLoginNpcSnapshot;

        private const int TransferActive = 0;
        private const int TransferFreezing = 1;
        private const int TransferFrozen = 2;
        private const int TransferReleased = 3;
        private const int ShutdownFrozen = 4;
        private const int MaxTransferSnapshotBytes = 16 * 1024 * 1024;

        public bool TransferInProgress => Volatile.Read(ref transferState) is TransferFreezing or TransferFrozen;
        public bool IsShutdownFrozen => Volatile.Read(ref transferState) == ShutdownFrozen;

        public (Guid TransferId, long CharacterId)? PendingTransfer
        {
            get
            {
                lock (transferSync)
                    return TransferInProgress && transferId != Guid.Empty && transferCharacterId > 0
                        ? (transferId, transferCharacterId)
                        : null;
            }
        }

        // State
        public NetCharacter? Character;

        public MPlayer MPlayer = null!;
        public DateTime StartTime;
        public string Name = "Player";
        public string SaveFolder = null!;
        public string System = null!;
        public string? Base;
        private string? locationRoom;
        public Vector3 Position;
        public Quaternion Orientation;
        public NetObjective Objective;
        public Vector3? ActiveRandomMissionPosition;

        public StoryProgress Story = null!;

        // Store so we can choose the correct character from the index
        public List<SelectableCharacter> CharacterList = null!;

        // Respawn?
        public bool Dead = false;

        private Guid playerGuid; //:)
        public Guid AccountId => playerGuid;
        // Populated exclusively from Gateway admission, never from a client chat payload.
        public Guid GatewaySessionId { get; internal set; }
        public Guid GatewayTransferId { get; internal set; }
        public long GatewayCharacterId { get; internal set; }
        public string? GatewayLeaseToken { get; internal set; }
        public long GatewayLeaseVersion { get; internal set; }
        public DateTimeOffset GatewayLeaseValidUntilUtc { get; internal set; }
        public long StableCharacterId => GatewayCharacterId > 0 ? GatewayCharacterId : Character?.ID ?? 0;
        private readonly ConcurrentDictionary<long, long> gatewayCharacterIds = new();
        private CancellationTokenSource? gatewayLeaseRenewalCancellation;
        private Task? gatewayLeaseRenewalTask;
        private readonly SemaphoreSlim gatewaySnapshotWriteGate = new(1, 1);
        private readonly SemaphoreSlim gatewayMarketTradeGate = new(1, 1);
        private int gatewayMarketTradeInProgress;
        private long gatewaySnapshotGeneration;
        private long gatewaySnapshotRevision;
        private long nextGatewaySnapshotUtcTicks;
        internal bool GatewayMarketTradeInProgress => Volatile.Read(ref gatewayMarketTradeInProgress) != 0;
        private int adminQueryRunning;
        private long lastAdminQuery;

        private void HandleAdminQuery(string text)
        {
            if (PermissionChatCommand.IsCommand(text))
            {
                HandlePermissionCommand(text);
                return;
            }
            void HandlePermissionCommand(string permissionText)
            {
                if (!PermissionChatCommand.TryParse(permissionText, Game.InstanceId, out var query) || query is null)
                {
                    rpcClient.OnConsoleMessage("Admin: /admin permission node <UUID> <allow|deny> <exact|wildcard|regex> <node> [global|instance]");
                    rpcClient.OnConsoleMessage("Admin: /admin permission group <assign|remove|promote|demote> <UUID> <group|ladder> [global|instance]");
                    rpcClient.OnConsoleMessage("Admin: /admin op <UUID> [global|instance] | /admin deop <UUID> [global|instance]");
                    return;
                }
                if (Interlocked.CompareExchange(ref adminQueryRunning, 1, 0) != 0)
                {
                    rpcClient.OnConsoleMessage("Admin: Anfrage läuft bereits.");
                    return;
                }
                var now = Environment.TickCount64;
                if (lastAdminQuery != 0 && now - lastAdminQuery < 2000)
                {
                    Interlocked.Exchange(ref adminQueryRunning, 0);
                    rpcClient.OnConsoleMessage("Admin: Bitte kurz warten.");
                    return;
                }
                lastAdminQuery = now;
                _ = Task.Run(async () =>
                {
                    try
                    {
                        var result = await Game.MutateAdministrationPermissionAsync(new GamePermissionMutationRequest(
                            AccountId, GatewaySessionId, StableCharacterId, GatewayTransferId, query));
                        rpcClient.OnConsoleMessage(result.Status switch
                        {
                            "ok" => "Admin: Rechteänderung synchronisiert.",
                            "sync_pending" => $"Admin: Rechteänderung gespeichert (Revision {result.Revision}); Instanzen gleichen ab.",
                            "denied" => "Admin: Keine Berechtigung permissions.manage.",
                            "conflict" => "Admin: Änderung steht im Konflikt mit dem aktuellen Gruppenmodell.",
                            _ => "Admin: Permissions-Dienst derzeit nicht verfügbar."
                        });
                    }
                    catch (Exception e)
                    {
                        FLLog.Warning("Administration", $"Permission command unavailable ({e.GetType().Name})");
                        rpcClient.OnConsoleMessage("Admin: Permissions-Dienst derzeit nicht erreichbar.");
                    }
                    finally { Interlocked.Exchange(ref adminQueryRunning, 0); }
                });
            }
            var query = LancerNexus.Protocol.AdminQuery.ParseChat(text);
            if (query == null)
            {
                rpcClient.OnConsoleMessage("Admin: /admin help | status | instances | instance <ID>");
                return;
            }
            if (Interlocked.CompareExchange(ref adminQueryRunning, 1, 0) != 0)
            {
                rpcClient.OnConsoleMessage("Admin: Anfrage läuft bereits.");
                return;
            }
            var now = Environment.TickCount64;
            if (lastAdminQuery != 0 && now - lastAdminQuery < 2000)
            {
                Interlocked.Exchange(ref adminQueryRunning, 0);
                rpcClient.OnConsoleMessage("Admin: Bitte kurz warten.");
                return;
            }
            lastAdminQuery = now;
            var characterId = StableCharacterId;
            _ = Task.Run(async () =>
            {
                try
                {
                    var result = await Game.QueryAdministrationAsync(new LancerNexus.Protocol.GameAdminQueryRequest
                    {
                        AccountId = AccountId, SessionId = GatewaySessionId, TransferId = GatewayTransferId,
                        CharacterId = characterId, Query = query
                    });
                    foreach (var line in result.Lines) rpcClient.OnConsoleMessage("Admin: " + line);
                }
                catch (Exception e)
                {
                    FLLog.Warning("Administration", $"Private admin query unavailable ({e.GetType().Name})");
                    rpcClient.OnConsoleMessage("Admin: Administration derzeit nicht erreichbar.");
                }
                finally { Interlocked.Exchange(ref adminQueryRunning, 0); }
            });
        }
        public NetResponseHandler ResponseHandler;

        private RemoteClientPlayer rpcClient;

        public RemoteClientPlayer RpcClient => rpcClient;

        public Player(IPacketClient client, GameServer game, Guid playerGuid, long? transferLoginCharacterId = null,
            SaveGame? transferLoginSaveGame = null,
            LancerNexus.Protocol.NpcTransferSnapshot? transferLoginNpcSnapshot = null,
            string? transferLeaseToken = null, long transferLeaseVersion = 0)
        {
            this.Client = client;
            this.Game = game;
            this.playerGuid = playerGuid;
            this.transferLoginCharacterId = transferLoginCharacterId;
            this.transferLoginSaveGame = transferLoginSaveGame;
            this.transferLoginNpcSnapshot = transferLoginNpcSnapshot;
            if (transferLoginCharacterId is > 0 && transferLeaseToken is not null && transferLeaseVersion > 0)
            {
                GatewayCharacterId = transferLoginCharacterId.Value;
                GatewayLeaseToken = transferLeaseToken;
                GatewayLeaseVersion = transferLeaseVersion;
                GatewayLeaseValidUntilUtc = DateTimeOffset.UtcNow.AddSeconds(10);
            }
            ID = Interlocked.Increment(ref _gid);
            ResponseHandler = new NetResponseHandler();
            rpcClient = new RemoteClientPlayer(client, ResponseHandler);
        }

        public void SetObjective(NetObjective objective, bool history)
        {
            FLLog.Info("Server", $"Set player objective to {objective.Kind}: {objective.Ids}");
            Objective = objective;
            rpcClient.SetObjective(objective, history);
        }

        public void SetManeuversLocked(bool locked)
        {
            rpcClient.SetManeuverLock(locked);
        }

        public void SetManeuverEnabled(ManeuverType maneuver, bool enabled)
        {
            rpcClient.SetManeuverEnabled(maneuver, enabled);
        }

        public void UpdateMissionRuntime(double elapsed)
        {
            if (Volatile.Read(ref transferState) != TransferActive)
                return;
            msnRuntime?.Update(elapsed);

            if (Space != null)
            {
                while (worldActions.Count > 0 && !Space.World.NPCs.HasPendingMissionSpawns(msnRuntime))
                    worldActions.Dequeue()();
            }
        }

        private void HandleBaseEntry(string baseName)
        {
            if (MissionRuntime != null)
            {
                FLLog.Info("Mission", $"Mission runtime handling base enter: {Story?.CurrentMission?.Nickname}");
                MissionRuntime.SpaceExit();
                MissionRuntime.BaseEnter(baseName);
                MissionRuntime.CheckMissionScript();
            }
            else
            {
                FLLog.Debug("Mission", "No mission runtime available during base enter");
            }
        }

        private void HandleSpaceEntry()
        {
            if (MissionRuntime != null)
            {
                MissionRuntime.PlayerLaunch();
                MissionRuntime.CheckMissionScript();
                MissionRuntime.EnteredSpace();
                MissionRuntime.CheckMissionScript();
            }
        }

        public void ShipKilledByPlayer(Ship ship)
        {
            Character!.IncrementShipKillCount(ship); // SP only
            using var nc = Character.BeginTransaction();

            switch (ship.ShipType)
            {
                case ShipType.Fighter:
                    nc.UpdateFightersKilled(Character.Statistics.FightersKilled + 1);
                    break;
                case ShipType.Freighter:
                    nc.UpdateFreightersKilled(Character.Statistics.FreightersKilled + 1);
                    break;
                case ShipType.Capital:
                    nc.UpdateBattleshipsKilled(Character.Statistics.BattleshipsKilled + 1);
                    break;
                case ShipType.Transport:
                    nc.UpdateTransportsKilled(Character.Statistics.TransportsKilled + 1);
                    break;
            }

            rpcClient.UpdateStatistics(Character.Statistics);
        }

        public bool InTradelane;

        public void StartTradelane(GameObject ring, Quaternion orientation)
        {
            rpcClient.StartTradelane(ring, orientation);
            InTradelane = true;
        }

        public void TradelaneRing(GameObject ring)
        {
            if (InTradelane)
                rpcClient.TradelaneRing(ring);
        }

        public void TradelaneDisrupted()
        {
            rpcClient.TradelaneDisrupted();
            InTradelane = false;
        }

        public void EndTradelane()
        {
            rpcClient.EndTradelane();
            InTradelane = false;
        }

        public void MissionSuccess()
        {
            if (Story?.CurrentMission == null)
            {
                msnRuntime = null;
                ActiveRandomMissionPosition = null;
                SetObjective(new NetObjective(), false);
                return;
            }

            loadTriggers = [];
            Story.Advance(this);
        }

        public void ResetMissionDockingRestrictions()
        {
            if (MPlayer == null)
                return;

            MPlayer.CanDock = 1;
            MPlayer.CanTl = 1;
            MPlayer.DockExceptions.Clear();
            MPlayer.TlExceptions.Clear();
            AllowedDockUpdate();
        }

        public void SPMissionFailure(int ids)
        {
            rpcClient.StoryMissionFailed(ids);
        }

        public MissionRuntime? MissionRuntime => msnRuntime;

        public void StartRandomMission(GeneratedRandomMission mission, NetMissionOffer netOffer)
        {
            ActiveRandomMissionPosition = mission.Parameters.TargetPosition;
            var missionNickname = $"random-{Guid.NewGuid():N}";
            msnRuntime = new MissionRuntime(mission.CreateScript(), this, [], missionNickname: missionNickname,
                generatedMissionState: mission.CaptureTransferState());
            rpcClient.SetActiveRandomMission(netOffer);
            // Keep the objective in the mission runtime as well as on the client. This
            // makes the accepted offer a real active mission and lets the normal space
            // gameplay objective handler build the best-path route on launch.
            msnRuntime.SetCurrentObjective(GeneratedRandomMission.TargetObjectiveNickname, false);
        }

        public bool AllowFreetimePopulation =>
            Story?.CurrentStory == null ||
            Story.CurrentMission == null ||
            Story.CurrentStory.CashUp > 0 ||
            Story.CurrentStory.Nickname.EndsWith("_loaded", StringComparison.OrdinalIgnoreCase);

        public void AddRTC(string rtc)
        {
            lock (thns)
            {
                thns.AddRTC(rtc);
                rpcClient.UpdateThns(thns.Pack());
            }
        }

        public void RemoveRTC(string rtc)
        {
            lock (thns)
            {
                thns.RemoveRTC(rtc);
                rpcClient.UpdateThns(thns.Pack());
            }
        }

        public void AddAmbient(string script, string room, string _base)
        {
            lock (thns)
            {
                thns.AddAmbient(script, room, _base);
                rpcClient.UpdateThns(thns.Pack());
            }
        }

        public void RemoveAmbient(string script)
        {
            lock (thns)
            {
                thns.RemoveAmbient(script);
                rpcClient.UpdateThns(thns.Pack());
            }
        }

        void IServerPlayer.RTCComplete(string rtc)
        {
            lock (thns)
            {
                thns.RemoveRTC(rtc);
                rpcClient.UpdateThns(thns.Pack());
                msnRuntime?.FinishRTC(rtc);
            }
        }

        void IServerPlayer.StoryNPCSelect(string name, string room, string _base)
        {
            msnRuntime?.StoryNPCSelect(name, room, _base);
        }

        void IServerPlayer.BaseNpcInteract(string _base, string room, string npc, int optionId)
        {
            HandleBaseNpcInteraction(_base, room, npc, optionId);
        }

        void IServerPlayer.BaseNpcAccept(string _base, string room, string npc, int optionId)
        {
            HandleBaseNpcInteraction(_base, room, npc, optionId, false);
        }

        void IServerPlayer.AcceptMissionOffer(int seed)
        {
            Baseside?.AcceptMissionOffer(seed);
        }

        void IServerPlayer.ClosedPopup(string id)
        {
            msnRuntime?.ClosePopup(id);
        }

        void IServerPlayer.LineSpoken(uint hash)
        {
            msnRuntime?.LineFinished(hash);
        }

        void IServerPlayer.OnLocationEnter(string _base, string room)
        {
            locationRoom = room;
            msnRuntime?.EnterLocation(room, _base);
        }

        void IServerPlayer.OnLocationExit(string _base, string room)
        {
            if (locationRoom?.Equals(room, StringComparison.OrdinalIgnoreCase) == true)
                locationRoom = null;
            msnRuntime?.ExitLocation(room, _base);
        }

        private void HandleBaseNpcInteraction(string _base, string room, string npcName, int optionId,
            bool showDialog = true)
        {
            FLLog.Info("NPC", $"NPC interaction request: base={_base}, room={room}, npc={npcName}, option={optionId}, currentBase={Base}, currentRoom={locationRoom}");

            if (Base != null && !string.Equals(Base, _base, StringComparison.OrdinalIgnoreCase))
            {
                FLLog.Warning("NPC", $"Ignoring NPC interaction outside current base: requested={_base}, current={Base}");
                return;
            }

            var baseName = Base ?? _base;
            var baseData = Game.GameData.Items.Bases.Get(baseName) ?? Game.GameData.Items.Bases.Get(_base);
            if (baseData == null)
            {
                FLLog.Warning("NPC", $"NPC interaction base data not found: {_base}");
                return;
            }

            var roomData = baseData.Rooms.Get(room) ?? baseData.Rooms.Get(locationRoom);
            var npc = roomData?.Npcs.FirstOrDefault(x =>
                x.Nickname.Equals(npcName, StringComparison.OrdinalIgnoreCase));

            if (npc == null)
            {
                roomData = baseData.Rooms.FirstOrDefault(x => x.Npcs.Any(n =>
                    n.Nickname.Equals(npcName, StringComparison.OrdinalIgnoreCase)));
                npc = roomData?.Npcs.FirstOrDefault(x =>
                    x.Nickname.Equals(npcName, StringComparison.OrdinalIgnoreCase));
            }

            if (npc == null)
            {
                FLLog.Warning("NPC", $"NPC not found in base data: base={_base}, requestedRoom={room}, currentRoom={locationRoom}, npc={npcName}");
                rpcClient.ShowBaseNpcDialog(new NetBaseNpcDialog { Npc = npcName });
                return;
            }

            var interactionRoom = roomData!.Nickname;
            if (optionId == 0 || !showDialog)
                IncrementNpcTalk(npc, baseName, interactionRoom);
            var contents = ResolveNpcOption(
                npc,
                optionId,
                out var focusSystemHash,
                out var focusObjectHash);
            if (optionId == 0)
                contents = GetNextKnowledge(npc)?.Ids2 ?? GetNextRumor(npc);
            if (!showDialog)
            {
                if (focusSystemHash != 0 && focusObjectHash != 0)
                {
                    FLLog.Info("NPC", $"Knowledge accepted: npc={npc.Nickname}, system={focusSystemHash}, object={focusObjectHash}");
                    rpcClient.ShowBaseNpcDialog(new NetBaseNpcDialog
                    {
                        Npc = npc.Nickname,
                        FocusSystemHash = focusSystemHash,
                        FocusObjectHash = focusObjectHash
                    });
                }
                else if (BaseNpcOptionId.Type(optionId) == BaseNpcOptionType.Knowledge)
                {
                    var index = BaseNpcOptionId.Index(optionId);
                    FLLog.Warning("NPC", $"Knowledge accepted without map focus: npc={npc.Nickname}, option={optionId}, objects={string.Join(",", npc.Know.ElementAtOrDefault(index)?.Objects ?? [])}");
                }
                return;
            }

            var dialog = BuildNpcDialog(
                npc,
                _base,
                interactionRoom,
                contents,
                focusSystemHash,
                focusObjectHash);
            FLLog.Info("NPC", $"Sending NPC dialog: npc={npc.Nickname}, room={interactionRoom}, contents={dialog.Contents}, options={dialog.Options.Length}");
            rpcClient.ShowBaseNpcDialog(dialog);
        }

        private NetBaseNpcDialog BuildNpcDialog(
            BaseNpc npc,
            string _base,
            string room,
            int contents,
            uint focusSystemHash = 0,
            uint focusObjectHash = 0)
        {
            var options = new List<NetBaseNpcOption>();
            var reputation = Character?.Reputation.GetReputation(npc.Affiliation) ?? 0;
            var rumorThreshold = BaseNpcRules.RumorReputationThreshold(npc.Affiliation);

            if (contents != 0)
            {
                var knowledgeIndex = npc.Know.FindIndex(x => x.Ids2 == contents);
                if (knowledgeIndex >= 0)
                {
                    var know = npc.Know[knowledgeIndex];
                    if (know.Ids1 != 0 && know.Ids2 != 0 &&
                        !HasRumor(know.Ids2) && reputation >= know.RepThreshold)
                    {
                        options.Add(new NetBaseNpcOption
                        {
                            Id = BaseNpcOptionId.Encode(
                                knowledgeIndex,
                                BaseNpcOptionType.Knowledge),
                            Kind = BaseNpcOptionKind.Knowledge,
                            Text = know.Ids1,
                            Contents = know.Ids2,
                            Price = know.Price,
                            ObjectNames = GetKnowledgeObjectNames(know)
                        });
                    }
                }
                else
                {
                    var rumorIndex = npc.Rumors.FindIndex(x => x.Ids == contents);
                    if (rumorIndex >= 0)
                    {
                        options.Add(new NetBaseNpcOption
                        {
                            Id = BaseNpcOptionId.Encode(
                                rumorIndex,
                                BaseNpcOptionType.Rumor),
                            Kind = BaseNpcOptionKind.Rumor,
                            Text = contents,
                            Contents = contents
                        });
                    }
                }
            }

            if (options.Count == 0)
            {
                for (var i = 0; i < npc.Rumors.Count; i++)
                {
                    var rumor = npc.Rumors[i];
                    if (HasRumor(rumor.Ids) || !RumorAvailable(rumor) || reputation < rumorThreshold)
                        continue;

                    options.Add(new NetBaseNpcOption
                    {
                        Id = BaseNpcOptionId.Encode(i, BaseNpcOptionType.Rumor),
                        Kind = BaseNpcOptionKind.Rumor,
                        Text = rumor.Ids,
                        Contents = rumor.Ids
                    });
                }

                for (var i = 0; i < npc.Bribes.Count; i++)
                {
                    var bribe = npc.Bribes[i];
                    if (Character == null || !BaseNpcRules.IsBribeAvailable(bribe, Character.Reputation))
                        continue;

                    options.Add(NetBaseNpcOption.ForBribe(i, bribe));
                }

                for (var i = 0; i < npc.Know.Count; i++)
                {
                    var know = npc.Know[i];
                    if (know.Ids1 == 0 || know.Ids2 == 0 ||
                        HasRumor(know.Ids2) || reputation < know.RepThreshold)
                        continue;

                    options.Add(new NetBaseNpcOption
                    {
                        Id = BaseNpcOptionId.Encode(i, BaseNpcOptionType.Knowledge),
                        Kind = BaseNpcOptionKind.Knowledge,
                        Text = know.Ids1,
                        Contents = know.Ids2,
                        Price = know.Price,
                        ObjectNames = GetKnowledgeObjectNames(know)
                    });
                }

                if (npc.Mission != null && Baseside?.NetMissionOffers.Length > 0)
                {
                    options.Add(new NetBaseNpcOption
                    {
                        Id = 0,
                        Kind = BaseNpcOptionKind.Mission,
                        Text = 1350
                    });
                }
            }

            return new NetBaseNpcDialog
            {
                Npc = npc.Nickname,
                IndividualName = npc.IndividualName,
                Contents = options.Any(x => x.Kind == BaseNpcOptionKind.Knowledge) ? 0 : contents,
                Options = options.ToArray(),
                FocusSystemHash = focusSystemHash,
                FocusObjectHash = focusObjectHash
            };
        }

        private int GetNextRumor(BaseNpc npc)
        {
            var reputation = Character?.Reputation.GetReputation(npc.Affiliation) ?? 0;
            var rumorThreshold = BaseNpcRules.RumorReputationThreshold(npc.Affiliation);
            var rumors = npc.Rumors
                .Where(rumor => rumor.Ids != 0 &&
                                !HasRumor(rumor.Ids) &&
                                RumorAvailable(rumor) &&
                                reputation >= rumorThreshold)
                .ToArray();
            return rumors.Length == 0 ? 0 : rumors[Random.Shared.Next(rumors.Length)].Ids;
        }

        private NpcKnow? GetNextKnowledge(BaseNpc npc)
        {
            var reputation = Character?.Reputation.GetReputation(npc.Affiliation) ?? 0;
            return npc.Know.FirstOrDefault(know =>
                know.Ids1 != 0 &&
                know.Ids2 != 0 &&
                !HasRumor(know.Ids2) &&
                reputation >= know.RepThreshold);
        }

        private string[] GetKnowledgeObjectNames(NpcKnow know)
        {
            var names = new List<string>();
            foreach (var objectNickname in know.Objects)
            {
                var systemObject = Game.GameData.Items.Systems
                    .SelectMany(system => system.Objects)
                    .FirstOrDefault(obj => obj.Nickname.Equals(
                        objectNickname,
                        StringComparison.OrdinalIgnoreCase));
                var objectName = systemObject == null
                    ? ""
                    : Game.GameData.GetString(systemObject.IdsName);
                names.Add(string.IsNullOrWhiteSpace(objectName)
                    ? objectNickname
                    : objectName);
            }

            return names.ToArray();
        }

        private int ResolveNpcOption(
            BaseNpc npc,
            int optionId,
            out uint focusSystemHash,
            out uint focusObjectHash)
        {
            focusSystemHash = 0;
            focusObjectHash = 0;

            var type = BaseNpcOptionId.Type(optionId);
            var index = BaseNpcOptionId.Index(optionId);

            if (type == BaseNpcOptionType.Rumor)
            {
                if (index >= 0 && index < npc.Rumors.Count)
                {
                    var rumor = npc.Rumors[index];
                    var reputation = Character?.Reputation.GetReputation(npc.Affiliation) ?? 0;
                    if (!HasRumor(rumor.Ids) && RumorAvailable(rumor) &&
                        reputation >= BaseNpcRules.RumorReputationThreshold(npc.Affiliation))
                    {
                        MPlayer.Rumors.Add(new SaveRumor(new HashValue(rumor.Ids), 1));
                        return rumor.Ids;
                    }
                }
            }
            else if (type == BaseNpcOptionType.Bribe)
            {
                if (index >= 0 && index < npc.Bribes.Count)
                {
                    var bribe = npc.Bribes[index];
                    if (Character != null &&
                        BaseNpcRules.IsBribeAvailable(bribe, Character.Reputation) &&
                        Character.Credits >= bribe.Price)
                    {
                        using var transaction = Character.BeginTransaction();
                        transaction.UpdateCredits(Character.Credits - bribe.Price);
                        transaction.UpdateReputation(bribe.Faction!, BaseNpcRules.BribeReputation);
                        UpdateCurrentInventory();
                        UpdateCurrentReputations();
                        return bribe.Ids;
                    }
                }
            }
            else if (type == BaseNpcOptionType.Knowledge)
            {
                if (index >= 0 && index < npc.Know.Count)
                {
                    var know = npc.Know[index];
                    var reputation = Character?.Reputation.GetReputation(npc.Affiliation) ?? 0;
                    if (HasRumor(know.Ids2))
                    {
                        (focusSystemHash, focusObjectHash) = RevealKnownObjects(know.Objects);
                        FLLog.Info("NPC", $"Knowledge already known; restoring map focus: ids={know.Ids2}");
                        return know.Ids2;
                    }

                    if (reputation >= know.RepThreshold &&
                        Character != null && Character.Credits >= know.Price)
                    {
                        using (var transaction = Character.BeginTransaction())
                        {
                            transaction.UpdateCredits(Character.Credits - know.Price);
                            MPlayer.Rumors.Add(new SaveRumor(new HashValue(know.Ids2), 1));
                        }

                        UpdateCurrentInventory();
                        (focusSystemHash, focusObjectHash) = RevealKnownObjects(know.Objects);
                        return know.Ids2;
                    }

                    FLLog.Warning("NPC", $"Knowledge purchase rejected: npc={npc.Nickname}, ids={know.Ids2}, credits={Character?.Credits ?? 0}, price={know.Price}, reputation={reputation}, threshold={know.RepThreshold}");
                }
            }

            return 0;
        }

        private (uint SystemHash, uint ObjectHash) RevealKnownObjects(IEnumerable<string> objectNames)
        {
            uint focusSystemHash = 0;
            uint focusObjectHash = 0;

            foreach (var objectName in objectNames)
            {
                StarSystem? targetSystem = null;
                SystemObject? targetObject = null;
                foreach (var system in Game.GameData.Items.Systems)
                {
                    targetObject = system.Objects.FirstOrDefault(obj =>
                        obj.Nickname.Equals(objectName, StringComparison.OrdinalIgnoreCase));
                    if (targetObject == null)
                        continue;

                    targetSystem = system;
                    break;
                }

                if (targetSystem == null || targetObject == null)
                {
                    FLLog.Warning("NPC", $"Known NPC location not found: {objectName}");
                    continue;
                }

                if (targetObject.Archetype == null)
                {
                    FLLog.Warning("NPC", $"Known NPC location has no archetype: {objectName}");
                    continue;
                }

                if (!targetObject.Archetype.CanVisit)
                {
                    FLLog.Warning("NPC", $"Known NPC location is not visitable: {objectName}, type={targetObject.Archetype.Type}");
                    continue;
                }

                var objectHash = FLHash.CreateID(targetObject.Nickname);
                VisitObject(targetSystem, targetObject, objectHash);

                if (focusObjectHash == 0)
                {
                    focusSystemHash = targetSystem.CRC;
                    focusObjectHash = objectHash;
                    FLLog.Info("NPC", $"Known NPC map focus resolved: object={targetObject.Nickname}, system={targetSystem.Nickname}, systemHash={focusSystemHash}, objectHash={focusObjectHash}");
                }
            }

            return (focusSystemHash, focusObjectHash);
        }

        private bool RumorAvailable(BaseNpcRumor rumor)
        {
            var mission = Story?.MissionNum ?? 0;
            if (rumor.Start != null && mission < rumor.Start.Index)
                return false;
            if (rumor.End != null && mission > rumor.End.Index)
                return false;
            return true;
        }

        private bool HasRumor(int ids)
        {
            var hash = new HashValue(ids);
            return MPlayer.Rumors.Any(x => x.Item == hash);
        }

        private void IncrementNpcTalk(BaseNpc npc, string _base, string room)
        {
            var npcHash = new HashValue(npc.Nickname);
            var locationHash = new HashValue(FLHash.CreateLocationID(_base, room));
            var index = MPlayer.VNPCs.FindIndex(x => x.ItemA == npcHash && x.ItemB == locationHash);
            if (index < 0)
            {
                MPlayer.VNPCs.Add(new VNPC(npcHash, locationHash, 1, 0));
                return;
            }

            var old = MPlayer.VNPCs[index];
            MPlayer.VNPCs[index] = old with { Unknown1 = old.Unknown1 + 1 };
        }

        public ulong GetShipWorth()
        {
            if (Character!.Ship == null)
                return 0;
            return (ulong) (Game.GameData.Items.GetShipPrice(Character.Ship) * TradeConstants.SHIP_RESALE_MULTIPLIER);
        }

        public long CalculateNetWorth()
        {
            var worth = Character!.Credits + (long) GetShipWorth();

            foreach (var item in Character.Items)
            {
                if (item.Equipment!.Good == null)
                {
                    continue;
                }

                long unitPrice = item.Equipment.Good.Ini.Price;
                if (item.Equipment is not CommodityEquipment)
                    unitPrice = (long) (unitPrice * TradeConstants.EQUIP_RESALE_MULTIPLIER);
                worth += unitPrice * item.Count;
            }

            return worth;
        }

        private void BeginGame(NetCharacter c, SaveGame? sg)
        {
            // Disconnect can save immediately if an initial RPC fails. Hydrate
            // the location before exposing this character to that cleanup path.
            Base = c.Base;
            System = c.System!;
            Position = c.Position;
            Orientation = c.Orientation == Quaternion.Zero ? Quaternion.Identity : c.Orientation;
            Character = c;
            MPlayer = sg?.MPlayer ?? new() { CanDock = 1, CanTl = 1 };
            StartTime = DateTime.UtcNow;
            Name = Character.Name!;
            rpcClient.UpdatePlayTime(c.Time, StartTime);
            rpcClient.UpdateBaselinePrices(Game.BaselineGoodPrices);
            UpdateCurrentReputations();
            UpdateCurrentInventory();
            rpcClient.UpdateStatistics(c.Statistics);

            if (SinglePlayer)
            {
                rpcClient.UpdateVisits(new VisitBundle() { Visits = c.GetAllVisitFlags() });
            }
            else
            {
                rpcClient.UpdateVisits(VisitBundle.Compress(c.GetAllVisitFlags()));
            }


            foreach (var player in Game.AllPlayers.Where(x => x != this))
            {
                player.RpcClient.OnPlayerJoin(ID, Name!);
            }

            rpcClient.ListPlayers(false);

            if (sg != null)
            {
                var missionTransferState = transferLoginNpcSnapshot is null
                    ? null
                    : MessagePackSerializer.Deserialize<LancerNexus.Protocol.NpcMissionRuntimeStateV1>(
                        transferLoginNpcSnapshot.MissionRuntimeState,
                        MessagePackSerializerOptions.Standard.WithSecurity(MessagePackSecurity.UntrustedData));
                InitStory(sg, missionTransferState);
            }

            rpcClient.UpdateCharacterProgress((int) Character.Rank, (long) (Story?.NextLevelWorth ?? -1));
            AllowedDockUpdate();

            if (Base != null)
            {
                PlayerEnterBase();
            }
            else
            {
                SpaceInitialSpawn(null);
            }

            Game.PublishServerEvent(new ServerEvent
            {
                Type = ServerEventType.CharacterConnected,
                TimeUtc = DateTime.UtcNow,
                Payload = new CharacterConnectedEventPayload(this)
            });
        }

        public void OpenSaveGame(SaveGame sg)
        {
            if (File.Exists(Path.Combine(SaveFolder, "AutoSave.fl")))
            {
                rpcClient.SPSetAutosave(Path.Combine(SaveFolder, "AutoSave.fl"));
            }

            BeginGame(NetCharacter.OpenSaveGame(Game, sg), sg);
        }

        public void AddCash(long credits)
        {
            if (Character == null) return;

            using var c = Character.BeginTransaction();

            c.UpdateCredits(Character.Credits + credits);

        }

        private void SpaceInitialSpawn(SaveGame? sg)
        {
            FLLog.Info("SpawnFlow", "Initial spawn requested.");
            ClearScan();
            var sys = Game.GameData.Items.Systems.Get(System);
            Game.Worlds.RequestWorld(sys!, (world) =>
            {
                FLLog.Info("SpawnFlow", "Initial spawn world callback received.");
                Space = new SpacePlayer(world, this);
                world.EnqueueAction(() =>
                {
                    if (transferLoginNpcSnapshot != null)
                    {
                        if (MissionRuntime == null)
                        {
                            FLLog.Error("NPC Transfer", "Target mission runtime was not restored before NPC activation.");
                            Client.Disconnect(DisconnectReason.LoginError);
                            return;
                        }
                    }
                    rpcClient.SpawnPlayer(ID, System, world.GameWorld.CrcTranslation.ToArray(), Objective, Position,
                        Orientation, Character!.GetDestroyedParts(), world.CurrentTick);
                    FLLog.Info("SpawnFlow", "Initial SpawnPlayer RPC queued.");
                    var pship = world.SpawnPlayer(this, Position, Orientation);
                    if (transferLoginNpcSnapshot != null)
                    {
                        try
                        {
                            var arrivingNpcs = GameServer.RebaseNpcSnapshotAtArrival(transferLoginNpcSnapshot, world);
                            world.NPCs.RestoreTransfer(arrivingNpcs, MissionRuntime);
                        }
                        catch (Exception error)
                        {
                            FLLog.Error("NPC Transfer", $"Could not activate committed NPC transfer: {error.Message}");
                            Client.Disconnect(DisconnectReason.LoginError);
                            return;
                        }
                    }
                    world.Population.PopulateInitialAroundPlayer(pship);

                    // Ensure mission runtime is properly initialized when spawning in space
                    HandleSpaceEntry();
                    if (transferLoginNpcSnapshot != null)
                    {
                        try
                        {
                            Game.MarkNpcTransferActivated(transferLoginNpcSnapshot.TransferId);
                        }
                        catch (Exception error)
                        {
                            FLLog.Error("NPC Transfer", $"Could not persist activation receipt: {error.Message}");
                            Client.Disconnect(DisconnectReason.LoginError);
                        }
                    }
                });
            }, msnPreload);
        }

        private IEnumerable<NetSoldShip> GetSoldShips()
        {
            var b = Game.GameData.Items.Bases.Get(Base)!;

            foreach (var s in b.SoldShips)
            {
                ulong goodsPrice = 0;

                foreach (var eq in s.Package.Addons)
                {
                    goodsPrice += (ulong) ((long) b.GetUnitPrice(eq.Equipment) * eq.Amount);
                }

                yield return new NetSoldShip()
                {
                    ShipCRC = (int)s.Package.Ship.CRC,
                    PackageCRC = (int) FLHash.CreateID(s.Package.Nickname),
                    HullPrice = (ulong) s.Package.BasePrice,
                    PackagePrice = (ulong) s.Package.BasePrice + goodsPrice,
                    Rank = s.Rank
                };
            }
        }

        private void PlayerEnterBase()
        {
            // load base
            Space = null;
            Baseside = new BasesidePlayer(this, Game.GameData.Items.Bases.Get(Base)!);
            // fetch news articles
            var news = new List<NewsArticle>();

            foreach (var x in Game.GameData.Items.News.QueryNews(
                         Baseside.BaseData!, Story?.MissionNum ?? (Game.GameData.Items.Ini.Storyline.Items.Count - 1)))
            {
                news.Add(new NewsArticle()
                {
                    Icon = x.Icon!, Headline = x.Headline,
                    Logo = x.Logo!, Text = x.Text
                });
            }

            // update
            using (var c = Character!.BeginTransaction())
            {
                c.UpdatePosition(Base, System, Position, Orientation);
                c.VisitBase(Baseside.BaseData!.CRC);
            }

            HandleBaseEntry(Base!);

            // send to player
            lock (thns)
            {
                rpcClient.UpdateStatistics(Character.Statistics);
                rpcClient.BaseEnter(Base!, Objective, thns.Pack(), news.ToArray(), Baseside.BaseData.SoldGoods
                    .Select(x => new SoldGood()
                    {
                        GoodCRC = FLHash.CreateID(x.Good.Ini.Nickname),
                        Price = x.Price,
                        Rank = x.Rank,
                        Rep = x.Rep,
                        ForSale = x.ForSale
                    }).ToArray(), GetSoldShips().ToArray(), Baseside.NetMissionOffers,
                    Character.GetDestroyedParts(), Game.DynamicMarketV1Enabled);
            }
        }

        private uint[] loadTriggers = null!;

        public void LoadMission(LancerNexus.Protocol.NpcMissionRuntimeStateV1? transferState = null)
        {
            if (Story?.CurrentMission != null)
            {
                FLLog.Info("Mission",
                    $"Loading mission: {Story.CurrentMission.Nickname} with {loadTriggers?.Length ?? 0} saved triggers");

                // Load the mission script
                var missionIni = Game.GameData.Items.Ini.LoadMissionIni(Story.CurrentMission);
                msnRuntime = new MissionRuntime(new(missionIni!, Game.GameData.Items), this, loadTriggers!,
                    transferState, Story.CurrentMission.Nickname);
                msnPreload = msnRuntime.Script.CalculatePreloads(Game.GameData);
                // rpcClient.SetPreloads(msnPreload); // TODO: Re-implement

                // Ensure mission runtime is properly initialized
                if (transferState == null)
                    msnRuntime.Update(0.0);
                if (transferState != null)
                    msnRuntime.GiveNNObjectives();

                // Debug: Log the mission script details
                FLLog.Debug("Mission",
                    $"Mission script loaded: {missionIni!.Ships.Count} ships, {missionIni.Solars.Count} solars, {missionIni.NPCs.Count} NPCs");

                // If we're in space, trigger mission events to restore state
                if (Space != null)
                {
                    FLLog.Info("Mission",
                        $"Initializing mission runtime in space for mission: {Story.CurrentMission.Nickname}");

                    HandleSpaceEntry();

                    // Give the mission runtime a chance to process initial triggers
                    msnRuntime.Update(0.1);
                }
                else
                {
                    FLLog.Debug("Mission", "Mission loaded but not in space - will restore when entering space");
                }
            }
            else
            {
                FLLog.Debug("Mission", "No mission to load - CurrentMission is null");
            }
        }

        public void UpdateProgress()
        {
            rpcClient.UpdateCharacterProgress((int) Character!.Rank, (long) (Story?.NextLevelWorth ?? -1));
        }

        private void InitStory(SaveGame sg, LancerNexus.Protocol.NpcMissionRuntimeStateV1? transferState = null)
        {
            var msn = sg.StoryInfo?.Mission ?? "No_Mission";
            var missionNum = sg.StoryInfo?.MissionNum ?? 0;

            Story = new StoryProgress();
            var storyline = Game.GameData.Items.Ini.Storyline;

            missionNum = Math.Clamp(missionNum, 0, storyline.Items.Count - 1);

            if (Game.GameData.Items.Ini.ContentDll.AlwaysMission13)
            {
                missionNum = 41;
                msn = "Mission_13";
            }

            if (!msn.Equals("No_Mission", StringComparison.OrdinalIgnoreCase))
            {
                Story.CurrentMission = storyline.Missions.FirstOrDefault(x =>
                    x.Nickname.Equals(msn, StringComparison.OrdinalIgnoreCase));
            }

            if (missionNum < storyline.Items.Count)
            {
                Story.CurrentStory = storyline.Items[missionNum];
            }

            Story.MissionNum = missionNum;
            Story.NextLevelWorth = (sg.StoryInfo?.DeltaWorth ?? -1);

            lock (thns)
            {
                thns.Reset();

                if (sg.MissionState != null)
                {
                    foreach (var rtc in sg.MissionState.Rtcs)
                        thns.AddRTC(rtc.Script!);

                    foreach (var amb in sg.MissionState.Ambients)
                    {
                        var _base = Game.GameData.Items.Bases.Get(amb.Base.Hash);
                        var room = _base!.Rooms.Get(amb.Room.Hash);
                        thns.AddAmbient(amb.Script!, room!.Nickname, _base.Nickname);
                    }
                }
            }

            FLLog.Debug("Story", $"{Story.CurrentStory.Nickname}, {Story.MissionNum}");

            loadTriggers = sg.TriggerSave.Select(x => (uint) x.Trigger).ToArray();

            // Only load mission if we have a valid mission
            if (transferState?.GeneratedMission is { } generatedMission)
            {
                ActiveRandomMissionPosition = new Vector3(generatedMission.TargetPosition.X,
                    generatedMission.TargetPosition.Y, generatedMission.TargetPosition.Z);
                var script = GeneratedRandomMission.CreateTransferScript(Game.GameData.Items, generatedMission);
                msnRuntime = new MissionRuntime(script, this, [], transferState, transferState.MissionNickname,
                    generatedMission);
                msnPreload = msnRuntime.Script.CalculatePreloads(Game.GameData);
                var offerFaction = Game.GameData.Items.Factions.Get(generatedMission.OfferFactionNickname)
                    ?? throw new InvalidDataException("Generated mission offer faction is unavailable on the target.");
                var destinationSystem = Game.GameData.Items.Systems.Get(generatedMission.DestinationSystemNickname)
                    ?? throw new InvalidDataException("Generated mission destination system is unavailable on the target.");
                rpcClient.SetActiveRandomMission(new NetMissionOffer
                {
                    Id = generatedMission.Id,
                    FactionIdsName = offerFaction.IdsName,
                    SystemIdsName = destinationSystem.IdsName,
                    Reward = generatedMission.Reward,
                    MissionType = generatedMission.MissionType,
                    OfferText = generatedMission.OfferText,
                    TargetName = generatedMission.TargetName
                });
                msnRuntime.GiveNNObjectives();
                if (Space != null)
                {
                    HandleSpaceEntry();
                    msnRuntime.Update(0.1);
                }
            }
            else if (Story?.CurrentMission != null)
            {
                LoadMission(transferState);
            }
            else
            {
                FLLog.Debug("Mission",
                    $"Not loading mission: CurrentMission={Story?.CurrentMission?.Nickname}, Base={Base}");
            }
        }

        private Queue<Action> worldActions = new();

        public void MissionWorldAction(Action a)
        {
            worldActions.Enqueue(a);
        }

        internal void DrainMissionWorldActionsForTransfer()
        {
            while (worldActions.Count > 0)
            {
                if (Space?.World.NPCs.HasPendingMissionSpawns(msnRuntime) == true)
                    throw new InvalidOperationException("Mission NPC identity allocation is still pending.");
                worldActions.Dequeue()();
            }
            if (Space?.World.NPCs.HasPendingMissionSpawns(msnRuntime) == true)
                throw new InvalidOperationException("Mission NPC identity allocation is still pending.");
        }

        private async Task LoadGatewayCharacterRosterAsync()
        {
            var localByName = CharacterList.ToDictionary(character => character.Name, StringComparer.Ordinal);
            var gatewayRoster = await Game.ListGatewayCharactersAsync(playerGuid, GatewaySessionId);
            var reconciled = new List<SelectableCharacter>(gatewayRoster.Length);
            var identityMap = new Dictionary<long, long>();
            foreach (var entry in gatewayRoster)
            {
                localByName.TryGetValue(entry.DisplayName, out var local);
                SelectableCharacter selectable;
                if (local is not null)
                {
                    selectable = local;
                }
                else
                {
                    var preview = await Game.ReadCharacterPreviewAsync(playerGuid, GatewaySessionId,
                        entry.CharacterId);
                    if (preview is null)
                    {
                        FLLog.Warning("Gateway", $"Character '{entry.DisplayName}' has no local cache or Gateway snapshot and was omitted from this instance's roster.");
                        continue;
                    }
                    var save = SaveGame.FromString($"gateway-preview-{entry.CharacterId}.fl",
                        new UTF8Encoding(false, true).GetString(preview.Payload));
                    if (save.Player?.Name is not { } storedName ||
                        !storedName.Equals(entry.DisplayName, StringComparison.Ordinal))
                        throw new InvalidDataException("Gateway character preview name does not match its roster identity.");
                    var localId = await Game.Database.EnsureGatewayCharacterCacheAsync(playerGuid,
                        entry.DisplayName, db => NetCharacter.SaveToDbCharacter(Game, save, db));
                    selectable = NetCharacter.OpenSaveGame(Game, save, localId).ToSelectable();
                }
                reconciled.Add(selectable);
                identityMap[selectable.Id] = entry.CharacterId;
            }
            CharacterList = reconciled;
            gatewayCharacterIds.Clear();
            foreach (var pair in identityMap)
                gatewayCharacterIds[pair.Key] = pair.Value;
        }

        public async Task OnLoggedIn()
        {
            try
            {
                FLLog.Info("Server", "Account logged in");
                CharacterList = (await Game.Database.PlayerLogin(playerGuid))!;

                if (CharacterList == null)
                {
                    FLLog.Info("Server", $"Account {playerGuid} is banned, kicking.");
                    Client.Disconnect(DisconnectReason.Banned);

                    Game.PublishServerEvent(new ServerEvent
                    {
                        Type = ServerEventType.PlayerDisconnected,
                        TimeUtc = DateTime.UtcNow,
                        Payload = new PlayerDisconnectedEventPayload(this, DisconnectReason.Banned)
                    });

                    return;
                }

                if (Game.ClusterTransfersEnabled)
                {
                    try
                    {
                        await LoadGatewayCharacterRosterAsync();
                    }
                    catch (Exception error)
                    {
                        FLLog.Warning("Gateway", $"Authoritative character roster load failed: {error}");
                        Client.Disconnect(DisconnectReason.LoginError);
                        return;
                    }
                }

                Client.SendPacket(new LoginSuccessPacket(), PacketDeliveryMethod.ReliableOrdered);
                packetQueueTask = Task.Factory.StartNew(ProcessPacketQueue, TaskCreationOptions.LongRunning);
                if (transferLoginCharacterId is long gatewayCharacterId)
                {
                    var transferredName = transferLoginSaveGame?.Player?.Name;
                    var selected = string.IsNullOrWhiteSpace(transferredName) ? null :
                        CharacterList.SingleOrDefault(x => x.Name.Equals(transferredName, StringComparison.OrdinalIgnoreCase));
                    var localCharacterId = selected?.Id ?? 0;
                    if (selected == null || !Game.CharactersInUse.Add(localCharacterId))
                    {
                        Client.Disconnect(DisconnectReason.LoginError);
                        return;
                    }
                    if (GatewayCharacterId > 0 && GatewayLeaseToken is { } targetLeaseToken)
                    {
                        try
                        {
                            var renewed = await Game.RenewCharacterLeaseAsync(GatewayCharacterId, targetLeaseToken,
                                GatewayLeaseVersion);
                            GatewayLeaseValidUntilUtc = renewed.ValidUntilUtc;
                            var stored = await Game.ReadCharacterSnapshotAsync(GatewayCharacterId, targetLeaseToken,
                                GatewayLeaseVersion);
                            gatewaySnapshotRevision = stored?.Revision ?? 0;
                            if (transferLoginSaveGame is not null)
                                await PersistGatewaySnapshotAsync(transferLoginSaveGame);
                        }
                        catch (Exception error)
                        {
                            Game.CharactersInUse.Remove(localCharacterId);
                            FLLog.Warning("Gateway", $"Transferred character snapshot activation failed ({error.GetType().Name}).");
                            Client.Disconnect(DisconnectReason.LoginError);
                            return;
                        }
                    }
                    if (GatewayCharacterId != gatewayCharacterId)
                    {
                        Game.CharactersInUse.Remove(localCharacterId);
                        Client.Disconnect(DisconnectReason.LoginError);
                        return;
                    }
                    BeginGame(await NetCharacter.FromDb(localCharacterId, Game), transferLoginSaveGame);
                    ScheduleNextGatewaySnapshot();
                    StartGatewayLeaseRenewal();
                }
                else
                {
                    Client.SendPacket(new OpenCharacterListPacket()
                    {
                        Info = new CharacterSelectInfo()
                        {
                            ServerName = Game.ServerName,
                            ServerDescription = Game.ServerDescription,
                            ServerNews = Game.ServerNews,
                            Characters = CharacterList,
                        }
                    }, PacketDeliveryMethod.ReliableOrdered);
                }

                Game.PublishServerEvent(new ServerEvent
                {
                    Type = ServerEventType.PlayerConnected,
                    TimeUtc = DateTime.UtcNow,
                    Payload = new PlayerConnectedEventPayload(this)
                });
            }
            catch (Exception? ex)
            {
                // TODO: is this possible to trigger
                while (ex != null)
                {
                    FLLog.Error("Player", ex.Message);
                    FLLog.Error("Player", ex.StackTrace!);
                    ex = ex.InnerException!;
                }

                Client.Disconnect(DisconnectReason.LoginError);

                Game.PublishServerEvent(new ServerEvent
                {
                    Type = ServerEventType.PlayerDisconnected,
                    TimeUtc = DateTime.UtcNow,
                    Payload = new PlayerDisconnectedEventPayload(this, DisconnectReason.LoginError)
                });
            }
        }

        void IServerPlayer.BeginClusterTransfer(string transferId, long characterId, long leaseVersion,
            string targetSystem, string target, string targetInstanceId, string targetEndpoint)
        {
            if (!Guid.TryParseExact(transferId, "N", out var id) || !Game.ClusterTransfersEnabled ||
                StableCharacterId != characterId || leaseVersion <= 0)
            {
                rpcClient.TransferSnapshotStaged(transferId, false);
                return;
            }
            GatewayTransferId = id;
            _ = Task.Run(async () =>
            {
                var jumpers = pendingClusterJumpers ?? [];
                var sourceWorld = pendingClusterJumpSourceWorld;
                pendingClusterJumpers = null;
                pendingClusterJumpSourceWorld = null;
                try
                {
                    await Game.PrepareAndSendNpcTransferAsync(id, targetInstanceId, targetEndpoint, targetSystem,
                        target, characterId, leaseVersion, jumpers, sourceWorld, MissionRuntime,
                        DrainMissionWorldActionsForTransfer).ConfigureAwait(false);
                    await Game.StageCharacterTransferSnapshotAsync(id, characterId, leaseVersion,
                        targetSystem, target).ConfigureAwait(false);
                    rpcClient.TransferSnapshotStaged(transferId, true);
                }
                catch (Exception error)
                {
                    FLLog.Error("Transfer", $"Snapshot staging failed: {error.Message}");
                    if (jumpers.Length > 0)
                    {
                        try
                        {
                            await Game.AbortNpcTransferAndRestoreAsync(id, sourceWorld, MissionRuntime)
                                .ConfigureAwait(false);
                        }
                        catch (Exception restoreError)
                        {
                            FLLog.Error("NPC Transfer", $"Could not restore source NPCs for {id:D}: {restoreError.Message}");
                        }
                    }
                    rpcClient.TransferSnapshotStaged(transferId, false);
                }
            });
        }

        public bool SinglePlayer => Client is LocalPacketClient;

        public void SendSPUpdate(SPUpdatePacket update) =>
            Client.SendPacket(update, PacketDeliveryMethod.SequenceA);

        public void SendMPUpdate(PackedUpdatePacket update) =>
            Client.SendPacket(update, PacketDeliveryMethod.SequenceA);

        private BufferBlock<IPacket> inputPackets = new();
        private Task packetQueueTask = null!;

        public void EnqueuePacket(IPacket packet)
        {
            if (Volatile.Read(ref transferState) != TransferActive)
                return;
            inputPackets.Post(packet);
        }

        // Long running task, quits when we finish consuming the collection
        private async Task ProcessPacketQueue()
        {
            while (await inputPackets.OutputAvailableAsync())
            {
                var pkt = await inputPackets.ReceiveAsync();

                try
                {
                    await ProcessPacketDirect(pkt).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    FLLog.Error("Player",
                        $"Exception thrown while processing packets. Force disconnect {Character?.Name ?? "null"}");
                    FLLog.Error("Exception", ex.ToString());
                    Client.Disconnect(DisconnectReason.ConnectionError);
                    Disconnected();
                    break;
                }
            }

            FLLog.Debug("Player", "ProcessPacketQueue() finished");
        }

        public async Task ProcessPacketDirect(IPacket packet)
        {
            await packetProcessingGate.WaitAsync().ConfigureAwait(false);
            try
            {
                if (Volatile.Read(ref transferState) != TransferActive)
                    return;
                if (ResponseHandler.HandlePacket(packet))
                    return;
                if (await GeneratedProtocol.HandleIServerPlayer(packet, this, Client))
                    return;
                if (Space != null && await GeneratedProtocol.HandleISpacePlayer(packet, Space, Client))
                    return;
                if (Baseside != null && await GeneratedProtocol.HandleIBasesidePlayer(packet, Baseside, Client))
                    return;

                if (packet is InputUpdatePacket p)
                    Space?.World.InputsUpdate(this, p);
                else
                {
                    FLLog.Info("Player", $"Disconnecting player, invalid packet type {packet.GetType()}");
                    Client.Disconnect(DisconnectReason.ConnectionError);
                    Disconnected();
                }
            }
            finally { packetProcessingGate.Release(); }
        }

        private NetLoadout? _scanLoadout;
        private ObjNetId _scanId;

        public void ClearScan()
        {
            if (_scanLoadout != null)
            {
                _scanLoadout = null;
                RpcClient.ClearScan();
            }
        }

        public void UpdateScan(ObjNetId id, NetLoadout loadout)
        {
            _scanLoadout ??= new();
            var diff = NetLoadoutDiff.Create(_scanLoadout, loadout);

            if (_scanId != id ||
                diff.ApplyArchetype || diff.ApplyHealth ||
                diff.Items != null)
            {
                RpcClient.UpdateScan(id, diff);
            }

            _scanLoadout = loadout;
            _scanId = id;
        }

        void IServerPlayer.RTCMissionAccepted()
        {
            msnRuntime?.MissionAccepted();
        }

        public void RTCMissionRejected()
        {
            msnRuntime?.MissionRejected();
        }

        public void LevelUp()
        {
            using var c = Character!.BeginTransaction();
            c.UpdateRank(Character.Rank + 1);
            rpcClient.UpdateCharacterProgress((int) Character.Rank, (long) (Story?.NextLevelWorth ?? -1));
        }

        void IServerPlayer.RequestCharacterDB()
        {
            Client.SendPacket(new NewCharacterDBPacket()
            {
                Factions = Game.GameData.Items.Ini.NewCharDB.Factions,
                Packages = Game.GameData.Items.Ini.NewCharDB.Packages,
                Pilots = Game.GameData.Items.Ini.NewCharDB.Pilots
            }, PacketDeliveryMethod.ReliableOrdered);
        }

        async Task<bool> IServerPlayer.SelectCharacter(int index)
        {
            if (index >= 0 && index < CharacterList.Count)
            {
                var sc = CharacterList[index];
                FLLog.Info("Server", $"opening id {sc.Id}");

                if (!Game.CharactersInUse.Add(sc.Id))
                {
                    FLLog.Info("Server", $"Character `{sc.Name}` is already in use");
                    return false;
                }

                GatewayCharacterLease? acquiredLease = null;
                if (Game.ClusterTransfersEnabled)
                {
                    try
                    {
                        acquiredLease = await Game.ResolveAndAcquireCharacterLeaseAsync(playerGuid, GatewaySessionId, sc.Name);
                        GatewayCharacterId = acquiredLease.CharacterId;
                        GatewayLeaseToken = acquiredLease.LeaseToken;
                        GatewayLeaseVersion = acquiredLease.LeaseVersion;
                        GatewayLeaseValidUntilUtc = acquiredLease.ValidUntilUtc;
                    }
                    catch (Exception error)
                    {
                        Game.CharactersInUse.Remove(sc.Id);
                        FLLog.Warning("Gateway", $"Character lease acquisition failed ({error.GetType().Name}).");
                        return false;
                    }
                }

                SaveGame? selectedSave = null;
                NetCharacter selectedCharacter;
                try
                {
                    if (acquiredLease is not null)
                    {
                        var stored = await Game.ReadCharacterSnapshotAsync(acquiredLease.CharacterId,
                            acquiredLease.LeaseToken, acquiredLease.LeaseVersion);
                        if (stored is not null)
                        {
                            selectedSave = SaveGame.FromString($"gateway-{acquiredLease.CharacterId}.fl",
                                new UTF8Encoding(false, true).GetString(stored.Payload));
                            if (selectedSave.Player?.Name is not { } storedName ||
                                !storedName.Equals(sc.Name, StringComparison.Ordinal))
                                throw new InvalidDataException("Gateway snapshot character name does not match the selected character.");
                            gatewaySnapshotRevision = stored.Revision;
                            selectedCharacter = NetCharacter.OpenSaveGame(Game, selectedSave, sc.Id);
                            FLLog.Info("Gateway", $"Loaded snapshot inventory: revision={stored.Revision}, equipment={selectedSave.Player.Equip.Count}, cargo={selectedSave.Player.Cargo.Count}, runtimeItems={selectedCharacter.Items.Count}.");
                        }
                        else
                        {
                            var localCharacter = await NetCharacter.FromDb(sc.Id, Game);
                            selectedSave = SaveWriter.CreateSave(localCharacter, null, 0, DateTime.UtcNow,
                                Game.GameData, null, null, null);
                            await PersistGatewaySnapshotAsync(selectedSave, acquiredLease);
                            selectedCharacter = NetCharacter.OpenSaveGame(Game, selectedSave, sc.Id);
                        }
                    }
                    else
                    {
                        selectedCharacter = await NetCharacter.FromDb(sc.Id, Game);
                    }

                    if (!CanLoadCharacterSystem(Game.ClusterTransfersEnabled, selectedCharacter.System,
                            Game.OwnsSystem))
                    {
                        var savedSystem = string.IsNullOrWhiteSpace(selectedCharacter.System)
                            ? "<unknown>"
                            : selectedCharacter.System;
                        FLLog.Warning("Gateway",
                            $"Rejecting character selection: instance '{Game.InstanceId}' does not own saved system '{savedSystem}'.");
                        throw new InvalidDataException(
                            "Selected character belongs to a system this instance does not own.");
                    }
                }
                catch (Exception error)
                {
                    Game.CharactersInUse.Remove(sc.Id);
                    if (acquiredLease is not null)
                    {
                        try
                        {
                            await Game.ReleaseCharacterLeaseAsync(acquiredLease.CharacterId, GatewaySessionId,
                                acquiredLease.LeaseToken, acquiredLease.LeaseVersion);
                        }
                        catch (Exception releaseError)
                        {
                            FLLog.Warning("Gateway", $"Failed character selection retained its lease until expiry ({releaseError.GetType().Name}).");
                        }
                        GatewayCharacterId = 0;
                        GatewayLeaseToken = null;
                        GatewayLeaseVersion = 0;
                        GatewayLeaseValidUntilUtc = default;
                    }
                    FLLog.Warning("Gateway", $"Character snapshot load failed ({error.GetType().Name}).");
                    return false;
                }

                SaveGame? testMission = null;
#if DEBUG
                if (!string.IsNullOrWhiteSpace(Game.TestMissionNickname))
                {
                    testMission = new SaveGame
                    {
                        StoryInfo = new StoryInfo
                        {
                            Mission = Game.TestMissionNickname,
                            MissionNum = 0,
                            DeltaWorth = -1
                        }
                    };
                }
#endif
                BeginGame(selectedCharacter, selectedSave ?? testMission);
                if (acquiredLease is not null)
                {
                    ScheduleNextGatewaySnapshot();
                    StartGatewayLeaseRenewal();
                }
                return true;
            }
            else
            {
                return false;
            }
        }

        private void StartGatewayLeaseRenewal()
        {
            if (GatewayCharacterId <= 0 || string.IsNullOrWhiteSpace(GatewayLeaseToken) || GatewayLeaseVersion <= 0)
                return;
            if (GatewayLeaseValidUntilUtc <= DateTimeOffset.UtcNow)
            {
                if (!TransferInProgress) Client.Disconnect(DisconnectReason.LoginError);
                return;
            }
            var cancellation = new CancellationTokenSource();
            var previous = Interlocked.Exchange(ref gatewayLeaseRenewalCancellation, cancellation);
            previous?.Cancel();
            gatewayLeaseRenewalTask = Task.Run(async () =>
            {
                while (!cancellation.IsCancellationRequested)
                {
                    var remaining = GatewayLeaseValidUntilUtc - DateTimeOffset.UtcNow;
                    if (remaining <= TimeSpan.Zero)
                    {
                        if (!TransferInProgress) Client.Disconnect(DisconnectReason.LoginError);
                        return;
                    }
                    var delay = remaining <= TimeSpan.FromSeconds(10)
                        ? TimeSpan.Zero
                        : TimeSpan.FromTicks(Math.Max(TimeSpan.FromSeconds(5).Ticks, remaining.Ticks / 3));
                    try { await Task.Delay(delay, cancellation.Token).ConfigureAwait(false); }
                    catch (OperationCanceledException) { return; }
                    try
                    {
                        var renewed = await Game.RenewCharacterLeaseAsync(GatewayCharacterId, GatewayLeaseToken!,
                            GatewayLeaseVersion, cancellation.Token).ConfigureAwait(false);
                        if (renewed.LeaseVersion != GatewayLeaseVersion || renewed.ValidUntilUtc <= DateTimeOffset.UtcNow)
                            throw new InvalidDataException("Gateway returned an invalid lease renewal.");
                        GatewayLeaseValidUntilUtc = renewed.ValidUntilUtc;
                    }
                    catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { return; }
                    catch (Exception error)
                    {
                        FLLog.Warning("Gateway", $"Character lease renewal failed ({error.GetType().Name}).");
                        var stillValid = GatewayLeaseValidUntilUtc - DateTimeOffset.UtcNow;
                        if (stillValid <= TimeSpan.FromSeconds(10))
                        {
                            if (!TransferInProgress) Client.Disconnect(DisconnectReason.LoginError);
                            return;
                        }
                        try { await Task.Delay(TimeSpan.FromSeconds(Math.Min(15, stillValid.TotalSeconds / 2)),
                            cancellation.Token).ConfigureAwait(false); }
                        catch (OperationCanceledException) { return; }
                    }
                }
            }, cancellation.Token);
        }

        private void StopGatewayLeaseRenewal() =>
            Interlocked.Exchange(ref gatewayLeaseRenewalCancellation, null)?.Cancel();

        public void QueueGatewaySnapshotIfDue()
        {
            if (GatewayCharacterId <= 0 || string.IsNullOrWhiteSpace(GatewayLeaseToken) ||
                GatewayLeaseVersion <= 0 || Character == null || TransferInProgress || IsShutdownFrozen ||
                Volatile.Read(ref gatewayMarketTradeInProgress) != 0)
                return;
            var now = DateTime.UtcNow.Ticks;
            var next = Volatile.Read(ref nextGatewaySnapshotUtcTicks);
            var interval = TimeSpan.FromMinutes(1).Ticks + TimeSpan.FromSeconds(GatewayCharacterId % 60).Ticks;
            if (now < next || Interlocked.CompareExchange(ref nextGatewaySnapshotUtcTicks, now + interval, next) != next)
                return;
            saveActions.Enqueue(() =>
            {
                if (Character == null || TransferInProgress ||
                    Volatile.Read(ref gatewayMarketTradeInProgress) != 0) return;
                try
                {
                    var generation = Volatile.Read(ref gatewaySnapshotGeneration);
                    var save = CaptureGatewaySaveGame();
                    _ = PersistPeriodicGatewaySnapshotAsync(save, generation);
                }
                catch (Exception error)
                {
                    FLLog.Warning("Gateway", $"Character snapshot capture failed ({error.GetType().Name}).");
                    Client.Disconnect(DisconnectReason.LoginError);
                }
            });
        }

        public async Task<bool> QueueGatewayShutdownSnapshot()
        {
            await gatewayMarketTradeGate.WaitAsync().ConfigureAwait(false);
            try
            {
                if (GatewayCharacterId <= 0 || string.IsNullOrWhiteSpace(GatewayLeaseToken) ||
                    GatewayLeaseVersion <= 0 || Character == null || TransferInProgress)
                    return false;

                await packetProcessingGate.WaitAsync().ConfigureAwait(false);
                try
                {
                    lock (transferSync)
                    {
                        if (transferState != TransferActive || Character == null)
                            return false;
                        Volatile.Write(ref transferState, ShutdownFrozen);
                    }
                }
                finally { packetProcessingGate.Release(); }

                var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                saveActions.Enqueue(() =>
                {
                    if (Character == null || TransferInProgress)
                    {
                        completion.TrySetResult(false);
                        return;
                    }

                    try
                    {
                        var save = CaptureGatewaySaveGame();
                        _ = PersistGatewayShutdownSnapshotAsync(save, completion);
                    }
                    catch (Exception error)
                    {
                        completion.TrySetException(error);
                    }
                });
                return await completion.Task.ConfigureAwait(false);
            }
            finally { gatewayMarketTradeGate.Release(); }
        }

        private async Task PersistGatewayShutdownSnapshotAsync(SaveGame save,
            TaskCompletionSource<bool> completion)
        {
            try
            {
                await PersistGatewaySnapshotAsync(save).ConfigureAwait(false);
                completion.TrySetResult(true);
            }
            catch (Exception error)
            {
                FLLog.Error("Gateway", $"Shutdown character snapshot failed ({error.GetType().Name}).");
                completion.TrySetException(error);
            }
        }

        private void ScheduleNextGatewaySnapshot()
        {
            var stagger = TimeSpan.FromSeconds(GatewayCharacterId % 60).Ticks;
            Volatile.Write(ref nextGatewaySnapshotUtcTicks, DateTime.UtcNow.Ticks +
                TimeSpan.FromMinutes(1).Ticks + stagger);
        }

        private SaveGame CaptureGatewaySaveGame()
        {
            lock (saveSync)
            {
                RunSave();
                if (Character == null) throw new InvalidOperationException("Character is no longer active.");
                var now = DateTime.UtcNow;
                using (var characterUpdate = Character.BeginTransaction())
                {
                    characterUpdate.UpdatePosition(Base, System, Position, Orientation);
                    characterUpdate.UpdateTime(Character.Time + (now - StartTime).TotalSeconds);
                }
                StartTime = now;
                SaveGame save;
                lock (thns)
                {
                    save = SaveWriter.CreateSave(Character, null, 0, now, Game.GameData, thns.Rtcs,
                        thns.Ambients, Story, MPlayer);
                }
                MissionRuntime?.WriteActiveTriggers(save);
                FLLog.Info("Gateway", $"Captured live inventory: runtimeItems={Character.Items.Count}, equipment={save.Player?.Equip.Count ?? 0}, cargo={save.Player?.Cargo.Count ?? 0}.");
                return save;
            }
        }

        private async Task PersistPeriodicGatewaySnapshotAsync(SaveGame save, long generation)
        {
            try { await PersistGatewaySnapshotAsync(save, expectedPeriodicGeneration: generation).ConfigureAwait(false); }
            catch (Exception error)
            {
                FLLog.Warning("Gateway", $"Periodic character snapshot save failed ({error.GetType().Name}).");
                Client.Disconnect(DisconnectReason.LoginError);
            }
        }

        private async Task<long> PersistGatewaySnapshotAsync(SaveGame save,
            GatewayCharacterLease? lease = null, CancellationToken cancellationToken = default,
            long? expectedPeriodicGeneration = null)
        {
            var characterId = lease?.CharacterId ?? GatewayCharacterId;
            var token = lease?.LeaseToken ?? GatewayLeaseToken;
            var leaseVersion = lease?.LeaseVersion ?? GatewayLeaseVersion;
            if (characterId <= 0 || string.IsNullOrWhiteSpace(token) || leaseVersion <= 0)
                throw new InvalidOperationException("A current Gateway character lease is required for snapshot persistence.");

            using var payloadStream = new MemoryStream();
            IniWriter.WriteIni(payloadStream, save.ToIni());
            if (payloadStream.Length is 0 or > LancerNexus.Protocol.CharacterSaveSnapshotWriteRequestV1.MaxPayloadBytes)
                throw new InvalidDataException("Character snapshot size is outside the supported limit.");
            var payload = payloadStream.ToArray();
            await gatewaySnapshotWriteGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (expectedPeriodicGeneration is { } generation &&
                    (generation != Volatile.Read(ref gatewaySnapshotGeneration) ||
                     Volatile.Read(ref gatewayMarketTradeInProgress) != 0))
                    return Volatile.Read(ref gatewaySnapshotRevision);
                var revision = checked(gatewaySnapshotRevision + 1);
                var storedRevision = await Game.WriteCharacterSnapshotAsync(characterId, token, leaseVersion,
                    revision, payload, save.Player.System, cancellationToken).ConfigureAwait(false);
                if (storedRevision != revision)
                    throw new InvalidDataException("Gateway stored an unexpected character snapshot revision.");
                Interlocked.Exchange(ref gatewaySnapshotRevision, revision);
                return revision;
            }
            finally
            {
                global::System.Security.Cryptography.CryptographicOperations.ZeroMemory(payload);
                gatewaySnapshotWriteGate.Release();
            }
        }

        internal async Task<bool> CommitGatewayMarketTradeAsync(
            LancerNexus.Protocol.MarketTradeQuoteReadRequestV1 quoteRequest,
            Func<SaveGame, LancerNexus.Protocol.MarketQuoteResponseV1, long,
                LancerNexus.Protocol.MarketTradeQuoteReservationRequestV1> prepareTradeSave,
            Action applyCommittedTrade,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(quoteRequest);
            ArgumentNullException.ThrowIfNull(prepareTradeSave);
            ArgumentNullException.ThrowIfNull(applyCommittedTrade);
            if (!Game.DynamicMarketV1Enabled || GatewayCharacterId <= 0 ||
                string.IsNullOrWhiteSpace(GatewayLeaseToken) || GatewayLeaseVersion <= 0 || Character == null ||
                TransferInProgress || IsShutdownFrozen || quoteRequest.CharacterId != GatewayCharacterId ||
                quoteRequest.LeaseVersion != GatewayLeaseVersion || quoteRequest.LeaseToken != GatewayLeaseToken)
                return false;

            await gatewayMarketTradeGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var quoteResponse = await Game.ReadMarketTradeQuoteAsync(quoteRequest, cancellationToken)
                    .ConfigureAwait(false);
                if (!quoteResponse.IsValidFor(quoteRequest) ||
                    quoteResponse.Quote?.Status != LancerNexus.Protocol.MarketQuoteStatusV1.Quoted ||
                    quoteResponse.Quote.ExpiresUtc <= DateTimeOffset.UtcNow)
                    return false;

                Interlocked.Increment(ref gatewaySnapshotGeneration);
                Volatile.Write(ref gatewayMarketTradeInProgress, 1);
                // Once a quote-bound snapshot is projected, cancellation cannot safely abandon its outcome.
                await gatewaySnapshotWriteGate.WaitAsync().ConfigureAwait(false);
                try
                {
                    var liveSave = await CaptureGatewaySaveGameAsync().ConfigureAwait(false);
                    var revision = checked(Volatile.Read(ref gatewaySnapshotRevision) + 1);
                    var reservation = prepareTradeSave(liveSave, quoteResponse.Quote, revision);
                    if (!reservation.IsValid() || reservation.CharacterId != GatewayCharacterId ||
                        reservation.ExpectedMarketRevision != quoteResponse.Quote.MarketRevision ||
                        reservation.ExpectedReputationRevision != quoteResponse.ExpectedReputationRevision ||
                        reservation.ExpectedQuoteUnitPrice != quoteResponse.Quote.QuoteUnitPrice ||
                        reservation.ExpectedTotalPrice != quoteResponse.Quote.TotalPrice ||
                        reservation.GoodId != quoteRequest.GoodId || reservation.MarketId != quoteRequest.MarketId ||
                        reservation.SystemId != quoteRequest.SystemId || reservation.Side != quoteRequest.Side ||
                        reservation.Quantity != quoteRequest.Quantity)
                        return false;

                    using var payloadStream = new MemoryStream();
                    IniWriter.WriteIni(payloadStream, liveSave.ToIni());
                    if (payloadStream.Length is 0 or >
                        LancerNexus.Protocol.CharacterSaveSnapshotWriteRequestV1.MaxPayloadBytes)
                        throw new InvalidDataException("Market trade snapshot size is outside the supported limit.");
                    var payload = payloadStream.ToArray();
                    var commit = new LancerNexus.Protocol.MarketTradeCommitRequestV1
                    {
                        CorrelationId = Guid.NewGuid(), TradeId = reservation.TradeId, Reservation = reservation,
                        Snapshot = new LancerNexus.Protocol.CharacterSaveSnapshotWriteRequestV1
                        {
                            CorrelationId = Guid.NewGuid(), CharacterId = GatewayCharacterId,
                            LeaseToken = GatewayLeaseToken!, LeaseVersion = GatewayLeaseVersion,
                            Revision = revision, Payload = payload,
                            SystemId = string.IsNullOrWhiteSpace(liveSave.Player.System)
                                ? null
                                : liveSave.Player.System.Trim().ToLowerInvariant()
                        }
                    };
                    if (!commit.IsValid())
                    {
                        global::System.Security.Cryptography.CryptographicOperations.ZeroMemory(payload);
                        return false;
                    }

                    var retryCount = 0;
                    while (true)
                    {
                        LancerNexus.Protocol.MarketTradeCommitResponseV1 result;
                        try
                        {
                            result = await Game.CommitMarketTradeAsync(commit, CancellationToken.None)
                                .ConfigureAwait(false);
                        }
                        catch (Exception error)
                        {
                            if (++retryCount % 15 == 1)
                                FLLog.Warning("Gateway", $"Market trade outcome unknown; retrying the same trade id ({error.GetType().Name}).");
                            await Task.Delay(TimeSpan.FromSeconds(1)).ConfigureAwait(false);
                            continue;
                        }

                        if (result.Status is LancerNexus.Protocol.MarketTradeCommitStatusV1.Committed or
                            LancerNexus.Protocol.MarketTradeCommitStatusV1.Duplicate)
                        {
                            global::System.Security.Cryptography.CryptographicOperations.ZeroMemory(payload);
                            Interlocked.Exchange(ref gatewaySnapshotRevision, revision);
                            await ApplyCommittedMarketTradeAsync(applyCommittedTrade).ConfigureAwait(false);
                            return true;
                        }
                        if (result.Status is LancerNexus.Protocol.MarketTradeCommitStatusV1.ReservationRejected or
                            LancerNexus.Protocol.MarketTradeCommitStatusV1.SnapshotConflict or
                            LancerNexus.Protocol.MarketTradeCommitStatusV1.LeaseRejected or
                            LancerNexus.Protocol.MarketTradeCommitStatusV1.SessionRejected or
                            LancerNexus.Protocol.MarketTradeCommitStatusV1.NotFound or
                            LancerNexus.Protocol.MarketTradeCommitStatusV1.Conflict)
                        {
                            global::System.Security.Cryptography.CryptographicOperations.ZeroMemory(payload);
                            return false;
                        }

                        if (++retryCount % 15 == 1)
                            FLLog.Warning("Gateway", "Market trade remains pending; retrying the same trade id.");
                        await Task.Delay(TimeSpan.FromSeconds(1)).ConfigureAwait(false);
                    }
                }
                finally
                {
                    gatewaySnapshotWriteGate.Release();
                    Volatile.Write(ref gatewayMarketTradeInProgress, 0);
                    Interlocked.Increment(ref gatewaySnapshotGeneration);
                }
            }
            finally
            {
                gatewayMarketTradeGate.Release();
            }
        }

        private Task<SaveGame> CaptureGatewaySaveGameAsync()
        {
            var completion = new TaskCompletionSource<SaveGame>(TaskCreationOptions.RunContinuationsAsynchronously);
            saveActions.Enqueue(() =>
            {
                try { completion.TrySetResult(CaptureGatewaySaveGame()); }
                catch (Exception error) { completion.TrySetException(error); }
            });
            return completion.Task;
        }

        private Task ApplyCommittedMarketTradeAsync(Action applyCommittedTrade)
        {
            var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            saveActions.Enqueue(() =>
            {
                try
                {
                    applyCommittedTrade();
                    UpdateCurrentInventory();
                    completion.TrySetResult();
                }
                catch (Exception error)
                {
                    FLLog.Error("Gateway", $"Committed market trade could not be applied to the live player ({error.GetType().Name}); disconnecting for snapshot recovery.");
                    Client.Disconnect(DisconnectReason.LoginError);
                    completion.TrySetException(error);
                }
            });
            return completion.Task;
        }

        private async Task CompleteGatewaySaveAsync(SaveGame save, string path,
            TaskCompletionSource<string> completionSource, long capturedGeneration)
        {
            await gatewayMarketTradeGate.WaitAsync().ConfigureAwait(false);
            try
            {
                if (capturedGeneration != Volatile.Read(ref gatewaySnapshotGeneration))
                    save = await CaptureGatewaySaveGameAsync().ConfigureAwait(false);
                await PersistGatewaySnapshotAsync(save).ConfigureAwait(false);
                completionSource.TrySetResult(path);
            }
            catch (Exception error)
            {
                FLLog.Warning("Gateway", $"Character snapshot save failed ({error.GetType().Name}).");
                Client.Disconnect(DisconnectReason.LoginError);
                completionSource.TrySetException(error);
            }
            finally { gatewayMarketTradeGate.Release(); }
        }

        async Task<bool> IServerPlayer.DeleteCharacter(int index)
        {
            if (index < 0 || index >= CharacterList.Count)
                return false;
            var sc = CharacterList[index];
            if (Game.ClusterTransfersEnabled)
            {
                if (!gatewayCharacterIds.TryGetValue(sc.Id, out var gatewayCharacterId))
                    return false;
                try
                {
                    await Game.DeleteGatewayCharacterAsync(playerGuid, GatewaySessionId, gatewayCharacterId);
                }
                catch (Exception error)
                {
                    FLLog.Warning("Gateway", $"Character deletion was rejected ({error.GetType().Name}).");
                    return false;
                }
                if (!await Game.Database.DeleteCharacterAsync(sc.Id))
                    FLLog.Warning("Gateway", "Gateway deleted the character, but its local compatibility row could not be removed.");
                gatewayCharacterIds.TryRemove(sc.Id, out _);
                CharacterList.Remove(sc);
                return true;
            }
            if (!await Game.Database.DeleteCharacterAsync(sc.Id)) return false;
            CharacterList.Remove(sc);
            return true;
        }

        async Task<bool> IServerPlayer.CreateNewCharacter(string name, int index)
        {
            if (!Game.Database.NameInUse(name))
            {
                FLLog.Info("Player", $"New char: {name}");
                var newCharacter = Game.NewCharacter(name, index);
                long id = await Game.Database.AddCharacter(playerGuid,
                    (db) => { NetCharacter.SaveToDbCharacter(Game, newCharacter, db); });
                if (Game.ClusterTransfersEnabled)
                {
                    try
                    {
                        using var initialSave = new MemoryStream();
                        var initialCharacter = NetCharacter.OpenSaveGame(Game, newCharacter);
                        var gatewayBootstrapSave = SaveWriter.CreateSave(initialCharacter, null, 0,
                            DateTime.UtcNow, Game.GameData, null, null, null);
                        IniWriter.WriteIni(initialSave, gatewayBootstrapSave.ToIni());
                        var initialPayload = initialSave.ToArray();
                        var gatewayId = await Game.RegisterNewCharacterAsync(playerGuid, GatewaySessionId, name,
                            initialPayload, gatewayBootstrapSave.Player.System);
                        gatewayCharacterIds[id] = gatewayId;
                    }
                    catch (Exception error)
                    {
                        try { await Game.Database.DeleteCharacterAsync(id); }
                        catch (Exception cleanupError)
                        {
                            FLLog.Warning("Gateway", $"Local character rollback failed ({cleanupError.GetType().Name}).");
                        }
                        FLLog.Warning("Gateway", $"Character identity creation failed ({error.GetType().Name}).");
                        return false;
                    }
                }
                var sel = (await NetCharacter.FromDb(id, Game)).ToSelectable();
                CharacterList.Add(sel);
                Client.SendPacket(new AddCharacterPacket()
                {
                    Character = sel
                }, PacketDeliveryMethod.ReliableOrdered);
                return true;
            }
            else
            {
                FLLog.Info("Player", $"Char name in use: {name}");
                return false;
            }
        }

        public void VisitSystem(StarSystem system)
        {
            var needsFlag = (Character!.GetVisitFlags(system.CRC) & VisitFlags.Visited) != VisitFlags.Visited;
            var needsList = Character.IsSystemVisited(system.CRC);

            if (needsFlag || needsList)
            {
                using var ts = Character.BeginTransaction();

                if (needsFlag)
                {
                    ts.UpdateVisitFlags(system.CRC, VisitFlags.Visited);
                    rpcClient.VisitObject(system.CRC, (byte) VisitFlags.Visited);
                }

                if (needsList)
                {
                    ts.VisitSystem(system.CRC);
                    rpcClient.UpdateStatistics(Character.Statistics);
                }
            }
        }

        public static float GetVisitDistance(SystemObject obj) =>
            MathF.Max(DefaultVisitDistance, (obj.Archetype?.SolarRadius ?? 0f) + DefaultVisitDistance);

        public void VisitZone(StarSystem system, Zone zone)
        {
            if ((zone.VisitFlags & VisitFlags.Hidden) == VisitFlags.Hidden || Character == null)
                return;

            var hash = FLHash.CreateID(zone.Nickname);
            var needsFlag = (Character.GetVisitFlags(hash) & VisitFlags.Visited) != VisitFlags.Visited;
            if (!needsFlag)
                return;

            VisitSystem(system);
            using var ts = Character.BeginTransaction();
            ts.UpdateVisitFlags(hash, zone.VisitFlags | VisitFlags.Visited);
            rpcClient.VisitObject(hash, (byte)(zone.VisitFlags | VisitFlags.Visited));
        }

        public void VisitObject(StarSystem system, SystemObject obj, uint hash)
        {
            if ((obj.Visit & VisitFlags.Hidden) ==
                VisitFlags.Hidden)
            {
                return;
            }

            if (!obj.Archetype!.CanVisit)
            {
                return;
            }

            if (Character == null)
            {
                // HACK: Race condition between disconnect and player being
                // removed from server world.
                return;
            }

            var needsFlag = (Character.GetVisitFlags(hash) & VisitFlags.Visited) != VisitFlags.Visited;
            var needsList = obj.Archetype.Type is ArchetypeType.jumphole or ArchetypeType.jump_hole &&
                            !Character.IsJumpholeVisited(hash);

            if (needsFlag || needsList)
            {
                VisitSystem(system);
                using var ts = Character.BeginTransaction();

                if (needsFlag)
                {
                    ts.UpdateVisitFlags(hash, obj.Visit | VisitFlags.Visited);
                    rpcClient.VisitObject(hash, (byte) (obj.Visit | VisitFlags.Visited));
                }

                if (needsList)
                {
                    ts.VisitJumphole(hash);
                    rpcClient.UpdateStatistics(Character.Statistics);
                }
            }
        }

        private void UpdateCurrentReputations()
        {
            rpcClient.UpdateReputations(Character!.Reputation.Reputations.Select(x => new NetReputation()
            {
                FactionHash = x.Key.CRC,
                Reputation = x.Value
            }).ToArray());
        }

        private PlayerInventory lastInventory = new();

        public void UpdateCurrentInventory(bool resetDestroyedParts = false)
        {
            PlayerInventory newInventory = new()
            {
                Credits = Character!.Credits,
                ShipWorth = GetShipWorth(),
                NetWorth = (ulong) CalculateNetWorth(),
                Loadout = Character.EncodeLoadout()
            };

            var diff = PlayerInventoryDiff.Create(lastInventory, newInventory, resetDestroyedParts);
            lastInventory = newInventory;

            if (diff.Header != 0)
            {
                rpcClient.UpdateInventory(diff);
            }

            Story?.Update(this);
        }

        public void ForceLand(string? target)
        {
            Space?.Leave(false);
            Space = null;
            Base = target;
            PlayerEnterBase();
        }

        public void Despawn(int objId, bool explode)
        {
            rpcClient.DespawnObject(objId, explode);
        }

        public void Killed()
        {
            if (Character != null)
            {
                using var characterTransaction = Character.BeginTransaction();
                characterTransaction.ClearDestroyedParts();
            }
            Space?.Leave(true);
            Space = null;
            Dead = true;
            rpcClient.Killed();
            Base = Character!.Base;
            System = Character.System!;
            Position = Character.Position;
            Orientation = Character.Orientation;
        }

        void IServerPlayer.Respawn()
        {
            if (Dead)
            {
                Dead = false;

                if (Base != null)
                {
                    PlayerEnterBase();
                }
                else
                {
                    SpaceInitialSpawn(null);
                }
            }
        }

        public void AllowedDockUpdate()
        {
            if (MPlayer == null)
                rpcClient.UpdateAllowedDocking(new());
            else
            {
                var ad = new AllowedDocking
                {
                    CanDock = MPlayer.CanDock != 0,
                    CanTl = MPlayer.CanTl != 0
                };

                if (!ad.CanDock)
                {
                    ad.DockExceptions = [];
                    foreach (var ex in MPlayer.DockExceptions)
                        ad.DockExceptions.Add(ex.Hash);
                }

                if (!ad.CanTl)
                {
                    ad.TlExceptions = [];
                    foreach (var ex in MPlayer.TlExceptions)
                        ad.TlExceptions.Add(ex.ItemA);
                }

                rpcClient.UpdateAllowedDocking(ad);
            }
        }

        void IServerPlayer.ChatMessage(ChatCategory category, BinaryChatMessage message)
        {
            // Reconstruct styled/fragmented chat before interception. Admin text is private and never logged/broadcast.
            var adminText = string.Concat(message.Segments.Select(segment => segment.Contents));
            if (LancerNexus.Protocol.AdminQuery.IsAdminChat(adminText))
            {
                HandleAdminQuery(adminText);
                return;
            }
            string msg0 = message.Segments.Count > 0 ? message.Segments[0].Contents : "";

            if (msg0.Length >= 2 && msg0[0] == '/' && char.IsLetter(msg0[1]))
            {
                FLLog.Info("Console", $"({DateTime.Now} {category}) {Name}: {message}");
                ConsoleCommands.ConsoleCommands.Run(this, msg0.Substring(1));
            }
            else
            {
                FLLog.Info("Chat", $"({DateTime.Now} {category}) {Name}: {message}");

                switch (category)
                {
                    case ChatCategory.System:
                        Game.SystemChatMessage(this, message);
                        break;
                    case ChatCategory.Local:
                        Space?.World.LocalChatMessage(this, message);
                        break;
                }
            }
        }

        public void UpdateWeaponGroup(NetWeaponGroup wg)
        {
        }

        public void RunSave()
        {
            lock (saveSync)
            {
                while (saveActions.TryDequeue(out var a))
                    a();
            }
        }

        /// <summary>Freezes this character in the source simulation and returns its Freelancer save snapshot.</summary>
        public async Task<byte[]> FreezeForTransferAsync(Guid id, long expectedCharacterId,
            string? targetSystem = null, string? target = null,
            Func<Task<(Vector3 Position, Quaternion Orientation)>>? freezeSimulation = null)
        {
            if (id == Guid.Empty || expectedCharacterId <= 0)
                throw new ArgumentException("Transfer and character IDs must be valid.");

            await packetProcessingGate.WaitAsync().ConfigureAwait(false);
            Task<byte[]> snapshotTask;
            try
            {
                lock (transferSync)
                {
                    if (transferState != TransferActive)
                    {
                        if (transferId == id && transferSnapshotTask != null)
                            snapshotTask = transferSnapshotTask;
                        else
                            throw new InvalidOperationException("Player already has another transfer in progress.");
                    }
                    else
                    {
                        if (Character == null || StableCharacterId != expectedCharacterId || Space == null || Base != null)
                            throw new InvalidOperationException("Character is not eligible for a space transfer.");
                        transferId = id;
                        transferCharacterId = expectedCharacterId;
                        Volatile.Write(ref transferState, TransferFreezing);
                        transferSnapshotTask = FreezeTransferCoreAsync(id, expectedCharacterId, Space,
                            targetSystem, target, freezeSimulation ?? Space.FreezeAsync, freezeSimulation is not null);
                        snapshotTask = transferSnapshotTask;
                    }
                }
            }
            finally { packetProcessingGate.Release(); }

            return await snapshotTask.ConfigureAwait(false);
        }

        private async Task<byte[]> FreezeTransferCoreAsync(Guid id, long expectedCharacterId, SpacePlayer sourceSpace,
            string? targetSystem, string? target,
            Func<Task<(Vector3 Position, Quaternion Orientation)>> freezeSimulation, bool coordinatedFreeze)
        {
            var removedFromWorld = false;
            try
            {
                var transform = await freezeSimulation().ConfigureAwait(false);
                removedFromWorld = true;
                Position = transform.Position;
                Orientation = transform.Orientation;

                byte[] snapshot;
                lock (saveSync)
                {
                    if (Character == null || StableCharacterId != expectedCharacterId || transferId != id)
                        throw new InvalidOperationException("Character ownership changed during transfer freeze.");

                    RunSave();
                    var now = DateTime.UtcNow;
                    using (var characterUpdate = Character.BeginTransaction())
                    {
                        characterUpdate.UpdatePosition(Base, System, Position, Orientation);
                        characterUpdate.UpdateTime(Character.Time + (now - StartTime).TotalSeconds);
                    }
                    StartTime = now;

                    SaveGame save;
                    lock (thns)
                    {
                        save = SaveWriter.CreateSave(Character, null, 0, now, Game.GameData, thns.Rtcs,
                            thns.Ambients, Story, MPlayer);
                    }
                    if (!string.IsNullOrWhiteSpace(targetSystem) && !string.IsNullOrWhiteSpace(target))
                    {
                        var destination = Game.GameData.Items.Systems.Get(targetSystem);
                        var arrival = destination?.Objects.FirstOrDefault(obj =>
                            obj.Nickname.Equals(target, StringComparison.OrdinalIgnoreCase));
                        if (arrival == null)
                            throw new InvalidDataException($"Transfer arrival object '{target}' was not found in '{targetSystem}'.");
                        save.Player.System = targetSystem;
                        save.Player.Base = null;
                        save.Player.Position = Vector3.Transform(new Vector3(0, 0, 500), arrival.Rotation) + arrival.Position;
                    }
                    MissionRuntime?.WriteActiveTriggers(save);
                    using var stream = new MemoryStream();
                    IniWriter.WriteIni(stream, save.ToIni());
                    if (stream.Length is 0 or > MaxTransferSnapshotBytes)
                        throw new InvalidDataException("Transfer snapshot size is outside the supported limit.");
                    snapshot = stream.ToArray();
                }

                lock (transferSync)
                    Volatile.Write(ref transferState, TransferFrozen);
                return snapshot;
            }
            catch
            {
                if (removedFromWorld && coordinatedFreeze)
                {
                    // The player and mission NPCs have already been removed together. Keep the
                    // source fenced until Gateway confirms abort or commit; the caller restores
                    // the NPC group before AbortTransferFreeze can respawn the player.
                    lock (transferSync)
                        Volatile.Write(ref transferState, TransferFrozen);
                }
                else
                {
                    lock (transferSync)
                    {
                        transferId = Guid.Empty;
                        transferCharacterId = 0;
                        transferSnapshotTask = null;
                        Volatile.Write(ref transferState, TransferActive);
                    }
                    if (removedFromWorld && Character != null && Volatile.Read(ref sourceDisconnected) == 0)
                        SpaceInitialSpawn(null);
                    if (Volatile.Read(ref sourceDisconnected) != 0)
                        FinalizeDisconnectedTransfer();
                }
                throw;
            }
        }

        /// <summary>Resumes the source character after Gateway confirms that the transfer was aborted.</summary>
        public bool AbortTransferFreeze(Guid id)
        {
            lock (transferSync)
            {
                if (transferState != TransferFrozen || transferId != id)
                    return false;
                transferId = Guid.Empty;
                transferCharacterId = 0;
                transferSnapshotTask = null;
                Volatile.Write(ref transferState, TransferActive);
            }
            if (Volatile.Read(ref sourceDisconnected) != 0)
                FinalizeDisconnectedTransfer();
            else
            {
                StartGatewayLeaseRenewal();
                SpaceInitialSpawn(null);
            }
            return true;
        }

        /// <summary>Discards the source copy only after Gateway confirms the atomic lease commit.</summary>
        public bool ReleaseAfterTransferCommit(Guid id)
        {
            lock (transferSync)
            {
                if (transferState != TransferFrozen || transferId != id || Character == null)
                    return false;
                var characterId = Character.ID;
                StopGatewayLeaseRenewal();
                Volatile.Write(ref transferState, TransferReleased);
                Game.CharactersInUse.Remove(characterId);
                Game.PublishServerEvent(new ServerEvent
                {
                    Type = ServerEventType.CharacterDisconnected,
                    TimeUtc = DateTime.UtcNow,
                    Payload = new CharacterDisconnectedEventPayload(this)
                });
                Character = null;
                Space = null;
            }
            foreach (var player in Game.AllPlayers.Where(x => x != this))
                player.RpcClient.OnPlayerLeave(ID, Name);
            Client.Disconnect(DisconnectReason.Unknown);
            if (Volatile.Read(ref sourceDisconnected) != 0)
                RemoveDisconnectedTransferPlayer();
            return true;
        }

        private void FinalizeDisconnectedTransfer()
        {
            if (Character != null)
            {
                Game.CharactersInUse.Remove(Character.ID);
                Game.PublishServerEvent(new ServerEvent
                {
                    Type = ServerEventType.CharacterDisconnected,
                    TimeUtc = DateTime.UtcNow,
                    Payload = new CharacterDisconnectedEventPayload(this)
                });
                Character = null;
            }
            Space = null;
            RemoveDisconnectedTransferPlayer();
        }

        private void RemoveDisconnectedTransferPlayer()
        {
            lock (Game.ConnectedPlayers)
                Game.ConnectedPlayers.Remove(this);
        }

        private const string SAVE_ALPHABET = "23456789bcdfghjlmnpqrstvwxyz";

        private static string EncodeTime(long number)
        {
            if (number < 0)
                throw new ArgumentException();
            var builder = new StringBuilder();
            var divisor = (long) SAVE_ALPHABET.Length;

            while (number > 0)
            {
                number = Math.DivRem(number, divisor, out var rem);
                builder.Append(SAVE_ALPHABET[(int) rem]);
            }

            return new string(builder.ToString().Reverse().ToArray().AsSpan(
                builder.Length - 4, 4));
        }

        public Task<string> SaveSP(string? description, int ids, bool isAutoSave, DateTime? timeStamp)
        {
            var completionSource = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (transferSync)
            {
                if (transferState != TransferActive)
                    return Task.FromException<string>(new InvalidOperationException("Character is frozen for transfer."));
                saveActions.Enqueue(() =>
                {
                    var capturedSnapshotGeneration = Volatile.Read(ref gatewaySnapshotGeneration);
                    if (Character != null)
                    {
                        using var c = Character.BeginTransaction();
                        c.UpdatePosition(Base, System, Position, Orientation);
                        var n = DateTime.UtcNow;
                        c.UpdateTime(Character.Time + (n - StartTime).Seconds);
                        StartTime = n;
                    }

                    SaveGame sg;

                    lock (thns)
                    {
                        sg = SaveWriter.CreateSave(Character!, description, ids, timeStamp, Game.GameData, thns.Rtcs,
                            thns.Ambients, Story, MPlayer);
                    }

                    string path;
                    MissionRuntime?.WriteActiveTriggers(sg);

                    if (isAutoSave)
                    {
                        path = Path.Combine(SaveFolder, "AutoSave.fl");
                    }
                    else
                    {
                        var filename = $"Save0{EncodeTime(DateTimeOffset.Now.ToUnixTimeSeconds())}.fl";
                        path = Path.Combine(SaveFolder, filename);
                        int i = 0;

                        while (File.Exists(path))
                        {
                            filename = $"Save0{EncodeTime(DateTimeOffset.Now.ToUnixTimeSeconds())}{i++}.fl";
                            path = Path.Combine(SaveFolder, filename);
                        }
                    }

                    IniWriter.WriteIniFile(path, sg.ToIni());
                    if (GatewayCharacterId > 0)
                        _ = CompleteGatewaySaveAsync(sg, path, completionSource, capturedSnapshotGeneration);
                    else
                        completionSource.SetResult(path);

                    if (isAutoSave || ids != 0)
                    {
                        // For the "load autosave" functionality
                        rpcClient.SPSetAutosave(path);
                    }
                });
            }
            return completionSource.Task;
        }

        private void LoggedOut()
        {
            StopGatewayLeaseRenewal();
            if (Character != null)
            {
                using var c = Character.BeginTransaction();
                c.UpdatePosition(Base, System, Position, Orientation);
                c.UpdateTime(Character.Time + (DateTime.UtcNow - StartTime).Seconds);
                Space?.Leave(false);
                Space = null;
                foreach (var player in Game.AllPlayers.Where(x => x != this))
                    player.RpcClient.OnPlayerLeave(ID, Name);
                Game.CharactersInUse.Remove(Character.ID);

                Game.PublishServerEvent(new ServerEvent
                {
                    Type = ServerEventType.CharacterDisconnected,
                    TimeUtc = DateTime.UtcNow,
                    Payload = new CharacterDisconnectedEventPayload(this)
                });

                Character = null;
            }
            FLLog.Info("Gateway", "Publishing player disconnect after character cleanup completed.");
            Game.PublishServerEvent(new ServerEvent
            {
                Type = ServerEventType.PlayerDisconnected,
                TimeUtc = DateTime.UtcNow,
                Payload = new PlayerDisconnectedEventPayload(this, DisconnectReason.Unknown)
            });

        }

        public Task Disconnected()
        {
            if (Volatile.Read(ref transferState) == TransferReleased)
            {
                FLLog.Info("Gateway", "Skipping lease release because character ownership was committed to a target instance.");
                RemoveDisconnectedTransferPlayer();
                return Task.CompletedTask;
            }
            if (TransferInProgress)
            {
                FLLog.Info("Gateway", "Deferring lease release while character transfer recovery remains active.");
                Volatile.Write(ref sourceDisconnected, 1);
                return Task.CompletedTask;
            }
            lock (disconnectSync)
            {
                if (disconnectTask != null) return disconnectTask;
                FLLog.Info("Gateway", "Starting normal character disconnect cleanup.");
                disconnectTask = CompleteDisconnectAsync();
                return disconnectTask;
            }
        }

        private readonly object disconnectSync = new();
        private Task? disconnectTask;

        private async Task CompleteDisconnectAsync()
        {
            try
            {
                if (packetQueueTask != null)
                {
                    inputPackets.Complete();
                    await Task.WhenAny(packetQueueTask, Task.Delay(TimeSpan.FromSeconds(1))).ConfigureAwait(false);
                }

                if (Character != null && GatewayCharacterId > 0 && GatewayLeaseToken is { } leaseToken &&
                    GatewayLeaseVersion > 0 && GatewaySessionId != Guid.Empty)
                {
                    try
                    {
                        if (await QueueGatewayShutdownSnapshot().ConfigureAwait(false))
                        {
                            FLLog.Info("Gateway", "Final character snapshot confirmed; releasing the current lease.");
                            await Game.ReleaseCharacterLeaseAsync(GatewayCharacterId, GatewaySessionId, leaseToken,
                                GatewayLeaseVersion).ConfigureAwait(false);
                            GatewayLeaseToken = null;
                            FLLog.Info("Gateway", "Character lease released after the final snapshot.");
                        }
                        else
                        {
                            FLLog.Warning("Gateway", "Character lease retained because final snapshot was not confirmed.");
                        }
                    }
                    catch (Exception error)
                    {
                        FLLog.Warning("Gateway", $"Character lease retained after disconnect ({error.GetType().Name}).");
                    }
                }
                else if (Character != null)
                {
                    FLLog.Warning("Gateway", "Character lease retained because its session or fencing context is incomplete.");
                }

            }
            catch (Exception error)
            {
                FLLog.Error("Server", $"Player disconnect cleanup failed ({error.GetType().Name}).");
            }
            finally
            {
                try
                {
                    LoggedOut();
                }
                catch (Exception logoutError)
                {
                    FLLog.Error("Server", $"Player logout after disconnect failed ({logoutError.GetType().Name}).");
                }
                RemoveDisconnectedTransferPlayer();
            }
        }

        public void JumpTo(string system, string target, JumperNpc[] jumpers)
        {
            if (jumpPending)
            {
                FLLog.Info("Player", $"Ignoring duplicate jump request to {system} - {target}");
                return;
            }

            if (Game.ClusterTransfersEnabled && !Game.OwnsSystem(system))
            {
                if (Character == null)
                    return;
                pendingClusterJumpers = jumpers;
                pendingClusterJumpSourceWorld = Space?.World;
                rpcClient.StartJumpTunnel(system, target, StableCharacterId);
                return;
            }

            if (jumpers.Length > 0 && Space is { } sourceSpace)
                _ = sourceSpace.World.FreezeJumpersAsync(jumpers, MissionRuntime);

            jumpPending = true;
            rpcClient.StartLocalJumpTunnel(system);
            FLLog.Debug("Player", $"Jumping to {system} - {target}");

            if (Space != null)
            {
                msnRuntime?.SystemExit(System, "Player");
                Space.Leave(false);
            }

            Space = null;
            ClearScan();
            var sys = Game.GameData.Items.Systems.Get(system)!
                ;
            Game.Worlds.RequestWorld(sys, (world) =>
            {
                var obj = sys.Objects.FirstOrDefault((o) =>
                    o.Nickname.Equals(target, StringComparison.OrdinalIgnoreCase));

                System = system;
                Base = null;
                Position = Vector3.Zero;
                Orientation = Quaternion.Identity;

                if (obj == null)
                {
                    FLLog.Error("Server", $"Can't find target {target} to spawn player in {system}");
                }
                else
                {
                    Position = obj.Position;
                    Orientation = obj.Rotation;
                    Position = Vector3.Transform(new Vector3(0, 0, 500), Orientation) +
                               obj.Position; // TODO: This is bad
                }

                Baseside = null;
                Base = null;
                world.EnqueueAction(() =>
                {
                    try
                    {
                        Space = new SpacePlayer(world, this);
                        rpcClient.SpawnPlayer(ID, System, world.GameWorld.CrcTranslation.ToArray(), Objective, Position,
                            Orientation, Character!.GetDestroyedParts(), world.CurrentTick);
                        var pship = world.SpawnPlayer(this, Position, Orientation);
                        world.Population.PopulateInitialAroundPlayer(pship);
                        HandleSpaceEntry();
                        msnRuntime?.SystemEnter(system, "Player");
                        Game.PublishServerEvent(new ServerEvent
                        {
                            Type = ServerEventType.PlayerSystemChanged,
                            TimeUtc = DateTime.UtcNow,
                            Payload = new PlayerSystemChangedEventPayload(this, system)
                        });
                    }
                    finally
                    {
                        jumpPending = false;
                    }
                });
                world.DelayAction(() => { world.SpawnJumpers(target, jumpers, MissionRuntime!); }, 4);
            }, msnPreload);
        }

        public void LaunchFromBase(Action? afterLaunch = null)
        {
            if (Character?.Ship == null)
            {
                FLLog.Error("Server", $"{Name} cannot launch without a ship");
                return;
            }

            if (Base == null)
            {
                rpcClient.OnConsoleMessage("You are not on a base.");
                return;
            }

            if (!Character.Items.Any(item =>
                    item.Equipment is LibreLancer.Data.GameData.Items.PowerEquipment))
            {
                rpcClient.OnConsoleMessage("You cannot launch without a powercore installed.");
                return;
            }

            ClearScan();
            var b = Game.GameData.Items.Bases.Get(Base)!;
            var sys = Game.GameData.Items.Systems.Get(b.System);
            Game.Worlds.RequestWorld(sys!, (world) =>
            {
                Space = new SpacePlayer(world, this);
                var launchBase = Base;
                var obj = sys!.Objects.FirstOrDefault((o) =>
                {
                    return (o.Dock is { Kind: DockKinds.Base } &&
                            o.Dock.Target!.Equals(launchBase, StringComparison.OrdinalIgnoreCase));
                });
                System = b.System!;
                Orientation = Quaternion.Identity;
                Position = Vector3.Zero;

                Baseside = null;
                Base = null;
                world.EnqueueAction(() =>
                {
                    GameObject? undockFrom = null;
                    if (obj != null)
                    {
                        undockFrom = world.GameWorld.GetObject(obj.Nickname);
                        Position = obj.Position;
                        Orientation = obj.Rotation;
                    }
                    else if (launchBase != null)
                    {
                        undockFrom = MissionRuntime?.SpawnMissionSolarForBase(launchBase, world);
                        if (undockFrom != null)
                        {
                            Position = undockFrom.Transform.Position;
                            Orientation = undockFrom.Transform.Orientation;
                        }
                    }

                    if (undockFrom == null)
                    {
                        FLLog.Error("Base", "Can't find object in " + sys.Nickname + " docking to " + b.Nickname);
                    }
                    else
                    {
                        Position = Vector3.Transform(new Vector3(0, 0, 500), Orientation) +
                                   Position; // TODO: This is bad
                    }

                    SDockableComponent? sd = null;
                    var undockIndex = 0;

                    if (undockFrom?.TryGetComponent(out sd) ?? false)
                    {
                        if (!sd!.TryReserveUndockIndex(out undockIndex))
                        {
                            FLLog.Warning("Server", $"Could not reserve spawn point for {undockFrom}");
                            return;
                        }

                        if (!sd.TryGetSpawnPoint(undockIndex, out var tr))
                        {
                            sd.ReleaseUndockIndex(undockIndex);
                            FLLog.Warning("Server", $"Could not get spawn point {undockIndex} for {undockFrom}");
                            return;
                        }
                        Position = tr.Position;
                        Orientation = tr.Orientation;
                    }
                    else
                    {
                        undockFrom = null;
                    }

                    rpcClient.SpawnPlayer(ID, System, world.GameWorld.CrcTranslation.ToArray(), Objective, Position,
                        Orientation, Character!.GetDestroyedParts(), world.CurrentTick);
                    var pship = world.SpawnPlayer(this, Position, Orientation);
                    world.Population.PopulateInitialAroundPlayer(pship);

                    if (undockFrom != null)
                    {
                        sd!.UndockShip(pship, world.GameWorld, undockIndex);
                        rpcClient.UndockFrom(undockFrom, undockIndex);

                    }

                    HandleSpaceEntry();
                    afterLaunch?.Invoke();
                });
            }, msnPreload);
        }

        void IServerPlayer.Launch() => LaunchFromBase();
    }
}
