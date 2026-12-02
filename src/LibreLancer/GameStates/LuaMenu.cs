// MIT License - Copyright (c) Callum McGing
// This file is subject to the terms and conditions defined in
// LICENSE, which is part of this source code package

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using LancerNexus.Protocol;
using LibreLancer.Client;
using LibreLancer.Data.GameData;
using LibreLancer.ImUI.NodeEditor;
using LibreLancer.Input;
using LibreLancer.Interface;
using LibreLancer.Net;
using LibreLancer.Net.Protocol;
using LibreLancer.Resources;
using LibreLancer.Thn;
using WattleScript.Interpreter;
using DisconnectReason = LibreLancer.Net.DisconnectReason;

namespace LibreLancer
{
    public class LuaMenu : GameState
    {
        private UiContext ui;
        private readonly Cursor cur;
        private Cutscene? scene;
        private MenuAPI api;
        private KeyCaptureContext keyCapture = null!;

        private IntroScene intro;

        public LuaMenu(FreelancerGame g) : base(g)
        {
            api = new MenuAPI(this);
            ui = Game.Ui;
            ui.GameApi = api;
            ui.TextScale = 0.5f;
            ui.Visible = true;
            ui.OpenScene("mainmenu", 0.4);
            g.GameData.PopulateCursors();
            g.CursorKind = CursorKind.None;
            intro = g.GameData.GetIntroScene();
            TryRunScript(intro.Scripts);
            FLLog.Info("Thn", "Playing " + intro.ThnName);
            cur = g.ResourceManager.GetCursor("arrow")!;
            GC.Collect(); // crap
            g.Sound.PlayMusic(intro.Music!, 0);
            g.Keyboard.KeyDown += UiKeyDown;
            g.Keyboard.TextInput += UiTextInput;
#if DEBUG
            g.Keyboard.KeyDown += Keyboard_KeyDown;
#endif
            g.Keyboard.KeyUp += Keyboard_OnKeyUp;
            g.Mouse.MouseUp += Mouse_MouseUp;
            Game.Saves.Selected = -1;

            if (g.LoadTimer != null)
            {
                g.LoadTimer.Stop();
                FLLog.Info("Game", $"Initial load took {g.LoadTimer.Elapsed.TotalSeconds} seconds");
                g.LoadTimer = null;
            }

            // Set low latency GC mode only once everything has been loaded in
            GCSettings.LatencyMode = GCLatencyMode.SustainedLowLatency;
            FadeIn(0.1, 0.3);
            if (!string.IsNullOrWhiteSpace(g.Config.ClusterGatewayUrl))
                ui.OpenScene("serverlist");
            else if (g.StartNewGameOnLaunch)
                api.NewGame();
            else if (g.LoadSaveOnLaunch is { } savePath)
                api.LoadSavePath(savePath);
        }

        private void TryRunScript(List<ResolvedThn> thnScripts)
        {
            var intro = new List<ThnScript>();
            scene = new Cutscene(new ThnScriptContext(null), Game.GameData, Game.ResourceManager, Game.Sound,
                Game.RenderContext.CurrentViewport, Game);

            foreach (var s in thnScripts)
            {
#if !DEBUG
                try
                {
                    intro.Add(s.LoadScript());
                }
                catch (Exception e)
                {
                    FLLog.Error("Thn", $"Error loading script {s.SourcePath}: {e.Message}\n{e.StackTrace}");
                    scene = null;
                    return;
                }
#else
                intro.Add(s.LoadScript());
#endif
            }

            scene.BeginScene(intro);
        }

        public override void OnSettingsChanged()
        {
            scene?.Renderer?.Settings = Game.Config.Settings;
        }

        private void Mouse_MouseUp(MouseEventArgs e)
        {
            if (e.Buttons != MouseButtons.Left && KeyCaptureContext.Capturing(keyCapture))
            {
                keyCapture.Set(UserInput.FromMouse(e.Buttons));
            }
        }

        private void Keyboard_OnKeyUp(KeyEventArgs e)
        {
            if (!KeyCaptureContext.Capturing(keyCapture))
            {
                return;
            }

            if (e.Key == Keys.Escape || e.Key == Keys.F1)
            {
                keyCapture.Cancel();
            }
            else if (IsModifierKey(e.Key))
            {
                keyCapture.Set(UserInput.FromKey(e.Modifiers, e.Key));
            }
        }

        private void UiTextInput(string text)
        {
            if (!KeyCaptureContext.Capturing(keyCapture))
                ui.OnTextEntry(text);
        }

        private void UiKeyDown(KeyEventArgs e)
        {
            if (KeyCaptureContext.Capturing(keyCapture))
            {
                if (e.Key == Keys.Escape || e.Key == Keys.F1)
                    keyCapture.Cancel();
                else if (!IsModifierKey(e.Key))
                    keyCapture.Set(UserInput.FromKey(e.Modifiers, e.Key));
                return;
            }

            if (e.Key == Keys.Escape)
            {
                ui.OnEscapePressed();
            }

            ui.OnKeyDown(e.Key, (e.Modifiers & KeyModifiers.Control) != 0);
        }

        private static bool IsModifierKey(Keys key) => key is
            Keys.LeftShift or Keys.RightShift or
            Keys.LeftControl or Keys.RightControl or
            Keys.LeftAlt or Keys.RightAlt;

        [WattleScriptUserData]
        public class ServerList : ITableData
        {
            public List<LocalServerInfo> Servers = [];
            public int Count => Servers.Count;
            public int Selected { get; set; } = -1;

            public string? GetContentString(int row, string column)
            {
                if (row < 0 || row > Count || string.IsNullOrEmpty(column)) return null;

                switch (column.ToLowerInvariant())
                {
                    case "name":
                        return Servers[row].Name;
                    case "ip":
                        var addr = Servers[row].EndPoint.Address;
                        if (addr.IsIPv4MappedToIPv6)
                            return addr.MapToIPv4().ToString();
                        return addr.ToString();
                    case "visit":
                        return "NO";
                    case "ping":
                        return Servers[row].Ping.ToString();
                    case "players":
                        return $"{Servers[row].CurrentPlayers}/{Servers[row].MaxPlayers}";
                    case "version":
                        return Servers[row].DataVersion;
                    case "lan":
                        return "YES";
                    default:
                        return null;
                }
            }

            public string CurrentDescription()
            {
                if (Selected < 0 || Selected >= Count) return "";
                return Servers[Selected].Description;
            }

            public bool ValidSelection()
            {
                return (Selected >= 0 && Selected < Count);
            }

            public void Reset()
            {
                Selected = -1;
                Servers = [];
            }
        }

        [WattleScript.Interpreter.WattleScriptUserData]
        public class MenuAPI : UiApi
        {
            private LuaMenu state;

            public MenuAPI(LuaMenu m)
            {
                state = m;
            }

            public KeyMapTable GetKeyMap()
            {
                var table = new KeyMapTable(state.Game.InputMap, state.Game.GameData.Items.Ini.Infocards);
                table.OnCaptureInput += (k) => { state.keyCapture = k; };
                return table;
            }

            public GameSettings GetCurrentSettings() => state.Game.Config.Settings.MakeCopy();

            public void ApplySettings(GameSettings settings)
            {
                var disableSurfaceNormalMaps = state.Game.Config.Settings.SurfaceNormalMapsEnabled && !settings.SurfaceNormalMapsEnabled;
                var disableSurfacePbrMaps = state.Game.Config.Settings.SurfacePbrMapsEnabled && !settings.SurfacePbrMapsEnabled;
                var disableGeneratedTangents = state.Game.Config.Settings.SurfaceGeneratedTangentsEnabled && !settings.SurfaceGeneratedTangentsEnabled;
                state.Game.Config.Settings.Apply(settings);
                state.Game.ResourceManager.SurfaceNormalMapsEnabled = settings.SurfaceNormalMapsEnabled;
                state.Game.ResourceManager.SurfacePbrMapsEnabled = settings.SurfacePbrMapsEnabled;
                state.Game.ResourceManager.PbrEnvironmentMapsEnabled = settings.PbrEnvironmentMapsEnabled;
                state.Game.ResourceManager.LegacyEnvironmentMapsEnabled = settings.RenderLegacyEnvironmentMaps;
                state.Game.ResourceManager.PbrDiffuseIblEnabled = settings.PbrDiffuseIblEnabled;
                state.Game.ResourceManager.SurfaceGeneratedTangentsEnabled = settings.SurfaceGeneratedTangentsEnabled;
                if (disableSurfaceNormalMaps || disableGeneratedTangents) state.Game.ResourceManager.ClearGeneratedTangentResources();
                if (disableSurfaceNormalMaps || disableSurfacePbrMaps) state.Game.ResourceManager.SurfaceGpuTextures?.ClearUnused();
                state.Game.Config.Save();
            }

            public SaveGameFolder SaveGames() => state.Game.Saves;
            public bool GatewayEnabled() => !string.IsNullOrWhiteSpace(state.Game.Config.ClusterGatewayUrl);

            public bool HasDebugLoginCredentials()
            {
#if DEBUG
                return GatewayEnabled() && !string.IsNullOrWhiteSpace(state.Game.DebugLoginEmail) &&
                       !string.IsNullOrEmpty(state.Game.DebugLoginPassword);
#else
                return false;
#endif
            }

            public void LoginWithDebugCredentials()
            {
#if DEBUG
                if (HasDebugLoginCredentials())
                    Login(state.Game.DebugLoginEmail!, state.Game.DebugLoginPassword!);
#endif
            }

            public bool SelectDebugCharacter()
            {
#if DEBUG
                var requestedName = state.Game.DebugCharacterName;
                if (string.IsNullOrWhiteSpace(requestedName))
                    return false;
                var index = cselInfo.Characters.FindIndex(character =>
                    string.Equals(character.Name, requestedName, StringComparison.OrdinalIgnoreCase));
                if (index < 0)
                {
                    FLLog.Warning("Debug", $"Requested character '{requestedName}' was not found; opening character selection.");
                    state.Game.DebugCharacterName = null;
                    return false;
                }
                cselInfo.Selected = index;
                FLLog.Info("Debug", $"Automatically selecting requested character '{cselInfo.Characters[index].Name}'.");
                state.Game.DebugCharacterName = null;
                return true;
#else
                return false;
#endif
            }

            public void DeleteSelectedGame() => state.Game.Saves.TryDelete(state.Game.Saves.Selected);

            public void LoadSelectedGame()
            {
                if (GatewayEnabled()) return;
                var savePath = state.Game.Saves.SelectedFile;
                if (savePath is not null)
                    LoadSavePath(savePath);
            }

            public void LoadSavePath(string savePath)
            {
                if (GatewayEnabled()) return;
                state.FadeOut(0.2, () =>
                {
                    var embeddedServer = new EmbeddedServer(state.Game.GameData, state.Game.ResourceManager,
                        state.Game.GetSaveFolder(), state.Game.StartInvulnerableOnLaunch);
                    var session = new CGameSession(state.Game, embeddedServer);
                    embeddedServer.StartFromSave(savePath, SDLIOStream.ReadAllBytes(savePath));
                    state.Game.ChangeState(new NetWaitState(session, state.Game));
                });
            }

            public override void NewGame()
            {
                if (GatewayEnabled()) return;
                state.FadeOut(0.2, () =>
                {
                    var embeddedServer = new EmbeddedServer(state.Game.GameData, state.Game.ResourceManager,
                        state.Game.GetSaveFolder(), state.Game.StartInvulnerableOnLaunch);
                    var session = new CGameSession(state.Game, embeddedServer);
                    var newPlayerPath = state.Game.GameData.Items.Ini.Freelancer.NewPlayerPath;
                    embeddedServer.StartFromSave(newPlayerPath,
                        state.Game.GameData.VFS.ReadAllBytes(newPlayerPath));
                    state.Game.ChangeState(new NetWaitState(session, state.Game));
                });
            }

            private UiNewCharacter[] newCharacters = null!;

            public UiNewCharacter[] GetNewCharacters() => newCharacters;

            private void ResolveNicknames(SelectableCharacter c)
            {
                var ship = state.Game.GameData.Items.Ships.Get(c.Ship);
                c.Ship = ship == null
                    ? c.Ship ?? ""
                    : state.Game.GameData.GetString(ship.IdsName);
                var system = state.Game.GameData.Items.Systems.Get(c.Location);
                c.Location = system == null
                    ? c.Location ?? ""
                    : state.Game.GameData.GetString(system.IdsName);
            }

            internal void _Update()
            {
                if (netClient == null)
                {
                    return;
                }

                while (netClient.PollPacket(out var pkt))
                {
                    switch (pkt)
                    {
                        case OpenCharacterListPacket oclist:
                            FLLog.Info("Net", "Opening Character List");
                            this.cselInfo = oclist.Info;
                            foreach (var sc in oclist.Info.Characters)
                                ResolveNicknames(sc);
                            state.ui.Event("CharacterList");
                            break;
                        case AddCharacterPacket ac:
                            ResolveNicknames(ac.Character);
                            cselInfo.Characters.Add(ac.Character);
                            break;
                        case NewCharacterDBPacket ncdb:
                        {
                            newCharacters = new UiNewCharacter[ncdb.Factions.Count];

                            for (int i = 0; i < ncdb.Factions.Count; i++)
                            {
                                var package = ncdb.Packages.FirstOrDefault(x =>
                                    x.Nickname.Equals(ncdb.Factions[i].Package, StringComparison.OrdinalIgnoreCase));
                                var ship = package == null ? null : state.Game.GameData.Items.Ships.Get(package.Ship);
                                if (package == null || ship == null || ship.ModelFile == null)
                                {
                                    FLLog.Warning("Menu",
                                        $"New character faction '{ncdb.Factions[i].Nickname}' has no resolvable package/ship; using fallback entry");
                                    newCharacters[i] = new UiNewCharacter()
                                    {
                                        Money = 0,
                                        StridDesc = 0,
                                        StridName = 0,
                                        ShipName = "",
                                        ShipModel = "",
                                        Location = ""
                                    };
                                    continue;
                                }

                                ship.ModelFile.LoadFile(state.Game.ResourceManager);
                                var factionBase = state.Game.GameData.Items.Bases.Get(ncdb.Factions[i].Base);
                                if (factionBase == null)
                                {
                                    FLLog.Warning("Menu",
                                        $"New character faction '{ncdb.Factions[i].Nickname}' references unknown base '{ncdb.Factions[i].Base}'");
                                }
                                var loc = factionBase == null
                                    ? ""
                                    : state.Game.GameData.GetString(factionBase.IdsName);
                                newCharacters[i] = new UiNewCharacter()
                                {
                                    Money = package.Money,
                                    StridDesc = package.StridDesc,
                                    StridName = package.StridName,
                                    ShipName = state.Game.GameData.GetString(ship.IdsName),
                                    ShipModel = ship.ModelFile!.ModelFile!,
                                    Location = loc
                                };
                            }

                            state.ui.Event("OpenNewCharacter");
                            break;
                        }
                        default:
                            netSession.HandlePacket(pkt);
                            break;
                    }

                }
            }

            private GameNetClient? netClient;
            private CancellationTokenSource? gatewayLoginCancellation;
            private CGameSession netSession = null!;
            private ServerList serverList = new();
            private CharacterSelectInfo cselInfo = new();
            private NexusGatewayLoginResult? pendingGatewayLogin;
            private string? pendingGatewayCharacterName;

            public bool GatewayCharacterSelection() => pendingGatewayLogin is not null;

            public bool CanLoadSelectedCharacter() => pendingGatewayLogin is not null &&
                cselInfo.ValidSelection();

            public CharacterSelectInfo CharacterList() => cselInfo;
            public ServerList ServerList() => serverList;

            public void StartNetworking()
            {
                StopNetworking();
                pendingGatewayLogin = null;
                pendingGatewayCharacterName = null;
                cselInfo = new CharacterSelectInfo();
                netClient = new GameNetClient(state.Game);
                netSession = new CGameSession(state.Game, netClient);
                netClient.UUID = state.Game.Config.UUID;
                netClient.ServerFound += info => serverList.Servers.Add(info);
                netClient.Disconnected += NetClientOnDisconnected;
                netClient.AuthenticationRequired += NetClientOnAuthenticationRequired;
                netClient.Start();
                if (!GatewayEnabled())
                    RefreshServers();
            }

            private void NetClientOnAuthenticationRequired(bool retry)
            {
                if (retry) state.ui.Event("IncorrectPassword");
                else state.ui.Event("Login");
            }

            public void Login(string username, string password)
            {
                if (!GatewayEnabled())
                    netClient?.Login(username, password);
                else
                    _ = LoginToGatewayAsync(username, password);
            }

            private async Task LoginToGatewayAsync(string email, string password)
            {
                gatewayLoginCancellation?.Cancel();
                gatewayLoginCancellation?.Dispose();
                gatewayLoginCancellation = new CancellationTokenSource();
                var cancellation = gatewayLoginCancellation.Token;
                var client = netClient;
                if (client is null)
                    return;
                try
                {
                    using var gateway = new NexusGatewayLogin(
                        new Uri(state.Game.Config.ClusterGatewayUrl, UriKind.Absolute));
                    var login = await gateway.LoginAsync(email, password, cancellation);
                    if (!login.LoggedIn)
                    {
                        state.Game.QueueUIThread(() =>
                        {
                            if (netClient == client && !cancellation.IsCancellationRequested)
                                state.ui.Event("UpdateRequired", login.VersionDecision.MessageKey);
                        });
                        return;
                    }

                    ClientSession.Record(
                        new Uri(state.Game.Config.ClusterGatewayUrl, UriKind.Absolute),
                        login.AccessToken!);

                    var roster = await gateway.ListCharactersAsync(login.AccessToken!, login.AccountId!.Value,
                        login.SessionId!.Value, cancellation);
                    CharacterRosterEntryV1? selected = null;
                    string? requestedName = null;
#if DEBUG
                    requestedName = state.Game.DebugCharacterName;
#endif
                    if (!string.IsNullOrWhiteSpace(requestedName))
                    {
                        var matches = roster.Where(character => string.Equals(character.DisplayName,
                            requestedName, StringComparison.OrdinalIgnoreCase)).ToArray();
                        if (matches.Length == 1)
                            selected = matches[0];
                        else
                            FLLog.Warning("Debug", $"Requested Gateway character '{requestedName}' was not uniquely found; opening character selection.");
                    }
                    if (selected is null && roster.Length == 1 &&
                        string.IsNullOrWhiteSpace(requestedName))
                        selected = roster[0];

                    if (selected is null && roster.Length > 0)
                    {
                        var selection = new CharacterSelectInfo();
                        foreach (var character in roster)
                        {
                            selection.Characters.Add(new SelectableCharacter
                            {
                                Id = character.CharacterId,
                                Name = character.DisplayName,
                                Rank = -1,
                                Funds = -1,
                                Location = character.SystemId ?? "Unknown"
                            });
                        }
                        state.Game.QueueUIThread(() =>
                        {
                            if (netClient != client || cancellation.IsCancellationRequested)
                                return;
                            pendingGatewayLogin = login;
                            cselInfo = selection;
                            client.ClusterGatewayUrl = state.Game.Config.ClusterGatewayUrl;
                            client.ClusterAccessToken = login.AccessToken ?? "";
                            client.ClusterRefreshToken = login.RefreshToken ?? "";
                            client.ClusterSessionId = login.SessionId ?? Guid.Empty;
                            client.StartClusterSessionHeartbeat();
                            state.ui.Event("GatewayCharacterSelection");
                        });
                        return;
                    }

                    var result = selected is not null
                        ? await gateway.PlaceCharacterAsync(login, state.Game.Config.ClusterRegion,
                            selected.CharacterId, cancellation)
                        : await gateway.PlaceDefaultCharacterlessAsync(login,
                            state.Game.Config.ClusterTargetSystem, state.Game.Config.ClusterRegion, cancellation);
                    state.Game.QueueUIThread(() =>
                    {
                        if (netClient != client || cancellation.IsCancellationRequested)
                            return;
                        pendingGatewayCharacterName = selected?.DisplayName;
                        ConnectWithAssignment(client, result);
                    });
                }
                catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
                {
                }
                catch (UnauthorizedAccessException)
                {
                    state.Game.QueueUIThread(() =>
                    {
                        if (netClient == client)
                            state.ui.Event("IncorrectPassword");
                    });
                }
                catch (AccountAlreadyInSessionException error)
                {
                    FLLog.Error("Gateway", error.Message);
                    state.Game.QueueUIThread(() =>
                    {
                        if (netClient == client)
                            state.ui.Event("AccountInUse");
                    });
                }
                catch (ClientVersionMetadataException)
                {
                    state.Game.QueueUIThread(() =>
                    {
                        if (netClient == client)
                            state.ui.Event("RepairRequired");
                    });
                }
                catch (Exception exception) when (exception is HttpRequestException or
                    InvalidDataException or ArgumentException or FormatException)
                {
                    FLLog.Error("Gateway", exception.Message);
                    state.Game.QueueUIThread(() =>
                    {
                        if (netClient == client)
                            state.ui.Event("Disconnect", "ConnectionError");
                    });
                }
            }

            private void ConnectWithAssignment(GameNetClient client, NexusGatewayLoginResult result)
            {
                if (result.Assigned)
                {
                    client.ClusterGatewayUrl = state.Game.Config.ClusterGatewayUrl;
                    client.ClusterAccessToken = result.AccessToken ?? "";
                    client.ClusterRefreshToken = result.RefreshToken ?? "";
                    client.ClusterSessionId = result.SessionId ?? Guid.Empty;
                    client.ClusterAccountId = result.AccountId ?? Guid.Empty;
                    client.ClusterCharacterId = result.CharacterId ?? 0;
                    client.ClusterCharacterName = pendingGatewayCharacterName ?? "";
                    client.ClusterGuildAllianceManagementEnabled = result.GuildAllianceManagementEnabled;
                    client.ClusterMmorpgChatEnabled = result.MmorpgChatEnabled;
                    client.ClusterPartyManagementEnabled = result.PartyManagementEnabled;
                    client.ClusterInstanceId = result.InstanceId ?? "";
                    client.ClusterSystemId = result.SystemId ?? "";
                    client.ClusterEndpoint = result.GameEndpoint ?? "";
                    pendingGatewayLogin = null;
                    netSession.StartGatewayChat();
                    client.ConnectWithTicket(result.GameEndpoint!, result.JoinTicket!);
                }
                else
                    state.ui.Event("Disconnect", "AssignmentFailed");
            }

            public void RequestNewCharacter()
            {
                if (GatewayCharacterSelection()) return;
                netSession.RpcServer.RequestCharacterDB();
            }

            public void LoadCharacter()
            {
                if (pendingGatewayLogin is not null)
                {
                    if (!CanLoadSelectedCharacter())
                    {
                        state.ui.Event("GatewayCharacterUnavailable");
                        return;
                    }
                    _ = PlaceSelectedGatewayCharacterAsync(cselInfo.Characters[cselInfo.Selected]);
                    return;
                }
                netSession.RpcServer.SelectCharacter(cselInfo.Selected).ContinueWith(x => state.Game.QueueUIThread(() =>
                {
                    if (x.Result)
                    {
                        state.FadeOut(0.2, () =>
                        {
                            netClient!.Disconnected -= NetClientOnDisconnected;
                            netClient = null;
                            state.Game.ChangeState(new NetWaitState(netSession, state.Game));
                        });
                    }
                    else
                    {
                        state.ui.Event("SelectCharFailure");
                    }
                }));

            }

            private async Task PlaceSelectedGatewayCharacterAsync(SelectableCharacter character)
            {
                var login = pendingGatewayLogin;
                var client = netClient;
                var cancellation = gatewayLoginCancellation?.Token ?? CancellationToken.None;
                if (login is null || client is null)
                    return;
                try
                {
                    using var gateway = new NexusGatewayLogin(
                        new Uri(state.Game.Config.ClusterGatewayUrl, UriKind.Absolute));
                    var result = await gateway.PlaceCharacterAsync(login, state.Game.Config.ClusterRegion,
                        character.Id, cancellation);
                    state.Game.QueueUIThread(() =>
                    {
                        if (netClient != client || cancellation.IsCancellationRequested)
                            return;
                        pendingGatewayCharacterName = character.Name;
                        ConnectWithAssignment(client, result);
                    });
                }
                catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
                {
                }
                catch (Exception exception) when (exception is HttpRequestException or
                    UnauthorizedAccessException or InvalidDataException or ArgumentException or FormatException)
                {
                    FLLog.Error("Gateway", exception.Message);
                    state.Game.QueueUIThread(() =>
                    {
                        if (netClient == client)
                            state.ui.Event("GatewayCharacterUnavailable");
                    });
                }
            }

            public bool SelectCharacterToLoad()
            {
                var requestedName = pendingGatewayCharacterName;
#if DEBUG
                requestedName ??= state.Game.DebugCharacterName;
#endif
                if (string.IsNullOrWhiteSpace(requestedName))
                    return false;
                var index = cselInfo.Characters.FindIndex(character =>
                    string.Equals(character.Name, requestedName, StringComparison.OrdinalIgnoreCase));
                if (index < 0)
                {
                    FLLog.Warning("Gateway", $"Assigned character '{requestedName}' was not present in the game-server roster; showing the server roster for manual selection.");
#if DEBUG
                    state.Game.DebugCharacterName = null;
#endif
                    return false;
                }
                cselInfo.Selected = index;
                FLLog.Info("Gateway", $"Automatically selecting assigned character '{cselInfo.Characters[index].Name}'.");
                pendingGatewayCharacterName = null;
#if DEBUG
                state.Game.DebugCharacterName = null;
#endif
                return true;
            }

            private int delIndex = -1;

            public void DeleteCharacter()
            {
                if (GatewayCharacterSelection()) return;
                delIndex = cselInfo.Selected;
                netSession.RpcServer.DeleteCharacter(cselInfo.Selected).ContinueWith((t) =>
                {
                    if (t.Result)
                    {
                        state.Game.QueueUIThread(() =>
                        {
                            cselInfo.Characters.RemoveAt(delIndex);
                            delIndex = -1;
                        });
                    }
                });
            }

            private void NetClientOnDisconnected(DisconnectReason reason)
            {
                netClient?.Shutdown();
                netClient = null;
                pendingGatewayLogin = null;
                state.ui.Event("Disconnect", reason.ToString());
            }

            public void RefreshServers()
            {
                if (GatewayEnabled()) return;
                serverList.Reset();
                netClient!.DiscoverLocalPeers();
            }

            public void ConnectSelection()
            {
                if (GatewayEnabled()) return;
                if (serverList.Selected != -1)
                {
                    netClient!.Connect(serverList.Servers[serverList.Selected].EndPoint);
                }
            }

            public void ConnectAddress(string address)
            {
                if (!GatewayEnabled())
                    netClient!.Connect(address);
            }

            public void ExitForUpdate()
            {
                Environment.ExitCode = 42;
                state.FadeOut(0.2, () => state.Game.Exit());
            }

            public void ExitForRepair()
            {
                Environment.ExitCode = 43;
                state.FadeOut(0.2, () => state.Game.Exit());
            }

            public void NewCharacter(string name, int index, Closure onError)
            {
                FLLog.Info("Net", $"Requesting new char: `{name}`");
                netSession.RpcServer.CreateNewCharacter(name, index).ContinueWith((task) =>
                {
                    if (!task.Result) state.Game.QueueUIThread(() => onError.Call());
                });
            }

            public void StopNetworking()
            {
                gatewayLoginCancellation?.Cancel();
                gatewayLoginCancellation?.Dispose();
                gatewayLoginCancellation = null;
                netClient?.Shutdown();
                netClient = null;
            }

            public override void Exit() => state.FadeOut(0.2, () => state.Game.Exit());
        }

        public override void Draw(double delta)
        {
            scene?.Draw(delta, Game.Width, Game.Height);
            ui.RenderWidget(delta);
            DoFade(delta);
            var dlist = Game.RenderContext.Renderer2D.CreateDrawList();
            cur.Draw(dlist, Game.Mouse, Game.TotalTime);
            dlist.Render();
        }

        private int uframe = 0;
        private bool newUI = false;
        public override void Update(double delta)
        {
            ui.Update(Game, delta);
            Game.TextInputEnabled = ui.KeyboardGrabbed;
            scene?.UpdateViewport(Game.RenderContext.CurrentViewport, (float) Game.Width / Game.Height);
            scene?.Update(delta);
            api._Update();
        }
#if DEBUG
        void LoadSpecific(int index)
        {
            intro = Game.GameData.GetIntroSceneSpecific(index);
            scene?.Dispose();
            TryRunScript(intro.Scripts);
            scene?.Update(1 / 60.0); // Do all the setup events - smoother entrance
            Game.Sound.PlayMusic(intro.Music, 0);
        }

        void Keyboard_KeyDown(KeyEventArgs e)
        {
            if ((e.Modifiers & KeyModifiers.LeftControl) == KeyModifiers.LeftControl)
            {
                switch (e.Key)
                {
                    case Keys.D1:
                        LoadSpecific(0);
                        break;
                    case Keys.D2:
                        LoadSpecific(1);
                        break;
                    case Keys.D3:
                        LoadSpecific(2);
                        break;
                    case Keys.D:
                        var p = scene?.Renderer?.FxPool;
                        if (p != null)
                            p.DrawDebug = !p.DrawDebug;
                        break;
                }
            }
        }
#endif

        public override void Exiting()
        {
            api.StopNetworking(); // Disconnect
        }

        protected override void OnUnload()
        {
            scene?.Dispose();
            Game.Keyboard.KeyDown -= UiKeyDown;
            Game.Keyboard.TextInput -= UiTextInput;
#if DEBUG
            Game.Keyboard.KeyDown -= Keyboard_KeyDown;
#endif
            Game.Keyboard.KeyUp -= Keyboard_OnKeyUp;
            Game.Mouse.MouseUp -= Mouse_MouseUp;
        }
    }
}
