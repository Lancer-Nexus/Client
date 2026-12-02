# Lancer Nexus Client

## Private cluster administration chat

On cluster servers, `/admin help`, `/admin status`, `/admin instances` and `/admin instance <ID>` query the central Administration service through Gateway. Replies are private console messages; complete fragmented chat is intercepted before normal chat logging or broadcast. Rights come exclusively from current Administration SQL roles/scopes and the active Gateway session/character lease. Admission retains the Gateway session or committed transfer ID server-side. Standalone/local admin flags cannot grant access. One query per player may be outstanding; allow two seconds between requests. Engine changes are maintained in patches 1040/1041 and applied before builds.

The Lancer Nexus Client is the MMO-oriented client fork of [LibreLancer](https://github.com/Librelancer/Librelancer).

## Scope

- Provide the game client and its existing LibreLancer functionality.
- Add the Lancer Nexus login flow with e-mail and password.
- Connect players through the Gateway instead of exposing a direct server list in production.
- Display instance information and support controlled transfers between instances.
- Keep the upstream LibreLancer integration surface as small and reviewable as possible.

## Development

The client targets the current .NET version used by the upstream project. Cluster features must remain optional behind configuration or capability negotiation so that standalone development and upstream synchronization continue to work.

Client changes are maintained as patches in `patches/series`. After changing the patch stack, validate a fresh overlay with `python3 scripts/verify-lancer-nexus-overlay.py`; the LancerEdit Release build and NAP tests were verified against `origin/main` with patch 2122.

Proposed graphics and rendering work is tracked in the [renderer roadmap](docs/renderer-roadmap.md). The [graphics implementation plan](docs/graphics-implementation-plan.md) orders the NAP surface-map integration, renderer effects, and complete Vulkan backend work with explicit validation gates. It records current normal-map, PBR, SMAA and particle-blur support alongside planned post-processing and lighting work.

## Related repositories

- `Gateway` – authentication, session and routing entry point
- `Protocol` – shared wire contracts
- `Cluster` – shared client/server abstractions

See `AGENTS.md` for contribution and integration rules. Native Nexus adjustments are maintained in the patch series for `lancerdecode` and `blurgtext`; the build applies and verifies their pinned overlays before compiling. BlurgText disables FreeType SVG hooks only when the system FreeType API lacks them.

The Linux x64 shader toolchain uses DXC 1.8.2502 so it builds on glibc 2.35 hosts. Windows keeps its DXC 1.9.2602 pin. After changing a DXC pin, relocate the cached `obj/dxc.tar.gz` and the DXC binary/libraries under `bin/builddeps` before running `./build.sh ShaderDependencies` to fetch the configured version.

## Shared Protocol

The shared contracts are checked out in the `Protocol` submodule. Update it before MMO/client builds with:

```bash
git submodule update --init --remote --merge Protocol
```

CI checks out the committed `Protocol` submodule revision recursively so the build uses the version recorded by this repository. Standalone client builds remain possible when the cluster integration is disabled.

Lancer Nexus client changes are carried by the patch series in `patches/series`. The root build orchestrator applies it before building; direct `./build.sh` runs the same idempotent patch applier when the overlay is present. The applier rejects partial or conflicting patch states instead of forcing them.

The `LibreLancer` project references the shared `Protocol` submodule for its optional Gateway version exchange. Set `cluster_gateway_url` to a trusted HTTPS Gateway in `[Librelancer]` to enter the Gateway login screen at startup; `cluster_target_system` (default `li01`) and `cluster_region` (default `eu`) control the first placement request. An empty Gateway URL keeps the standalone menu and server discovery.

The Lancer Nexus collector stages Linux client builds with the `lancer` apphost and its dependencies at the client root, with Freelancer `DATA` contents under `data/`. Its generated root `librelancer.ini` points to that directory. The package keeps only the resource DLLs, `content.dll`, and the two `.fl` start files used by LibreLancer; the original Freelancer and server executables are not required. LibreLancer still accepts the conventional `EXE/` and `DLLS/BIN/` paths for existing installations.

`BuildLL` packages Linux and Windows engine and SDK releases as one-root-directory `tar.zst` archives. The packager preserves Unix modes and fails if a release tree contains symbolic links, which are not accepted by the updater's safe extractor.

`NexusGatewayLogin` reads `client-version.json` from the running client release directory, POSTs `ClientVersionHello` before credentials, then requests placement with the authenticated session. The client connects to the assigned endpoint with the Gateway JoinTicket. A required update displays a prompt and exits with code 42 after acknowledgement. Missing or damaged local version metadata requests repair with exit code 43. The Updater validates signed NAP data packages, including their structure and content hashes, stages them with the client into one release and atomically activates the combined snapshot. The Client acknowledges startup after game data and its first UI state load; the Updater can restore the previous healthy release if that signal times out. On 2026-10-09, the Linux game reached its first UI state with the full game-data container mounted and loose `DATA` absent. Windows game runtime and live rollback behavior remain unverified.

NAP V1 provides the `Nexus.Assets` reader/writer and `nexus-pack` CLI for `pack`, `inspect`, `verify`, overlay `diff` and `compact`. The Client and LLServer mount packages listed in the local `packages/active.json` snapshot after validating each package's path, size and SHA-256. The Updater stages required and selected signed `.nap` packages plus their dependency/override closure beside the client release and activates the combined snapshot. Download CI exercises a signed client `tar.zst` and NAP package from the DownloadServer through Updater hash and structure verification into one activated release. LancerEdit has Data-menu actions to pack a selected folder as NAP, unpack a verified NAP, and export an edited active snapshot. A synthetic Editor-path test verifies that packing a selected `DATA` folder and unpacking it preserves the complete relative file tree and bytes; 28/28 NAP asset tests pass. On 2026-10-09, a Linux LancerEdit GUI roundtrip packed a synthetic folder through the native dialogs, unpacked the resulting NAP through the Data menu, and reproduced all three paths and file contents byte-for-byte; CLI verification passed for all three entries. Windows LancerEdit behavior remains unverified. InterfaceEdit NAP mounting was removed during the upstream alignment in patch 2121; it currently uses loose game data. Its earlier mount/workspace GUI smoke applies to the pre-alignment overlay and must be repeated if that integration is restored. LancerEdit retains the NAP workspace, pack, unpack and export tools; see `docs/asset-packages/implementation-status.md`. The dedicated Ubuntu/Windows NAP test workflow is committed, but its manual dispatch was rejected because GitHub reports Actions disabled for this repository; Windows NAP execution therefore remains unverified. See `docs/asset-packages/implementation-status.md`; package only assets you have rights to distribute.

## Dedicated server runtime status

LLServer can optionally load trusted source-recompiled FLHookCompat managed plugins. This feature is disabled by default and requires an LLServer build with `-p:EnableFlHookCompat=true`, plus `FlHookCompatEnabled: true`, Gateway `LoginUrl`, and `InstanceId` in the clustered server profile. Provision the public-key-only `trust-root.json` and place each assigned plugin under `flhook-plugins/<plugin-id>/` with `manifest-envelope.json`, `plugin.dll`, and optional `configuration.json`. Set `FlHookCompatPluginIds` and `FlHookCompatApprovedCapabilities` explicitly. The current plugin capability is `server.events.subscribe`; events are authenticated local account/character lifecycle and local system changes. Plugins run in-process and must be trusted first-party code.

Optional Coordinator publishing is enabled with `FlHookCompatClusterEventsEnabled: true`; the server must be built with both `EnableClusterIntegration=true` and `EnableFlHookCompat=true`. Configure `CoordinatorQuicEndpoint`, `CoordinatorQuicServerName`, `ClusterAgentNodeId`, `CoordinatorQuicClientCertificate`, and `CoordinatorQuicCaCertificate`. The client certificate must be the Agent's mTLS identity (Client Authentication EKU and one DNS SAN matching `ClusterAgentNodeId`); its password is read from `LANCER_NEXUS_COORDINATOR_QUIC_CLIENT_CERT_PASSWORD`. Events enter a bounded worker queue before they are appended and fsynced to the durable JSONL outbox, then are retried over mTLS/QUIC until Coordinator returns a matching `Stored` or `Duplicate`. The acknowledged epoch/sequence cursor is written atomically to `FlHookCompatEventCursorFile`; the outbox defaults beside the server database and can be moved with `FlHookCompatEventOutboxFile`. The outbox preserves sequenced events across process restarts, fails closed on corrupt or missing pending history, and permits one LLServer process per outbox path. Runtime status sets `FlHookEventCaptureReady=false` and `IsReady=false` if the capture worker fails, its queue reaches 75% of capacity, or the queue overflows. Queue overflow is logged and fails capture closed; an abrupt process exit can lose events still waiting in memory. A maximum of 100,000 pending events and 256 MiB of journal data is enforced; operators must restore Coordinator connectivity before reaching either limit. Coordinator replay for downstream consumers and cluster command APIs remain open.

`LLServer` can optionally publish an atomic JSON runtime snapshot for the host Agent. Set `RuntimeStatusFile`, `InstanceId`, `SystemId`, `InstanceEndpoint`, and `MaxPlayers` in its server configuration. `MaxPlayers` controls the listener limit and must match the Agent's `Agent__Instance__MaxPlayers`. The snapshot reports the actual listener running state and connected peers; it contains no credentials. Optionally set `DrainFlagFile` to a host-local path; while that file exists, the snapshot reports `IsDraining=true`, and the Coordinator stops assigning new sessions while existing sessions remain connected. The host lifecycle controller can enter or leave drain by creating or removing the flag file. Leave these fields unset for standalone deployments. The Agent treats missing or stale snapshots as not ready; LLServer removes the snapshot on a clean stop.

Cluster LLServer instances use `NpcCoordinatorUrl` plus the environment variable `LANCER_NEXUS_COORDINATOR_API_KEY` for Coordinator-issued NPC identities. Keep the key out of `llserver.json`. A single background worker per hosted system keeps a block of 128 IDs buffered and asks for another block below 32. The game simulation only takes an ID from a local queue; when the pool is empty, the NPC remains pending and is inserted into the world after the Coordinator replies. Network delays therefore do not block the game loop. The Coordinator's MySQL NPC ownership migration must be applied before startup.

NPC runtime snapshot schema 4 preserves formation membership using stable NPC/character references, the leader, member offsets and the player's formation targets. The source rejects a formation that is not fully included in the transfer; the target resolves all members before activating the restored group.

Transferred population traders and escorts keep their simulation world alive without players and are not removed by player-distance culling. Existing routes continue in unobserved worlds; ambient repopulation still requires players. A pending population handoff retains its source world until send/commit or rollback finishes. Rollback re-adopts restored ships into trader traffic and excludes the failed gate for the next route. Runtime validation preserves finite formation catch-up throttle and world-space steering values exactly, including values above one.

LLServer runtime status advertises its private `NpcTransferEndpoint` separately
from its game endpoint. The Coordinator returns this endpoint for both initial
handoffs and recovery; senders preserve the advertised QUIC port. Configure
distinct NPC transfer ports for multiple LLServer processes on the same host.

Source freezes resolve NPCs by their Coordinator-issued IDs, including mission
groups. Population names have a per-world namespace so imported names cannot
collide with new encounter spawns. Debug LLServer's local console command
`npc-state [NPC UUID]` captures active IDs, ownership versions, positions and
formation leaders between simulation updates; it exposes no network endpoint.
`npc-load-world <system nickname>` loads an unloaded world through the normal
checkpoint-recovery path and prints `NPC_WORLD_READY` after restored state is
applied. Use it with `npc-state` for server-only restart diagnostics without a
game client.

Each NPC runtime payload also preserves transform and velocity, health, equipment and shield state, cargo, AI graph timers and random state, and autopilot targets through stable NPC/character/world references. Goto, dock and undock autopilots retain their active phase, including docking-ring and tradelane-entry progress. The source writes the captured snapshot durably on the simulation thread before removing the NPCs; the target restores the full group inert and exposes it only after Coordinator ownership commit.

The inbound NPC peer receiver is disabled when `NpcTransferPort` is `0`. To enable it, configure `NpcTransferListenAddress` with a private bind address, `NpcTransferPort`, `NpcTransferServerCertificate` (PFX with the instance DNS SAN), `NpcTransferClientCaCertificate` (PEM CA), and `NpcTransferStagingDirectory`. Set the PFX password through `LANCER_NEXUS_NPC_TRANSFER_CERT_PASSWORD`; do not store it in `llserver.json`. The receiver stages authenticated snapshots durably and reports `TargetAccepted` to the Coordinator. Mission snapshot schema 4 preserves active/completed triggers, trigger timers and flags, condition storage, per-label spawned/alive/destroyed objects, the deterministic random stream, current objective, save trigger, pending communication lines and generated random-mission parameters. The target reconstructs generated scripts from stable data nicknames and the captured parameters, then restores the active mission offer. Before capturing, the source drains queued mission world actions on the simulation thread; it captures before transfer exit/enter events, and the target replays those events after both character and NPC ownership are committed. The imported savegame initializes the target player mission, then the NPC group and player spawn together in one world-thread action. A write-through activation receipt prevents an already activated stage file from replaying after restart; recovery waits for the associated player to enter its world before activating NPCs. The source keeps a durable rollback snapshot until the handoff resolves. Unsupported NPC or condition states are rejected.

When `LoginUrl` points at the Gateway, the existing LLServer connection challenge verifies the client's short-lived `JoinTicket` through `POST /api/v1/game/verify-ticket`; legacy `/verifytoken` servers remain supported as a fallback. The ticket must be obtained from Gateway placement and is never logged or stored in client configuration.

The LLServer core exposes `GameServer.StageCharacterTransferSnapshotAsync`, `GameServer.ImportTransferSnapshotAndAcceptAsync`, and `GameServer.ResolveSourceTransferAsync`. The source freezes the connected character, uploads the `.fl` snapshot over HTTPS, and waits until Gateway durably stages it before the transfer becomes `SourceFrozen`. The authenticated target verifies its transfer ticket, records an idempotency receipt in its local SQLite database, imports the save and then asks Gateway to accept and commit. The source resolver checks Gateway's committed lease version before discarding the frozen player and announcing `SourceReleased`; aborted or expired transfers resume the source. LLServer polls pending source transfers automatically when `InstanceId` and `LANCER_NEXUS_GAME_INSTANCE_KEY` are configured. The local receipt and character replacement share one SQLite transaction; retries require the same ticket and snapshot. Both instances use their configured `InstanceId` and the per-instance bearer key in `LANCER_NEXUS_GAME_INSTANCE_KEY`; the key is never written to JSON or logs. The transfer ticket replay check occurs before the durable receipt is written, so a process crash in that narrow interval requires the transfer to be aborted and retried. Cross-system jump gates now reserve a target through Gateway, stage the frozen source snapshot with destination-system arrival data, reconnect with a transfer ticket, and invoke the target importer before automatically selecting the transferred character. The client changes remain patch-only in `patches/series`.

The transfer status lease version is populated at commit. Before commit, the target retains the source lease version from the Gateway-verified transfer ticket; Gateway checks that version against the authoritative MySQL lease during acceptance. Targets must not compare the source version with the unset pre-commit status version.

The active series contains six functional Client patches: Gateway and player transfers, NPC population lifecycle, server operations and permissions, client UI and rendering compatibility, build/test integration, and market-backed NPC trader routing and escorts. See `patches/README.md` for the group boundaries. The numbered patch history has been folded into these maintained patches; apply only entries in `patches/series`.

LLServer accepts `SystemIds` to host a Nexus system group with one database, player limit and endpoint. `SystemId` remains the primary fallback. Jumps within the set stay local; jumps outside use Gateway transfer. `BindAddress` can restrict the UDP listener to a private IPv4 interface, and cluster mode disables the legacy discovery listener. The eight-group baseline is generated by Scripts after collection.

For a deployable Cluster LLServer package, use `./build.sh --nexus-cluster-server LinuxDaily` from the Client checkout in the Lancer-Nexus workspace; this opts into `EnableClusterIntegration` and `EnableFlHookCompat` for LLServer publishing. The flag does not enable plugin execution.

Cluster permission revision synchronization is opt-in at build time with `-p:EnableClusterIntegration=true`. Cluster instances require the per-instance `LANCER_NEXUS_GAME_INSTANCE_KEY` and the internal Redis `LANCER_NEXUS_PERMISSION_REDIS_ENDPOINT=host:port`. LLServer reports `IsReady=false` until it has subscribed to Redis, loaded and activated the current Gateway SQL permission snapshot, and received its revision ACK. Redis carries invalidations only; a disconnected listener makes the instance unready. Standalone builds remain independent of Cluster.

Clustered character creation registers the exact display name and initial SaveGame with Gateway under the active account/session; a Gateway rejection rolls back the local compatibility row. LLServer loads the authoritative Gateway roster, reconstructs missing local cache rows only from validated Gateway snapshots, and deletes through Gateway's history-preserving tombstone before removing a local row. A legacy character without a Gateway snapshot is available only on instances that still have its local SQLite row; missing legacy state is omitted instead of replaced with a default pilot. After selection, LLServer acquires the fenced lease and loads the latest Gateway SaveGame snapshot. If no snapshot exists yet, it imports the matching local SQLite row once as revision 1. LLServer checkpoints the live SaveGame to Gateway every minute, persists explicit Freelancer saves, and writes a transferred SaveGame under the target lease fence after transfer commit. Gateway validates each read and write against the active instance, session, lease token and version. On normal disconnect, LLServer confirms the final Gateway snapshot before releasing the exact session, token and lease version; if persistence or release fails, the lease remains active until expiry. On graceful `StopServer`, LLServer rejects new logins, drains active login work, pauses world simulation, captures each active leased character on the simulation loop, and waits for the final Gateway snapshot write before stopping the loop. Characters already in transfer use the transfer snapshot protocol. A forced process kill cannot run the shutdown checkpoint; local SQLite remains a compatibility/bootstrap cache, not the cluster persistence authority.

## NPC retirement recovery infrastructure

Patch 1126 adds a durable background retirement outbox under the configured NPC
transfer staging directory's `retirements` subdirectory. Startup loads pending and
confirmed records before recovery; matching NPC fences block snapshot activation.
The GameServer API exposes separate persistence and Coordinator-response tasks.
Retirement requires Coordinator migration 003 and `npc_retirement_v1` support.
Death/docking hooks and survivor/MissionRuntime checkpoints remain pending; the
outbox alone does not establish complete NPC lifecycle recovery. See
[the verification scope](docs/npc-mission-transfer-verification.md).

## Verify the applied patch overlay

`python3 scripts/verify-lancer-nexus-overlay.py` reconstructs all files touched by
`patches/series` from each target repository's HEAD, applies the complete series
in temporary directories and compares the result with the local build overlay.
It accepts CRLF/LF differences and reports other drift without editing files.
The checker requires Python 3 and Git; it does not initialize or fetch submodules.

`./scripts/apply-lancer-nexus-patches.sh --record-current` now runs this checker
before writing fingerprints. Use normal patch application for a fresh checkout;
recording an incomplete overlay fails and preserves the previous marker. Checker
tests run with `python3 -m unittest discover -s scripts/tests`.

## Shader resource ownership

`Shader` and `ShaderBundle` implement `IDisposable`; creation, use and release
must occur on the owning render thread. RenderContext tracks every created
shader, so a forgotten bundle remains owned until `DisposeShaders()` releases
all remaining programs and uniform buffers. SDL2/SDL3 normal cleanup calls this
before native context shutdown, including when the application cleanup hook
throws. This method closes the shader scope; it does not dispose all other
render resources. See [the shader lifecycle validation](docs/shader-lifecycle.md).
Headless lifecycle tests also initialize the native text engine; make the native
libraries produced by the supported build available on the library search path.

## Runtime tangent geometry

The engine now references the existing `extern/SimpleMesh/SimpleMesh` project
for managed MikkTSpace. Initialize that submodule before building the client;
its assembly must be included with the runtime files. `VMeshTangentBuilder`
creates a separate per-draw FVF3/FVF4 buffer from NORMAL+TEX1/TEX2 data and
preserves source assets. Authored TEX3/TEX4 data remains untouched. Tangent
geometry is built asynchronously per VMesh draw and cached as a separate GPU
resource. The opt-in Surface normal-map setting supports authored FVF3/FVF4 and
generated tangents from VMesh NORMAL+TEX1/TEX2 layouts. See
[the tangent validation](docs/vmesh-tangents.md).

## Explicit Surface GPU uploads

`SurfaceGpuTextureCache` shares supplemental uploads by library file and node,
and enforces a 256 MiB logical residency budget per resource manager across
active and fence-retiring entries. `surface_normal_maps` is opt-in and currently
applies to authored FVF3/FVF4 and generated VMesh tangents from NORMAL+TEX1/TEX2;
each draw holds a GPU lease only for its execution. Tangentenvertex-Residencybudget, DFM-Tangenten and retail NAP visual validation
remain open.
[Upload and BC5 sampler validation](docs/surface-gpu-upload.md).

## GPU frame retirement

`RenderContext.RetireAfterFrame` batches release callbacks after the current
frame's last commands. OpenGL waits for a fence, or uses a synchronous fallback
without sync support. Normal shutdown drains pending releases before shaders
and native context shutdown. `SurfaceGpuTexture.RetireAfterFrame` marks its scope
unavailable immediately and delays physical Dispose; later Dispose cannot bypass
the fence. [Validation and limits](docs/gpu-frame-retirement.md).


### Events participant presence

Cluster LLServer instances can report registered event participants who are actively present. Set `EventsUrl` in `llserver.json` and provide `LANCER_NEXUS_EVENTS_INSTANCE_KEY` through the protected service environment. The key must match the Events service key registered for the same `InstanceId` and contain at least 32 UTF-8 bytes. The optional poller is disabled when `EventsUrl` is unset and requires a build with `EnableClusterIntegration=true`. It reads only assignments returned to its authenticated instance and reports `Present` only when the roster's account/character pair matches a live player with a current Gateway lease in the assigned system and no transfer or shutdown freeze. Withdrawals, disqualification and result export remain separate operator/event workflows. Configure a private HTTPS URL; loopback HTTP is allowed only for local development. Never put the Events key in `llserver.json` or logs.
