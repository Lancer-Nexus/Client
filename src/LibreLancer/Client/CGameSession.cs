// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using LibreLancer.Data;
using LibreLancer.Data.GameData;
using LibreLancer.Data.GameData.World;
using LibreLancer.Data.Schema.Effects;
using LibreLancer.Data.Schema.Missions;
using LibreLancer.Interface;
using LibreLancer.Missions;
using LibreLancer.Net;
using LibreLancer.Net.Protocol;
using LibreLancer.Net.Protocol.RpcPackets;
using LibreLancer.Resources;
using LibreLancer.Server;
using LibreLancer.World;
using LancerNexus.Protocol;

namespace LibreLancer.Client;

public partial class CGameSession : IClientPlayer
{
    private readonly ConcurrentDictionary<Guid, (string Endpoint, string Ticket, string InstanceId, string SystemId)> pendingTransfers = new();
    private readonly object jumpTransitionLock = new();
    private string? pendingJumpSourceSystem;
    private string? pendingJumpTargetSystem;
    private JumpGateEffect? pendingJumpProfile;
    private GateTunnel? pendingJumpTunnel;
    private static readonly int NewPlayerIds = 393298;
    private static readonly int DepartingPlayerIds = 393299;

    public List<StoryCutsceneIni> ActiveCutscenes = [];
    private AllowedDocking? allowedDocking;
    private readonly Queue<Action> audioActions = new();

    public Dictionary<uint, ulong> BaselinePrices = new();
    public ChatSource Chats = new();
    private readonly IPacketConnection connection;
    private SocialMembershipReadResultV1? socialMembership;
    private string socialMessage = "";
    private int socialOperationRunning;
    private readonly object socialStateLock = new();
    private readonly CancellationTokenSource chatCancellation = new();
    private readonly ConcurrentDictionary<ChatChannelKindV1, ChatChannelCursorV1> chatCursors = new();
    private readonly Func<Uri, NexusGatewayLogin> chatGatewayFactory;
    private readonly Func<GameNetClient, CancellationToken, Task> refreshClusterSession;
    private readonly Action returnToMenu;
    private Task? chatReadTask;
    private int chatReadStarted;
    private int chatSendRunning;
    private long lastWhisperCharacterId;
    private string? lastWhisperCharacterName;
    public long Credits;
    public NetObjective CurrentObjective;
    public int CurrentRank;
    private string? departingPlayerStr;

    private int enterCount;

    internal Task? GatewayChatTask => chatReadTask;

    public Action<IPacket>? ExtraPackets;
    public FreelancerGame Game;
    private readonly ConcurrentQueue<Action> gameplayActions = new();


    public SoldGood[] Goods = null!;

    private bool hasChanged;

    private bool inTradelane;
    public bool InTradelane => inTradelane;

    internal void SetPendingJumpArrival(string sourceSystem, string targetSystem,
        JumpGateEffect profile, GateTunnel? tunnel)
    {
        lock (jumpTransitionLock)
        {
            pendingJumpSourceSystem = sourceSystem;
            pendingJumpTargetSystem = targetSystem;
            pendingJumpProfile = profile;
            pendingJumpTunnel = tunnel;
        }
    }

    internal bool TryConsumeJumpArrival(string system, out string sourceSystem,
        out JumpGateEffect? profile, out GateTunnel? tunnel)
    {
        lock (jumpTransitionLock)
        {
            if (pendingJumpTargetSystem == null ||
                !pendingJumpTargetSystem.Equals(system, StringComparison.OrdinalIgnoreCase))
            {
                sourceSystem = string.Empty;
                profile = null;
                tunnel = null;
                return false;
            }

            sourceSystem = pendingJumpSourceSystem ?? string.Empty;
            profile = pendingJumpProfile;
            tunnel = pendingJumpTunnel;
            ClearPendingJumpArrival();
            return true;
        }
    }

    internal void CancelPendingJumpArrival()
    {
        lock (jumpTransitionLock)
            ClearPendingJumpArrival();
    }

    private void CancelPendingJumpArrivalForOtherSystem(string system)
    {
        lock (jumpTransitionLock)
        {
            if (pendingJumpTargetSystem != null &&
                !pendingJumpTargetSystem.Equals(system, StringComparison.OrdinalIgnoreCase))
                ClearPendingJumpArrival();
        }
    }

    private void ClearPendingJumpArrival()
    {
        pendingJumpSourceSystem = null;
        pendingJumpTargetSystem = null;
        pendingJumpProfile = null;
        pendingJumpTunnel = null;
    }
    public List<NetCargo> Items = [];
    private bool maneuversLocked;
    private readonly HashSet<ManeuverType> disabledManeuvers = [];

    private PlayerInventory lastInventory = new();
    private string? currentBase;
    private string? currentRoom;
    public long NetWorth;

    private string? newPlayerStr;
    public NewsArticle[] News = [];
    public NetMissionOffer[] MissionOffers = [];
    private NetMissionOffer? activeRandomMissionOffer;
    public long NextLevelWorth;
    public Action? ObjectiveUpdated;
    public Action<NetBaseNpcDialog>? OnBaseNpcDialog;
    public NetBaseNpcDialog? BaseNpcDialog;

    public Action? OnUpdateInventory;
    public Action? OnUpdatePlayerShip;
    private bool paused;
    public bool DynamicMarketV1Enabled { get; private set; }
    public string? PlayerBase;
    private bool systemEntryAnnouncementPending;
    public int PlayerNetID;
    public readonly HashSet<uint> PlayerDestroyedParts = [];
    public Quaternion PlayerOrientation;
    public Vector3 PlayerPosition;
    public ReputationCollection PlayerReputations = new();
    private DateTime playerSessionStart = DateTime.UtcNow;
    public Ship? PlayerShip;

    public string PlayerSystem = null!;
    private double playerTotalTime;

    public ConcurrentQueue<Popup> Popups = new();

    public NetResponseHandler ResponseHandler;
    private ObjNetId? scanId;
    private NetLoadout? scanLoadout;
    private UIInventoryItem[] scannedInventory = [];
    public NetSoldShip[]? Ships;
    public ulong ShipWorth;

    public bool IsManeuverEnabled(string maneuver)
    {
        if (maneuver.Equals("FreeFlight", StringComparison.OrdinalIgnoreCase) && InTradelane)
            return true;

        if (maneuversLocked)
            return false;
        if (maneuver.Equals("Dock", StringComparison.OrdinalIgnoreCase))
            return !disabledManeuvers.Contains(ManeuverType.Dock);
        if (maneuver.Equals("Goto", StringComparison.OrdinalIgnoreCase))
            return !disabledManeuvers.Contains(ManeuverType.GoTo);
        if (maneuver.Equals("Formation", StringComparison.OrdinalIgnoreCase))
            return !disabledManeuvers.Contains(ManeuverType.Formation);
        return maneuver.Equals("FreeFlight", StringComparison.OrdinalIgnoreCase);
    }
    private SpaceGameplay? spaceGameplay;

    // Use only for Single Player
    // Works because the data is already loaded,
    // and this is really only waiting for the embedded server to start
    private bool started;
    public PlayerStats Statistics = new();
    public DynamicThn Thns = new();
    private readonly Queue<Action> uiActions = new();
    public Dictionary<uint, VisitFlags> Visits = new();

    public uint WorldTick = 0;

    public CGameSession(FreelancerGame g, IPacketConnection connection)
        : this(g, connection, static uri => new NexusGatewayLogin(uri),
            static (client, cancellationToken) => client.RefreshClusterSessionAsync(cancellationToken))
    {
    }

    internal CGameSession(FreelancerGame g, IPacketConnection connection,
        Func<Uri, NexusGatewayLogin> chatGatewayFactory,
        Func<GameNetClient, CancellationToken, Task> refreshClusterSession,
        Action? returnToMenu = null)
    {
        Game = g;
        this.connection = connection;
        this.chatGatewayFactory = chatGatewayFactory;
        this.refreshClusterSession = refreshClusterSession;
        this.returnToMenu = returnToMenu ?? (() => Game.ChangeState(new LuaMenu(Game)));
        Chats.ConfigureEnabledChannels(g.Config.ChatEnabledChannels);
        Chats.ConfigureChannelColors(g.Config.ChatChannelColors);
        Chats.ConfigureMentionHighlightColor(g.Config.ChatMentionHighlightColor);
        Chats.ChannelFiltersChanged += value =>
        {
            g.Config.ChatEnabledChannels = value;
            g.Config.Save();
        };
        Chats.ChannelColorsChanged += value =>
        {
            g.Config.ChatChannelColors = value;
            g.Config.Save();
        };
        Chats.MentionHighlightColorChanged += value =>
        {
            g.Config.ChatMentionHighlightColor = value;
            g.Config.Save();
        };
        ResponseHandler = new NetResponseHandler();
        RpcServer = new RemoteServerPlayer(connection, ResponseHandler);
        SpaceRpc = new RemoteSpacePlayer(connection, ResponseHandler);
        BaseRpc = new RemoteBasesidePlayer(connection, ResponseHandler);
    }

    public IServerPlayer RpcServer { get; }

    public IBasesidePlayer BaseRpc { get; }

    public ISpacePlayer SpaceRpc { get; }

    public double WorldTime => WorldTick * (1 / 60.0f);

    public bool Multiplayer => connection is GameNetClient;

    public bool SocialIdentityAvailable => connection is GameNetClient client &&
        client.ClusterSessionId != Guid.Empty &&
        client.ClusterAccountId != Guid.Empty && client.ClusterCharacterId > 0 &&
        !string.IsNullOrWhiteSpace(client.ClusterGatewayUrl) && !string.IsNullOrWhiteSpace(client.ClusterAccessToken);

    public bool SocialAvailable => connection is GameNetClient client &&
        client.ClusterGuildAllianceManagementEnabled && SocialIdentityAvailable;

    public LuaCompatibleDictionary SocialView()
    {
        var membership = GetSocialMembership();
        string message;
        lock (socialStateLock) message = socialMessage;
        var view = new LuaCompatibleDictionary();
        var guild = membership?.Guild;
        var alliance = membership?.Alliance;
        view.Set("available", SocialAvailable);
        view.Set("identityAvailable", SocialIdentityAvailable);
        view.Set("busy", Volatile.Read(ref socialOperationRunning) != 0);
        view.Set("message", message);
        view.Set("guildId", guild?.GuildId.ToString("D") ?? "");
        view.Set("guildName", guild?.Name ?? "");
        view.Set("guildTag", guild?.Tag ?? "");
        view.Set("guildRole", guild is null ? 0 : (int)guild.Role);
        view.Set("guildRevision", guild?.Revision ?? 0);
        view.Set("allianceId", alliance?.AllianceId.ToString("D") ?? "");
        view.Set("allianceName", alliance?.Name ?? "");
        view.Set("allianceRevision", alliance?.Revision ?? 0);
        view.Set("members", (membership?.GuildMembers ?? []).Select(member =>
        {
            var row = new LuaCompatibleDictionary();
            row.Set("characterId", member.CharacterId);
            row.Set("name", member.Name);
            row.Set("role", (int)member.Role);
            return row;
        }).ToArray());
        view.Set("guildInvitations", (membership?.GuildInvitations ?? []).Select(invite =>
        {
            var row = new LuaCompatibleDictionary();
            row.Set("invitationId", invite.InvitationId.ToString("D"));
            row.Set("guildId", invite.GuildId.ToString("D"));
            row.Set("guildName", invite.GuildName);
            row.Set("otherId", invite.OtherCharacterId);
            row.Set("otherName", invite.OtherCharacterName);
            row.Set("expiresAtUtc", invite.ExpiresAtUtc.ToString("u"));
            row.Set("incoming", invite.IsIncoming);
            return row;
        }).ToArray());
        view.Set("allianceGuilds", (membership?.AllianceGuilds ?? []).Select(memberGuild =>
        {
            var row = new LuaCompatibleDictionary();
            row.Set("guildId", memberGuild.GuildId.ToString("D"));
            row.Set("name", memberGuild.Name);
            row.Set("tag", memberGuild.Tag);
            row.Set("memberCount", memberGuild.MemberCount);
            row.Set("leader", memberGuild.IsLeader);
            return row;
        }).ToArray());
        view.Set("allianceInvitations", (membership?.AllianceInvitations ?? []).Select(invite =>
        {
            var row = new LuaCompatibleDictionary();
            row.Set("invitationId", invite.InvitationId.ToString("D"));
            row.Set("allianceId", invite.AllianceId.ToString("D"));
            row.Set("allianceName", invite.AllianceName);
            row.Set("otherGuildId", invite.OtherGuildId.ToString("D"));
            row.Set("otherGuildName", invite.OtherGuildName);
            row.Set("expiresAtUtc", invite.ExpiresAtUtc.ToString("u"));
            row.Set("incoming", invite.IsIncoming);
            return row;
        }).ToArray());
        return view;
    }

    public void RefreshSocialMembership() => StartSocialOperation(async (gateway, client, cancellationToken) =>
    {
        var result = await gateway.ReadSocialMembershipAsync(client.ClusterAccessToken, client.ClusterAccountId,
            client.ClusterSessionId, client.ClusterCharacterId, cancellationToken);
        SetSocialMembership(result);
        SetSocialMessage("Social-Daten aktualisiert");
    });

    public void SocialCreateGuild(string name, string tag) => StartSocialOperation(async (gateway, client, cancellationToken) =>
    {
        var operationId = Guid.NewGuid();
        var request = new GuildCreateRequestV1 { CorrelationId = Guid.NewGuid(), OperationId = operationId,
            AccountId = client.ClusterAccountId, SessionId = client.ClusterSessionId,
            FounderCharacterId = client.ClusterCharacterId, Name = name.Trim(), Tag = tag.Trim().ToUpperInvariant(),
            IdempotencyKey = operationId.ToString("N") };
        var result = await gateway.CreateGuildAsync(client.ClusterAccessToken, request, cancellationToken);
        SetSocialMessage(result.Status == SocialMutationStatusV1.Applied ? "Gilde erstellt" : result.ReasonCode);
        SetSocialMembership(await gateway.ReadSocialMembershipAsync(client.ClusterAccessToken, client.ClusterAccountId,
            client.ClusterSessionId, client.ClusterCharacterId, cancellationToken));
    });

    public void SocialCreateAlliance(string name) => StartSocialOperation(async (gateway, client, cancellationToken) =>
    {
        if (GetSocialMembership()?.Guild is not { Role: GuildRoleV1.Leader } guild)
            throw new InvalidOperationException("Nur die Gildenleitung kann eine Allianz gründen.");
        var operationId = Guid.NewGuid();
        var request = new AllianceCreateRequestV1 { CorrelationId = Guid.NewGuid(), OperationId = operationId,
            AccountId = client.ClusterAccountId, SessionId = client.ClusterSessionId,
            ActorCharacterId = client.ClusterCharacterId, GuildId = guild.GuildId, Name = name.Trim(),
            IdempotencyKey = operationId.ToString("N") };
        var result = await gateway.CreateAllianceAsync(client.ClusterAccessToken, request, cancellationToken);
        SetSocialMessage(result.Status == SocialMutationStatusV1.Applied ? "Allianz gegründet" : result.ReasonCode);
        SetSocialMembership(await gateway.ReadSocialMembershipAsync(client.ClusterAccessToken, client.ClusterAccountId,
            client.ClusterSessionId, client.ClusterCharacterId, cancellationToken));
    });

    public void SocialGuildInvite(long targetCharacterId) => RunGuildMutation(GuildMutationKindV1.InviteCharacter,
        targetCharacterId: targetCharacterId);
    public void SocialGuildRespond(string invitationId, bool accept)
    {
        if (!Guid.TryParse(invitationId, out var parsed)) { SetSocialMessage("Ungültige Einladungs-ID"); return; }
        RunGuildMutation(accept ? GuildMutationKindV1.AcceptInvitation : GuildMutationKindV1.DeclineInvitation,
            invitationId: parsed);
    }
    public void SocialGuildLeave() => RunGuildMutation(GuildMutationKindV1.Leave);
    public void SocialGuildRemove(long characterId) => RunGuildMutation(GuildMutationKindV1.RemoveMember,
        targetCharacterId: characterId);
    public void SocialGuildSetRole(long characterId, int role) => RunGuildMutation(GuildMutationKindV1.SetMemberRole,
        targetCharacterId: characterId, targetRole: (GuildRoleV1)role);
    public void SocialGuildTransfer(long characterId) => RunGuildMutation(GuildMutationKindV1.TransferLeadership,
        targetCharacterId: characterId);
    public void SocialGuildDisband() => RunGuildMutation(GuildMutationKindV1.Disband);

    public void SocialAllianceInvite(string guildId)
    {
        if (!Guid.TryParse(guildId, out var parsed)) { SetSocialMessage("Ungültige Gilden-ID"); return; }
        RunAllianceMutation(AllianceMutationKindV1.InviteGuild, targetGuildId: parsed);
    }
    public void SocialAllianceRespond(string invitationId, bool accept)
    {
        if (!Guid.TryParse(invitationId, out var parsed)) { SetSocialMessage("Ungültige Einladungs-ID"); return; }
        RunAllianceMutation(accept ? AllianceMutationKindV1.AcceptInvitation : AllianceMutationKindV1.DeclineInvitation,
            invitationId: parsed);
    }
    public void SocialAllianceLeave() => RunAllianceMutation(AllianceMutationKindV1.Leave);
    public void SocialAllianceRemove(string guildId)
    {
        if (!Guid.TryParse(guildId, out var parsed)) { SetSocialMessage("Ungültige Gilden-ID"); return; }
        RunAllianceMutation(AllianceMutationKindV1.RemoveGuild, targetGuildId: parsed);
    }
    public void SocialAllianceTransfer(string guildId)
    {
        if (!Guid.TryParse(guildId, out var parsed)) { SetSocialMessage("Ungültige Gilden-ID"); return; }
        RunAllianceMutation(AllianceMutationKindV1.TransferLeadership, targetGuildId: parsed);
    }
    public void SocialAllianceDisband() => RunAllianceMutation(AllianceMutationKindV1.Disband);

    private void RunGuildMutation(GuildMutationKindV1 mutation, long? targetCharacterId = null,
        Guid? invitationId = null, GuildRoleV1? targetRole = null) => StartSocialOperation(async (gateway, client, cancellationToken) =>
    {
        var membership = GetSocialMembership();
        var isInvitationResponse = mutation is GuildMutationKindV1.AcceptInvitation or GuildMutationKindV1.DeclineInvitation;
        if (!isInvitationResponse && membership?.Guild is null)
            throw new InvalidOperationException("Diese Figur ist in keiner Gilde.");
        var operationId = Guid.NewGuid();
        var request = new GuildMutationRequestV1 { CorrelationId = Guid.NewGuid(), OperationId = operationId,
            AccountId = client.ClusterAccountId, SessionId = client.ClusterSessionId,
            ActorCharacterId = client.ClusterCharacterId, GuildId = isInvitationResponse ? null : membership!.Guild!.GuildId,
            Mutation = mutation, TargetCharacterId = targetCharacterId, InvitationId = invitationId,
            TargetRole = targetRole, IdempotencyKey = operationId.ToString("N") };
        var result = await gateway.MutateGuildAsync(client.ClusterAccessToken, request, cancellationToken);
        SetSocialMessage(result.ReasonCode);
        SetSocialMembership(await gateway.ReadSocialMembershipAsync(client.ClusterAccessToken, client.ClusterAccountId,
            client.ClusterSessionId, client.ClusterCharacterId, cancellationToken));
    });

    private void RunAllianceMutation(AllianceMutationKindV1 mutation, Guid? targetGuildId = null,
        Guid? invitationId = null) => StartSocialOperation(async (gateway, client, cancellationToken) =>
    {
        var membership = GetSocialMembership();
        if (membership?.Guild is not { } guild) throw new InvalidOperationException("Diese Figur ist in keiner Gilde.");
        var operationId = Guid.NewGuid();
        var request = new AllianceMutationRequestV1 { CorrelationId = Guid.NewGuid(), OperationId = operationId,
            AccountId = client.ClusterAccountId, SessionId = client.ClusterSessionId,
            ActorCharacterId = client.ClusterCharacterId, ActorGuildId = guild.GuildId,
            AllianceId = mutation is AllianceMutationKindV1.AcceptInvitation or AllianceMutationKindV1.DeclineInvitation
                ? null : membership.Alliance?.AllianceId,
            Mutation = mutation, TargetGuildId = targetGuildId, InvitationId = invitationId,
            IdempotencyKey = operationId.ToString("N") };
        var result = await gateway.MutateAllianceAsync(client.ClusterAccessToken, request, cancellationToken);
        SetSocialMessage(result.ReasonCode);
        SetSocialMembership(await gateway.ReadSocialMembershipAsync(client.ClusterAccessToken, client.ClusterAccountId,
            client.ClusterSessionId, client.ClusterCharacterId, cancellationToken));
    });

    private void StartSocialOperation(Func<NexusGatewayLogin, GameNetClient, System.Threading.CancellationToken, Task> operation)
    {
        if (!SocialAvailable || connection is not GameNetClient client ||
            Interlocked.CompareExchange(ref socialOperationRunning, 1, 0) != 0) return;
        _ = Task.Run(async () =>
        {
            string? failure = null;
            try
            {
                await client.RefreshClusterSessionAsync();
                using var gateway = new NexusGatewayLogin(new Uri(client.ClusterGatewayUrl, UriKind.Absolute));
                await operation(gateway, client, System.Threading.CancellationToken.None);
            }
            catch (Exception error) { failure = error.Message; }
            finally
            {
                Game.QueueUIThread(() =>
                {
                    if (failure is not null) SetSocialMessage(failure);
                    Interlocked.Exchange(ref socialOperationRunning, 0);
                });
            }
        });
    }

    private SocialMembershipReadResultV1? GetSocialMembership()
    {
        lock (socialStateLock) return socialMembership;
    }

    private void SetSocialMembership(SocialMembershipReadResultV1 value)
    {
        lock (socialStateLock) socialMembership = value;
    }

    private void SetSocialMessage(string value)
    {
        lock (socialStateLock) socialMessage = value;
    }

    internal void StartGatewayChat()
    {
        if (connection is not GameNetClient { ClusterMmorpgChatEnabled: true } client ||
            client.ClusterSessionId == Guid.Empty || client.ClusterCharacterId <= 0 ||
            string.IsNullOrWhiteSpace(client.ClusterGatewayUrl))
            return;
        if (Interlocked.CompareExchange(ref chatReadStarted, 1, 0) != 0)
            return;
        chatReadTask = Task.Run(() => GatewayChatReadLoopAsync(client, chatCancellation.Token));
    }

    public LuaCompatibleDictionary[] ChatContacts()
    {
        var contacts = new Dictionary<long, (string Name, string Source)>();
        var ownCharacterId = connection is GameNetClient client ? client.ClusterCharacterId : 0;
        var membership = GetSocialMembership();
        if (membership is not null)
        {
            foreach (var member in membership.GuildMembers)
                if (member.CharacterId != ownCharacterId)
                    contacts[member.CharacterId] = (member.Name, "Gilde");
            foreach (var member in membership.PartyMembers)
                if (member.CharacterId != ownCharacterId)
                    contacts[member.CharacterId] = (member.Name, "Party");
        }
        if (lastWhisperCharacterId > 0 && lastWhisperCharacterId != ownCharacterId &&
            !string.IsNullOrWhiteSpace(lastWhisperCharacterName))
            contacts.TryAdd(lastWhisperCharacterId, (lastWhisperCharacterName, "Whisper"));

        return contacts.OrderBy(contact => contact.Value.Name, StringComparer.OrdinalIgnoreCase)
            .Select(contact =>
            {
                var row = new LuaCompatibleDictionary();
                row.Set("characterId", contact.Key);
                row.Set("name", contact.Value.Name);
                row.Set("source", contact.Value.Source);
                return row;
            }).ToArray();
    }

    private async Task GatewayChatReadLoopAsync(GameNetClient client, CancellationToken cancellationToken)
    {
        using var gateway = chatGatewayFactory(new Uri(client.ClusterGatewayUrl, UriKind.Absolute));
        var retryDelay = TimeSpan.FromSeconds(1);
        var refreshMembershipAt = DateTime.MinValue;
        while (!cancellationToken.IsCancellationRequested && client.IsRunning)
        {
            if (!client.Connected)
            {
                await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken).ConfigureAwait(false);
                continue;
            }
            try
            {
                if (DateTime.UtcNow >= refreshMembershipAt)
                {
                    await refreshClusterSession(client, cancellationToken).ConfigureAwait(false);
                    if (client.ClusterGuildAllianceManagementEnabled || client.ClusterPartyManagementEnabled)
                    {
                        try
                        {
                            var membership = await gateway.ReadSocialMembershipAsync(client.ClusterAccessToken,
                                client.ClusterAccountId, client.ClusterSessionId, client.ClusterCharacterId,
                                cancellationToken).ConfigureAwait(false);
                            SetSocialMembership(membership);
                        }
                        catch (Exception error)
                        {
                            FLLog.Warning("Chat", $"Unable to refresh chat memberships: {error.Message}");
                        }
                    }
                    refreshMembershipAt = DateTime.UtcNow.AddSeconds(30);
                }

                var channels = new List<ChatChannelKindV1>
                {
                    ChatChannelKindV1.World, ChatChannelKindV1.Region, ChatChannelKindV1.Whisper
                };
                var membershipSnapshot = GetSocialMembership();
                if (membershipSnapshot?.Guild is not null) channels.Add(ChatChannelKindV1.Guild);
                if (membershipSnapshot?.Alliance is not null) channels.Add(ChatChannelKindV1.Alliance);
                if (client.ClusterPartyManagementEnabled && membershipSnapshot?.Party is not null)
                    channels.Add(ChatChannelKindV1.Party);
                var request = new ChatReadRequestV1
                {
                    CorrelationId = Guid.NewGuid(), AccountId = client.ClusterAccountId,
                    SessionId = client.ClusterSessionId, CharacterId = client.ClusterCharacterId,
                    Channels = channels.Select(channel => chatCursors.TryGetValue(channel, out var cursor)
                        ? cursor
                        : new ChatChannelCursorV1 { Channel = channel }).ToArray()
                };
                var result = await gateway.ReadChatAsync(client.ClusterAccessToken, request, cancellationToken)
                    .ConfigureAwait(false);
                if (result.Accepted)
                {
                    foreach (var cursor in result.Cursors) chatCursors[cursor.Channel] = cursor;
                    foreach (var message in result.Messages.OrderBy(message => message.CreatedAtUtc))
                        QueueGatewayChatMessage(message, client.ClusterCharacterId);
                    retryDelay = TimeSpan.FromSeconds(1);
                }
                else if (result.ReasonCode == "session_rejected")
                {
                    await refreshClusterSession(client, cancellationToken).ConfigureAwait(false);
                    retryDelay = TimeSpan.FromSeconds(2);
                }
                else
                {
                    if (result.ReasonCode == "membership_required") refreshMembershipAt = DateTime.MinValue;
                    retryDelay = TimeSpan.FromSeconds(3);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (UnauthorizedAccessException)
            {
                try { await refreshClusterSession(client, cancellationToken).ConfigureAwait(false); }
                catch (Exception error)
                {
                    FLLog.Warning("Chat", $"Gateway chat session refresh failed: {error.Message}");
                }
                retryDelay = TimeSpan.FromSeconds(5);
            }
            catch (GatewayRateLimitedException error)
            {
                retryDelay = error.RetryAfter;
            }
            catch (Exception error)
            {
                FLLog.Warning("Chat", $"Gateway chat read failed: {error.Message}");
                retryDelay = TimeSpan.FromSeconds(Math.Min(30, retryDelay.TotalSeconds * 2));
            }
            await Task.Delay(retryDelay, cancellationToken).ConfigureAwait(false);
        }
    }

    private void QueueGatewayChatMessage(ChatMessageV1 message, long recipientCharacterId)
    {
        var label = message.Channel switch
        {
            ChatChannelKindV1.World => "WORLD",
            ChatChannelKindV1.Region => "REGION",
            ChatChannelKindV1.Guild => "GILDE",
            ChatChannelKindV1.Alliance => "ALLIANZ",
            ChatChannelKindV1.Whisper => "FLÜSTERN",
            ChatChannelKindV1.Party => "GRUPPE",
            _ => "CHAT"
        };
        var color = Chats.GetChannelColor(message.Channel);
        Game.QueueUIThread(() =>
        {
            if (message.Channel == ChatChannelKindV1.Whisper &&
                message.RecipientCharacterId == recipientCharacterId && message.SenderCharacterId != recipientCharacterId)
            {
                lastWhisperCharacterId = message.SenderCharacterId;
                lastWhisperCharacterName = message.SenderName;
            }
            var ownName = connection is GameNetClient gameClient ? gameClient.ClusterCharacterName : "";
            Chats.AppendGatewayMessage($"[{label}] {message.SenderName}: {message.Text}", color, "Arial",
                message.Channel, ownName, Chats.GetMentionHighlightColor());
        });
    }

    private void SendGatewayChat(GameNetClient client, ChatCategory category, string input)
    {
        var trimmedInput = input.Trim();
        if (trimmedInput.Equals("/chat", StringComparison.OrdinalIgnoreCase) ||
            trimmedInput.StartsWith("/chat ", StringComparison.OrdinalIgnoreCase))
        {
            HandleChatCommand(trimmedInput);
            return;
        }
        if (category == ChatCategory.Party && input.TrimStart().StartsWith("/party", StringComparison.OrdinalIgnoreCase))
        {
            HandlePartyCommand(client, input.Trim());
            return;
        }
        if (!client.ClusterMmorpgChatEnabled)
        {
            QueueGatewayChatNotice("MMORPG-Chat ist auf diesem Gateway nicht aktiviert.");
            return;
        }
        long? recipient = null;
        string? recipientName = null;
        var text = input.Trim();
        if (category == ChatCategory.Whisper)
        {
            if (TryParseWhisperReply(text, out var replyText))
            {
                if (lastWhisperCharacterId <= 0)
                {
                    QueueGatewayChatNotice("Es gibt noch keinen eingegangenen Whisper, auf den du antworten kannst.");
                    return;
                }
                recipient = lastWhisperCharacterId;
                text = replyText;
            }
            else if (!TryParseWhisperInput(text, out var selector, out var whisperText))
            {
                QueueGatewayChatNotice("Verwendung: /w <Charakter-ID|Figurenname> <Nachricht> oder /r <Antwort>; Namen mit Leerzeichen in Anführungszeichen setzen.");
                return;
            }
            else
            {
                if (long.TryParse(selector, System.Globalization.NumberStyles.None,
                        System.Globalization.CultureInfo.InvariantCulture, out var target))
                {
                    if (target <= 0 || target == client.ClusterCharacterId)
                    { QueueGatewayChatNotice("Ungültiger Whisper-Empfänger."); return; }
                    recipient = target;
                }
                else if (SocialContractValidation.ValidDisplayName(selector, 96)) recipientName = selector;
                else
                { QueueGatewayChatNotice("Der Figurenname ist ungültig."); return; }
                text = whisperText;
            }
        }
        var channel = category switch
        {
            ChatCategory.World => ChatChannelKindV1.World,
            ChatCategory.Region => ChatChannelKindV1.Region,
            ChatCategory.Guild => ChatChannelKindV1.Guild,
            ChatCategory.Alliance => ChatChannelKindV1.Alliance,
            ChatCategory.Party => ChatChannelKindV1.Party,
            ChatCategory.Whisper => ChatChannelKindV1.Whisper,
            _ => (ChatChannelKindV1?)null
        };
        if (channel is null || !ChatContractValidation.ValidMessageText(text))
        {
            QueueGatewayChatNotice("Nachricht ist leer oder zu lang.");
            return;
        }
        if (Interlocked.CompareExchange(ref chatSendRunning, 1, 0) != 0)
        {
            QueueGatewayChatNotice("Chat sendet noch eine Nachricht.");
            return;
        }
        _ = Task.Run(async () =>
        {
            string? failure = null;
            try
            {
                await client.RefreshClusterSessionAsync(chatCancellation.Token).ConfigureAwait(false);
                using var gateway = new NexusGatewayLogin(new Uri(client.ClusterGatewayUrl, UriKind.Absolute));
                var request = new ChatSendRequestV1
                {
                    CorrelationId = Guid.NewGuid(), OperationId = Guid.NewGuid(),
                    AccountId = client.ClusterAccountId, SessionId = client.ClusterSessionId,
                    CharacterId = client.ClusterCharacterId, Channel = channel.Value,
                    RecipientCharacterId = recipient, RecipientCharacterName = recipientName, Text = text
                };
                var result = await gateway.SendChatAsync(client.ClusterAccessToken, request, chatCancellation.Token)
                    .ConfigureAwait(false);
                if (result.Status is not (ChatSendStatusV1.Sent or ChatSendStatusV1.Duplicate))
                    failure = $"Chat-Nachricht abgelehnt: {result.ReasonCode}";
            }
            catch (OperationCanceledException) when (chatCancellation.IsCancellationRequested) { }
            catch (Exception error) { failure = error.Message; }
            finally
            {
                if (failure is not null) QueueGatewayChatNotice(failure);
                Interlocked.Exchange(ref chatSendRunning, 0);
            }
        }, chatCancellation.Token);
    }

    private void HandleChatCommand(string input)
    {
        var parts = input.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 3 && parts[1].Equals("highlight", StringComparison.OrdinalIgnoreCase) &&
            Chats.SetMentionHighlightColor(parts[2]))
        {
            QueueGatewayChatNotice("Erwähnungsfarbe gespeichert.");
            return;
        }
        if (parts.Length != 4 || !parts[1].Equals("color", StringComparison.OrdinalIgnoreCase) ||
            !Enum.TryParse<ChatChannelKindV1>(parts[2], true, out var channel) ||
            !Enum.IsDefined(channel) || !Chats.SetChannelColor(channel, parts[3]))
        {
            QueueGatewayChatNotice("Verwendung: /chat color <world|region|guild|alliance|party|whisper> <RRGGBBAA> oder /chat highlight <RRGGBBAA>");
            return;
        }
        QueueGatewayChatNotice("Chatfarbe für " + parts[2] + " gespeichert.");
    }

    private static bool TryParseWhisperInput(string input, out string selector, out string message)
    {
        selector = "";
        message = "";
        if (!input.StartsWith("/w ", StringComparison.OrdinalIgnoreCase)) return false;
        var remainder = input[3..].TrimStart();
        if (remainder.StartsWith('"'))
        {
            var closingQuote = remainder.IndexOf('"', 1);
            if (closingQuote <= 1 || closingQuote + 1 >= remainder.Length ||
                !char.IsWhiteSpace(remainder[closingQuote + 1])) return false;
            selector = remainder[1..closingQuote];
            message = remainder[(closingQuote + 1)..].Trim();
        }
        else
        {
            var separator = remainder.IndexOf(' ');
            if (separator <= 0 || separator == remainder.Length - 1) return false;
            selector = remainder[..separator];
            message = remainder[(separator + 1)..].Trim();
        }
        return selector.Length > 0 && ChatContractValidation.ValidMessageText(message);
    }

    private static bool TryParseWhisperReply(string input, out string message)
    {
        const string shortCommand = "/r ";
        const string longCommand = "/reply ";
        message = "";
        var prefixLength = input.StartsWith(shortCommand, StringComparison.OrdinalIgnoreCase) ? shortCommand.Length :
            input.StartsWith(longCommand, StringComparison.OrdinalIgnoreCase) ? longCommand.Length : 0;
        if (prefixLength == 0) return false;
        message = input[prefixLength..].Trim();
        return ChatContractValidation.ValidMessageText(message);
    }

    private void QueueGatewayChatNotice(string text) => Game.QueueUIThread(() =>
        Chats.Append(null, BinaryChatMessage.PlainText(text), Color4.LightBlue, "Arial"));

    private void HandlePartyCommand(GameNetClient client, string input)
    {
        if (!client.ClusterPartyManagementEnabled)
        {
            QueueGatewayChatNotice("Party-Verwaltung ist auf diesem Gateway nicht aktiviert.");
            return;
        }
        var parts = input.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length < 2 || parts[1].Equals("help", StringComparison.OrdinalIgnoreCase))
        {
            QueueGatewayChatNotice("Party-Befehle: create, invite <Charakter-ID>, accept/decline <Einladungs-ID>, invitations, members, leave, kick <Charakter-ID>, leader <Charakter-ID>, disband");
            return;
        }
        var operation = parts[1].ToLowerInvariant();
        if (operation == "members")
        {
            RefreshPartyRoster(client, invitations: false);
            return;
        }
        if (operation == "invitations")
        {
            RefreshPartyRoster(client, invitations: true);
            return;
        }

        long? target = null;
        Guid? invitation = null;
        PartyMutationKindV1 mutation;
        switch (operation)
        {
            case "create": mutation = PartyMutationKindV1.Create; break;
            case "invite":
                mutation = PartyMutationKindV1.InviteCharacter;
                if (!TryReadPartyCharacterId(parts, out target)) { QueueGatewayChatNotice("Verwendung: /party invite <Charakter-ID>"); return; }
                break;
            case "accept":
            case "decline":
                mutation = operation == "accept" ? PartyMutationKindV1.AcceptInvitation : PartyMutationKindV1.DeclineInvitation;
                if (parts.Length != 3 || !Guid.TryParse(parts[2], out var inviteId))
                { QueueGatewayChatNotice("Verwendung: /party " + operation + " <Einladungs-ID>"); return; }
                invitation = inviteId;
                break;
            case "leave": mutation = PartyMutationKindV1.Leave; break;
            case "kick":
            case "leader":
                mutation = operation == "kick" ? PartyMutationKindV1.RemoveMember : PartyMutationKindV1.TransferLeadership;
                if (!TryReadPartyCharacterId(parts, out target)) { QueueGatewayChatNotice("Verwendung: /party " + operation + " <Charakter-ID>"); return; }
                break;
            case "disband": mutation = PartyMutationKindV1.Disband; break;
            default:
                QueueGatewayChatNotice("Unbekannter Party-Befehl. /party zeigt die Befehle.");
                return;
        }
        StartPartyMutation(client, mutation, target, invitation);
    }

    private static bool TryReadPartyCharacterId(string[] parts, out long? characterId)
    {
        characterId = null;
        if (parts.Length != 3 || !long.TryParse(parts[2], System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var parsed) || parsed <= 0) return false;
        characterId = parsed;
        return true;
    }

    private void StartPartyMutation(GameNetClient client, PartyMutationKindV1 mutation,
        long? targetCharacterId, Guid? invitationId)
    {
        if (Interlocked.CompareExchange(ref socialOperationRunning, 1, 0) != 0)
        { QueueGatewayChatNotice("Eine soziale Aktion läuft bereits."); return; }
        _ = Task.Run(async () =>
        {
            string? failure = null;
            try
            {
                await client.RefreshClusterSessionAsync(chatCancellation.Token).ConfigureAwait(false);
                using var gateway = new NexusGatewayLogin(new Uri(client.ClusterGatewayUrl, UriKind.Absolute));
                var currentMembership = await gateway.ReadSocialMembershipAsync(client.ClusterAccessToken,
                    client.ClusterAccountId, client.ClusterSessionId, client.ClusterCharacterId,
                    chatCancellation.Token).ConfigureAwait(false);
                SetSocialMembership(currentMembership);
                var needsParty = mutation is PartyMutationKindV1.InviteCharacter or PartyMutationKindV1.Leave or
                    PartyMutationKindV1.RemoveMember or PartyMutationKindV1.TransferLeadership or PartyMutationKindV1.Disband;
                var currentPartyId = needsParty ? currentMembership.Party?.PartyId : null;
                if (needsParty && currentPartyId is null)
                    throw new InvalidOperationException("Du bist in keiner Party.");
                var operationId = Guid.NewGuid();
                var request = new PartyMutationRequestV1
                {
                    CorrelationId = Guid.NewGuid(), OperationId = operationId,
                    AccountId = client.ClusterAccountId, SessionId = client.ClusterSessionId,
                    ActorCharacterId = client.ClusterCharacterId,
                    PartyId = needsParty ? currentPartyId : null,
                    Mutation = mutation,
                    TargetCharacterId = targetCharacterId, InvitationId = invitationId,
                    IdempotencyKey = operationId.ToString("N")
                };
                var result = await gateway.MutatePartyAsync(client.ClusterAccessToken, request, chatCancellation.Token)
                    .ConfigureAwait(false);
                if (result.Status is PartyMutationStatusV1.Applied or PartyMutationStatusV1.Duplicate)
                {
                    QueueGatewayChatNotice(mutation == PartyMutationKindV1.InviteCharacter
                        ? "Party-Einladung erstellt: " + result.InvitationId : "Party-Aktion ausgeführt.");
                    var updated = await gateway.ReadSocialMembershipAsync(client.ClusterAccessToken,
                        client.ClusterAccountId, client.ClusterSessionId, client.ClusterCharacterId,
                        chatCancellation.Token).ConfigureAwait(false);
                    SetSocialMembership(updated);
                }
                else failure = "Party-Aktion abgelehnt: " + result.ReasonCode;
            }
            catch (OperationCanceledException) when (chatCancellation.IsCancellationRequested) { }
            catch (Exception error) { failure = error.Message; }
            finally
            {
                if (failure is not null) QueueGatewayChatNotice(failure);
                Interlocked.Exchange(ref socialOperationRunning, 0);
            }
        }, chatCancellation.Token);
    }

    private void RefreshPartyRoster(GameNetClient client, bool invitations)
    {
        if (Interlocked.CompareExchange(ref socialOperationRunning, 1, 0) != 0)
        { QueueGatewayChatNotice("Eine soziale Aktion läuft bereits."); return; }
        _ = Task.Run(async () =>
        {
            string? failure = null;
            try
            {
                await client.RefreshClusterSessionAsync(chatCancellation.Token).ConfigureAwait(false);
                using var gateway = new NexusGatewayLogin(new Uri(client.ClusterGatewayUrl, UriKind.Absolute));
                var membership = await gateway.ReadSocialMembershipAsync(client.ClusterAccessToken,
                    client.ClusterAccountId, client.ClusterSessionId, client.ClusterCharacterId,
                    chatCancellation.Token).ConfigureAwait(false);
                SetSocialMembership(membership);
                if (invitations)
                {
                    foreach (var invite in membership.PartyInvitations)
                        QueueGatewayChatNotice((invite.IsIncoming ? "Einladung von " : "Einladung an ") +
                            invite.OtherCharacterName + ": " + invite.InvitationId);
                    if (membership.PartyInvitations.Length == 0) QueueGatewayChatNotice("Keine offenen Party-Einladungen.");
                }
                else if (membership.Party is null) QueueGatewayChatNotice("Du bist in keiner Party.");
                else
                {
                    foreach (var member in membership.PartyMembers)
                        QueueGatewayChatNotice((member.IsLeader ? "Leitung: " : "Mitglied: ") + member.Name + " (ID " + member.CharacterId + ")");
                }
            }
            catch (OperationCanceledException) when (chatCancellation.IsCancellationRequested) { }
            catch (Exception error) { failure = error.Message; }
            finally
            {
                if (failure is not null) QueueGatewayChatNotice(failure);
                Interlocked.Exchange(ref socialOperationRunning, 0);
            }
        }, chatCancellation.Token);
    }

    private void StopGatewayChat() => chatCancellation.Cancel();

    public string? ClusterInstanceId => (connection as GameNetClient)?.ClusterInstanceId;
    public string? ClusterSystemId => (connection as GameNetClient)?.ClusterSystemId;
    public string? ClusterEndpoint => (connection as GameNetClient)?.ClusterEndpoint;
    public int NetworkPing => (connection as GameNetClient)?.Ping ?? -1;
    public int NetworkLossPercent => (connection as GameNetClient)?.LossPercent ?? -1;


    public EmbeddedServer? EmbeddedServer => connection as EmbeddedServer;

    public string? AutoSavePath { get; private set; }


    public double CharacterPlayTime => playerTotalTime + (DateTime.UtcNow - playerSessionStart).TotalSeconds;

    void IClientPlayer.SPSetAutosave(string path)
    {
        AutoSavePath = path;
    }

    void IClientPlayer.UpdateStatistics(NetPlayerStatistics stats)
    {
        Statistics.TotalMissions = stats.TotalMissions;
        Statistics.TotalKills = stats.FightersKilled + stats.FreightersKilled + stats.TransportsKilled +
                                stats.BattleshipsKilled;
        Statistics.SystemsVisited = stats.SystemsVisited;
        Statistics.BasesVisited = stats.BasesVisited;
        Statistics.JumpHolesFound = stats.JumpHolesFound;
        Statistics.FightersKilled = stats.FightersKilled;
        Statistics.FreightersKilled = stats.FreightersKilled;
        Statistics.TransportsKilled = stats.TransportsKilled;
        Statistics.BattleshipsKilled = stats.BattleshipsKilled;
    }

    void IClientPlayer.StartTradelane(ObjNetId ring, Quaternion orientation)
    {
        inTradelane = true;
        CompleteActiveTradelaneWaypoint(FLHash.CreateID(PlayerSystem));
        RunSync(() => spaceGameplay?.StartTradelane(ring, orientation));
    }

    void IClientPlayer.TradelaneRing(ObjNetId ring)
    {
        RunSync(() => spaceGameplay?.TradelaneRing(ring));
    }

    void IClientPlayer.UpdateVisits(VisitBundle bundle)
    {
        Visits = new Dictionary<uint, VisitFlags>();

        foreach (var b in bundle.Visits)
            Visits[b.Obj.Hash] = (VisitFlags)b.Visit;
    }

    void IClientPlayer.VisitObject(uint hash, byte flags)
    {
        Visits[hash] = (VisitFlags)flags;
    }

    void IClientPlayer.PopupOpen(int title, int contents, string id)
    {
        FLLog.Debug("CGameSession", "Enqueuing popup");
        Popups.Enqueue(new Popup { Title = title, Contents = contents, ID = id });
    }

    void IClientPlayer.ShowBaseNpcDialog(NetBaseNpcDialog dialog)
    {
        FLLog.Info("NPC", $"NPC dialog received: npc={dialog.Npc}, contents={dialog.Contents}, options={dialog.Options.Length}, focusSystem={dialog.FocusSystemHash}, focusObject={dialog.FocusObjectHash}");
        BaseNpcDialog = dialog;
        if (OnBaseNpcDialog != null)
            uiActions.Enqueue(() => OnBaseNpcDialog(dialog));
        else
            FLLog.Warning("NPC", "NPC dialog received without an active room UI callback");
    }

    void IClientPlayer.StartJumpTunnel(string targetSystem, string target, long characterId)
    {
        inTradelane = false;
        if (connection is not GameNetClient client || string.IsNullOrWhiteSpace(client.ClusterGatewayUrl) ||
            string.IsNullOrWhiteSpace(client.ClusterAccessToken) || client.ClusterSessionId == Guid.Empty || characterId <= 0)
        {
            FLLog.Warning("Client", "Cluster jump is unavailable for this session");
            return;
        }
        // RPC callbacks run on the session update thread. Start the visual before
        // transfer packets can replace the current SpaceGameplay and clear its queue.
        spaceGameplay?.StartJumpTunnel(targetSystem);
        _ = Task.Run(async () =>
        {
            try
            {
                var id = Guid.NewGuid();
                var expiry = DateTime.UtcNow.AddMinutes(1);
                using var gateway = new NexusGatewayLogin(new Uri(client.ClusterGatewayUrl, UriKind.Absolute));
                await client.RefreshClusterSessionAsync();
                var transfer = await gateway.StartTransferAsync(client.ClusterAccessToken, new LancerNexus.Protocol.TransferStartRequest
                {
                    TransferId = id,
                    SessionId = client.ClusterSessionId,
                    CharacterId = characterId,
                    TargetSystemId = targetSystem,
                    ExpiresUtc = expiry,
                    IdempotencyKey = id.ToString("N")
                });
                if (!pendingTransfers.TryAdd(id, (transfer.TargetEndpoint!, transfer.Prepared!.TransferTicket!,
                        transfer.TargetInstanceId!, transfer.TargetSystemId!)))
                    throw new InvalidOperationException("Duplicate transfer identifier.");
                RpcServer.BeginClusterTransfer(id.ToString("N"), characterId, transfer.LeaseVersion,
                    targetSystem, target, transfer.TargetInstanceId!, transfer.TargetEndpoint!);
            }
            catch (Exception error)
            {
                CancelPendingJumpArrival();
                FLLog.Error("Client", $"Unable to prepare cluster jump: {error.Message}");
                uiActions.Enqueue(() =>
                {
                    var message = Game.Debug.Enabled
                        ? $"Cluster transfer failed\nGate: {target}\nTarget system: {targetSystem}\nCause: {error.Message}"
                        : "Die Zielinstanz ist aktuell nicht verfügbar oder wird gewartet.";
                    Game.Typewriter.PlayString(message, new TypewriterStyle
                    {
                        FontSize = 22,
                        Position = new Vector2(30, 350),
                        Color = new Color4(1f, 0.45f, 0.3f, 1f),
                        CharactersPerSecond = 90,
                        DisplayDuration = 8
                    });
                });
            }
        });
    }

    void IClientPlayer.StartLocalJumpTunnel(string targetSystem)
    {
        inTradelane = false;
        // Apply directly before the following SpawnPlayer packet changes the scene.
        spaceGameplay?.StartJumpTunnel(targetSystem);
    }

    void IClientPlayer.TransferSnapshotStaged(string transferIdText, bool succeeded)
    {
        if (!Guid.TryParseExact(transferIdText, "N", out var transferId))
            return;
        if (!pendingTransfers.TryRemove(transferId, out var transfer))
            return;
        if (!succeeded)
        {
            CancelPendingJumpArrival();
            FLLog.Error("Client", "Source could not stage the transfer snapshot");
            uiActions.Enqueue(() =>
            {
                var message = Game.Debug.Enabled
                    ? $"Cluster transfer failed\nTarget instance: {transfer.InstanceId}\nTarget system: {transfer.SystemId}\nCause: The source snapshot could not be staged."
                    : "Die Zielinstanz ist aktuell nicht verfügbar oder wird gewartet.";
                Game.Typewriter.PlayString(message, new TypewriterStyle
                {
                    FontSize = 22,
                    Position = new Vector2(30, 350),
                    Color = new Color4(1f, 0.45f, 0.3f, 1f),
                    CharactersPerSecond = 90,
                    DisplayDuration = 8
                });
            });
            return;
        }
        if (connection is GameNetClient client)
        {
            client.ClusterInstanceId = transfer.InstanceId;
            client.ClusterSystemId = transfer.SystemId;
            client.ClusterEndpoint = transfer.Endpoint;
            client.ReconnectWithTransferTicket(transfer.Endpoint, "lnx-transfer:" + transferId.ToString("N") + ":" + transfer.Ticket);
        }
    }

    void IClientPlayer.SetObjective(NetObjective objective, bool history)
    {
        CurrentObjective = objective;
        if (objective.Kind == ObjectiveKind.NoObjective)
            activeRandomMissionOffer = null;

        if (!history)
            ObjectiveUpdated?.Invoke();
    }

    void IClientPlayer.SetActiveRandomMission(NetMissionOffer offer)
    {
        activeRandomMissionOffer = offer.Id > 0 ? offer : null;
        if (activeRandomMissionOffer.HasValue)
            MissionOffers = [];
    }

    public bool HasActiveRandomMission => activeRandomMissionOffer.HasValue;

    public string? ActiveRandomMissionDescription => activeRandomMissionOffer?.OfferText;

    void IClientPlayer.SetManeuverLock(bool locked)
    {
        maneuversLocked = locked;
    }

    void IClientPlayer.SetManeuverEnabled(ManeuverType maneuver, bool enabled)
    {
        if (enabled)
            disabledManeuvers.Remove(maneuver);
        else
            disabledManeuvers.Add(maneuver);
    }

    void IClientPlayer.OnConsoleMessage(string text)
    {
        FLLog.Info("Console", text);
        var msg = BinaryChatMessage.PlainText(text);

        if (text.Length > 200)
            msg.Segments[0].Size = ChatMessageSize.Small;

        Chats.Append(null, msg, Color4.LimeGreen, "Arial");
    }

    void IClientPlayer.UpdateReputations(NetReputation[] reps)
    {
        foreach (var r in reps)
        {
            var f = Game.GameData.Items.Factions.Get(r.FactionHash);

            if (f != null)
                PlayerReputations.Reputations[f] = r.Reputation;
        }
    }

    void IClientPlayer.UpdateInventory(PlayerInventoryDiff diff)
    {
        if (diff.ResetDestroyedParts)
        {
            PlayerDestroyedParts.Clear();
        }
        lastInventory = diff.Apply(lastInventory);
        Credits = lastInventory.Credits;
        ShipWorth = lastInventory.ShipWorth;
        NetWorth = (long)lastInventory.NetWorth;
        SetSelfLoadout(lastInventory.Loadout);

        QueueInventoryUiUpdate();

        if (spaceGameplay == null && OnUpdatePlayerShip != null)
            uiActions.Enqueue(OnUpdatePlayerShip);
    }

    void IClientPlayer.UpdateCharacterProgress(int rank, long nextNetWorth)
    {
        CurrentRank = rank;
        NextLevelWorth = nextNetWorth;
    }

    public void UpdateSlotCount(int slot, int count)
    {
        var cargo = Items.FirstOrDefault(x => x.ID == slot);
        cargo?.Count = count;

        QueueInventoryUiUpdate();
    }

    public void DeleteSlot(int slot)
    {
        var cargo = Items.FirstOrDefault(x => x.ID == slot);

        if (cargo != null)
            Items.Remove(cargo);

        QueueInventoryUiUpdate();
    }

    public void UpdateWeaponGroups(NetWeaponGroup[] wg)
    {
    }


    void IClientPlayer.BaseEnter(string _base, NetObjective objective, NetThnInfo thns, NewsArticle[] news,
        SoldGood[] goods, NetSoldShip[] ships, NetMissionOffer[] missionOffers, uint[] destroyedParts,
        bool dynamicMarketV1Enabled)
    {
        if (enterCount > 0 && connection is EmbeddedServer es)
        {
            var path = Game.GetSaveFolder();
            SDLIOStream.CreateDirectory(path);
            es.Save(null, true);
        }

        CurrentObjective = objective;
        enterCount++;
        PlayerBase = _base;
        DynamicMarketV1Enabled = dynamicMarketV1Enabled;
        News = news;
        Goods = goods;
        Ships = ships;
        MissionOffers = missionOffers;
        PlayerDestroyedParts.Clear();
        PlayerDestroyedParts.UnionWith(destroyedParts);
        SceneChangeRequired();
        CutsceneUpdate(thns);
    }

    void IClientPlayer.UpdateBaselinePrices(BaselinePriceBundle prices)
    {
        foreach (var p in prices.Prices)
            BaselinePrices[p.GoodCRC] = p.Price;
    }

    void IClientPlayer.UpdateThns(NetThnInfo thns)
    {
        CutsceneUpdate(thns);
    }

    void IClientPlayer.ListPlayers(bool isAdmin)
    {
    }

    void IClientPlayer.ReceiveChatMessage(ChatCategory category, BinaryChatMessage player,
        BinaryChatMessage message)
    {
        Chats.Append(player, message, category.GetColor(), "Arial");
    }

    void IClientPlayer.OnPlayerJoin(int id, string name)
    {
        if (newPlayerStr == null)
            newPlayerStr = Game.GameData.GetInfocardText(NewPlayerIds, Game.Fonts)!.TrimEnd('\n');

        Chats.Append(null, BinaryChatMessage.PlainText($"{newPlayerStr}{name}"), Color4.DarkRed, "Arial");
    }

    void IClientPlayer.OnPlayerLeave(int id, string name)
    {
        if (departingPlayerStr == null)
            departingPlayerStr = Game.GameData.GetInfocardText(DepartingPlayerIds, Game.Fonts)!.TrimEnd('\n');

        Chats.Append(null, BinaryChatMessage.PlainText($"{departingPlayerStr}{name}"), Color4.DarkRed, "Arial");
    }

    void IClientPlayer.UpdatePlayTime(double time, DateTime startTime)
    {
        playerSessionStart = startTime;
        playerTotalTime = time;
    }

    public void Pause()
    {
        if (connection is not EmbeddedServer es)
            return;

        es.Server.LocalPlayer?.Space?.World?.Pause();
        paused = true;
    }

    public void Resume()
    {
        if (connection is not EmbeddedServer es)
            return;

        es.Server.LocalPlayer?.Space?.World?.Resume();
        paused = false;
    }

    public void Save(string description)
    {
        if (connection is EmbeddedServer es)
            Game.Saves.AddFile(es.Save(description, false));
    }

    public void CutsceneUpdate(NetThnInfo info)
    {
        Thns.Unpack(info, Game.GameData);
        ActiveCutscenes = [];

        foreach (var path in Thns.Rtcs)
        {
            var rtc = new StoryCutsceneIni(Game.GameData.Items.Ini.Freelancer.DataPath + path.Script,
                Game.GameData.VFS)
            {
                RefPath = path.Script!
            };

            ActiveCutscenes.Add(rtc);
        }
    }

    public void FinishCutscene(StoryCutsceneIni cutscene)
    {
        ActiveCutscenes.Remove(cutscene);
        RpcServer.RTCComplete(cutscene.RefPath);
    }

    public void RoomEntered(string room, string bse)
    {
        if (currentRoom != null && currentBase != null &&
            (!currentRoom.Equals(room, StringComparison.OrdinalIgnoreCase) ||
             !currentBase.Equals(bse, StringComparison.OrdinalIgnoreCase)))
        {
            RpcServer.OnLocationExit(currentBase, currentRoom);
        }

        currentRoom = room;
        currentBase = bse;
        RpcServer.OnLocationEnter(bse, room);
    }

    private void SceneChangeRequired()
    {
        gameplayActions.Clear();

        if (PlayerBase != null)
        {
            if (spaceGameplay != null)
            {
                var baseId = PlayerBase;
                var oldSpace = spaceGameplay;
                if (oldSpace.ShouldFadeToRoom)
                {
                    oldSpace.FadeToRoom(() =>
                    {
                        spaceGameplay = null;
                        Game.ChangeState(new RoomGameplay(Game, this, baseId));
                    });
                }
                else
                {
                    spaceGameplay = null;
                    Game.ChangeState(new RoomGameplay(Game, this, baseId));
                }
            }
            else
            {
                Game.ChangeState(new RoomGameplay(Game, this, PlayerBase));
            }
        }
        else
        {
            Acks = default;
            processUpdatePackets = false;
            spaceGameplay = new SpaceGameplay(Game, this);
            Game.ChangeState(spaceGameplay);
        }

        hasChanged = true;
    }

    public bool Update(double delta = 0)
    {
        if (CheckDisconnected())
        {
            return true;
        }
        Chats.AgeMessages((float)delta);
        hasChanged = false;
        UpdatePackets();
        UIUpdate();
        return hasChanged;
    }

    private void UpdateAudio()
    {
        while (audioActions.TryDequeue(out var act))
            act();
    }

    private void UIUpdate()
    {
        while (uiActions.TryDequeue(out var act))
            act();
    }

    private void QueueInventoryUiUpdate()
    {
        var handler = OnUpdateInventory;
        if (handler is null)
            return;

        uiActions.Enqueue(() =>
        {
            // A system transition clears this callback before queued UI work drains.
            // Do not invoke a Lua closure owned by the previous HUD scene.
            if (ReferenceEquals(OnUpdateInventory, handler))
                handler();
        });
    }

    public DisplayFaction[] GetUIRelations()
    {
        return PlayerReputations.Reputations
            .Where(x => !x.Key.Hidden)
            .Select(x => new DisplayFaction(x.Key.IdsName, x.Value))
            .OrderBy(x => x.Relationship)
            .ToArray();
    }

    private NetCargo ResolveCargo(NetShipCargo cg)
    {
        var equip = Game.GameData.Items.Equipment.Get(cg.EquipCRC)!;
        return new NetCargo(cg.ID)
        {
            Equipment = equip,
            Hardpoint = cg.Hardpoint,
            Health = cg.Health / 255f,
            Count = cg.Count,
            IsMissionItem = cg.MissionItem
        };
    }

    private void SetSelfLoadout(NetLoadout ld)
    {
        var sh = ld.ArchetypeCrc == 0 ? null : Game.GameData.Items.Ships.Get(ld.ArchetypeCrc);
        PlayerShip = sh;

        Items = new List<NetCargo>(ld.Items.Count);

        if (sh != null)
            foreach (var cg in ld.Items)
                Items.Add(ResolveCargo(cg));
    }

    public bool IsVisited(uint hash)
    {
        if (!Visits.TryGetValue(hash, out var visit))
            return false;

        return (visit & VisitFlags.Hidden) != VisitFlags.Hidden &&
               (visit & VisitFlags.Visited) == VisitFlags.Visited;
    }

    bool CheckDisconnected()
    {
        if (connection.Connected || connection is GameNetClient { IsTransferReconnecting: true })
            return false;
        connection.Shutdown();
        returnToMenu();
        return true;
    }
    public void WaitStart()
    {
        if (CheckDisconnected())
            return;
        if (!started)
        {
            while (connection.PollPacket(out var packet))
            {
                HandlePacket(packet);

                if (packet is IClientPlayer_BaseEnterPacket || packet is IClientPlayer_SpawnPlayerPacket)
                    started = true;
            }
        }
    }

    private void RunSync(Action gp)
    {
        gameplayActions.Enqueue(gp);
    }

    public void EnqueueAction(Action a)
    {
        uiActions.Enqueue(a);
    }


    private void UpdatePackets()
    {
        while (connection.PollPacket(out var packet))
            HandlePacket(packet);
    }


    public void SetDebug(bool on)
    {
        if (connection is EmbeddedServer es)
            es.Server.SendDebugInfo = on;
    }

    public string? GetSelectedDebugInfo()
    {
        if (connection is EmbeddedServer es)
            return es.Server.DebugInfo;

        return null;
    }

    public bool TryGetFormationLine(int netId, out Vector3 shipPosition, out Vector3 targetPosition)
    {
        shipPosition = default;
        targetPosition = default;
        if (connection is not EmbeddedServer es || es.Server.LocalPlayer?.Space?.World is not { } serverWorld)
            return false;
        var ship = serverWorld.GameWorld.GetObject(new ObjNetId(netId));
        if (ship?.Formation == null || !ship.Formation.Contains(ship))
            return false;
        shipPosition = ship.PhysicsComponent?.Body?.Position ?? ship.Transform.Position;
        targetPosition = ship.Formation.GetShipPosition(ship);
        return true;
    }

    public MissionRuntime.TriggerInfo[]? GetTriggerInfo()
    {
        if (connection is EmbeddedServer es)
            return es.Server.LocalPlayer?.MissionRuntime?.ActiveTriggersInfo;

        return null;
    }

    public void HandlePacket(IPacket pkt)
    {
        if (ResponseHandler.HandlePacket(pkt))
            return;

        var hcp = GeneratedProtocol.HandleIClientPlayer(pkt, this, connection);
        hcp.Wait();

        if (hcp.Result)
            return;

        if (pkt is not SPUpdatePacket && pkt is not PackedUpdatePacket)
            FLLog.Debug("Client", "Got packet of type " + pkt.GetType());

        switch (pkt)
        {
            case SPUpdatePacket:
            case PackedUpdatePacket:
                if (processUpdatePackets)
                    updatePackets.Enqueue(pkt);

                break;
            default:
                if (ExtraPackets != null)
                    ExtraPackets(pkt);
                else
                    FLLog.Error("Network", "Unknown packet type " + pkt.GetType());

                break;
        }
    }


    public void Launch()
    {
        RpcServer.Launch();
    }

    private void AppendBlue(string text)
    {
        Chats.Append(null, BinaryChatMessage.PlainText(text), Color4.CornflowerBlue, "Arial");
    }

    public void OnChat(ChatCategory category, string str)
    {
        if (string.IsNullOrWhiteSpace(str)) return;
        if (str.TrimEnd() == "/ping")
        {
            if (connection is GameNetClient nc)
            {
                var stats = $"Ping: {nc.Ping}, Loss {nc.LossPercent}%";
                AppendBlue(stats);
                AppendBlue(
                    $"Sent: {DebugDrawing.SizeSuffix(nc.BytesSent)}, Received: {DebugDrawing.SizeSuffix(nc.BytesReceived)}");
            }
            else
            {
                AppendBlue("Offline");
            }
        }
        else if (str.TrimEnd() == "/debug")
        {
            Game.Debug.Enabled = !Game.Debug.Enabled;
        }
        else if (str.TrimEnd() == "/pos")
        {
            ((IClientPlayer)this).OnConsoleMessage(spaceGameplay != null
                ? spaceGameplay.player.Transform.Position.ToString()
                : "null");
        }
        else if (str.TrimEnd() == "/version")
        {
            AppendBlue($"Client Version: {Platform.GetInformationalVersion<CGameSession>()}");
        }
        else if (category is ChatCategory.World or ChatCategory.Region or ChatCategory.Guild or
                 ChatCategory.Alliance or ChatCategory.Party or ChatCategory.Whisper)
        {
            if (connection is GameNetClient clusterClient)
                SendGatewayChat(clusterClient, category, str);
            else
                QueueGatewayChatNotice("MMORPG-Kanäle sind nur im Nexus-Multiplayer verfügbar.");
        }
        else
        {
            BinaryChatMessage msg;

            if (str[0] == '/')
                msg = BinaryChatMessage.PlainText(str);
            else
                msg = BinaryChatMessage.ParseBbCode(str);

            RpcServer.ChatMessage(category, msg);
        }
    }


    public void QuitToMenu()
    {
        StopGatewayChat();
        connection.Shutdown();
        Game.ChangeState(new LuaMenu(Game));
    }

    public void OnExit()
    {
        StopGatewayChat();
        connection.Shutdown();
    }


    public class Popup
    {
        public int Contents;
        public required string ID;
        public int Title;
    }
}
