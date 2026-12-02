# Atmosphere and sun damage-zone parity — 2026-10-24

## Retail and upstream behavior

The retail `Freelancer.exe` inspected with REA is x86 PE SHA-256
`ea4cb797acb1a31a7841f67200fb022a056af4df7b2f7216f8ae6424cb6d1fe9`.
Retail `shading.dll` is SHA-256
`3c590a134b2f0bb4d6aecfbbca59dba58733017127705b25af535c2c7bfbc15d`.
REA decompiled `shading.dll` function `FUN_06eb2b40` at `0x06eb2b40`
(Evidence `ev_278a4d2bbde556bf58051a335177a4281128bcf291aaf84a16db50699a1e36c3`).
It observes the material render-state path binding a material constant block and
the atmosphere texture/sampler state. It does not identify the scalar `Fade`
field's exact constant offset or shader equation. The earlier property-table
and shader inventory findings are recorded in
[`atmosphere-fade-retail-20261017.md`](atmosphere-fade-retail-20261017.md).

The archived LibreLancer upstream issue [#190](https://github.com/Librelancer/Librelancer/issues/190)
defines the expected behavior as atmosphere/sun kill-zone detection, entry
warnings, and server-side damage/death. Its implementation commit
[`399d913`](https://github.com/Librelancer/Librelancer/commit/399d913) added
damage-zone health handling and a radiation HUD warning; the accompanying
issue comment explicitly left warning sounds unimplemented.

## Data and current client path

Retail IW02 data (SHA-256
`db4b8b77df87c167041211c906956cd19dd28b6814cf48a87a5cbeae979244ad`) defines
planet Atka with `atmosphere_range = 2100`, and `ZONE_Iw02_Sun_death` as a
sphere of radius 5,000 with damage 10,000. The corresponding NAP IW02 source
(SHA-256 `136707dec8616a76c0b4554a731584440ac2ec7088481d612da66d89455c6e59`)
contains the same atmosphere and sun-zone records.

The C# client already parses the zone damage value, sums damage at the current
position, and applies it to ships each server update. `DamageZone` bypasses
shields, so the stock sun zone damages hull and can destroy a ship. The local
`--invulnerable=on` launch option clamps hull health and must be off when
checking destruction. This establishes the configured code path, not a fresh
runtime observation.

`GameWorld.InAtmosphere` already checks the system object's `atmosphere_range`.
Before this change, the HUD distinguished damaging zones inside atmospheres
from radiation zones outside them, but the existing retail voice entries
`EnteringAtmosphere`, `EnteringSunCorona`, and `RadiationDamageDetected` were
not played on zone entry. The client now tracks the local environmental state
and plays the corresponding line once on entry. It initializes from the spawn
location without announcing a false entry and keeps the existing server damage
path authoritative.

## Remaining visual gap

The atmosphere material carries the retail `Fade` scalar, but the current
`Atmosphere.frag.hlsl` does not use it. REA has not established the original
shader equation, so this patch does not invent one. The exact near-planet visual
fade and any `burn_color`/`ambient_color` scene treatment still need a controlled
Retail-versus-Client comparison before changing the shader. A NAP-only Client
approach capture now confirms that the atmosphere shell is visible at a 4,000-
unit center distance; see [Atka approach capture](atmosphere-approach-capture-20261024.md).

## Follow-up REA trace and source audit (2026-10-24)

REA 12.1.4 inspected the retail flmaterials.dll (SHA-256
74c7a48539e65af324bb6f5d838a4272bd230d8e35bd206e5d62cae84a6bb62d). A
literal search for AtmosphereMaterial returned no defined string or procedure
match. Searching Fade found RectApp_ViewingAngleFade at VA 0x6256720 in
alchemy.dll (SHA-256
9afdfdd54f3550fe499646e81cbd02519fa9cd9003e22a009c4b0a7eed042e79), but
REA found no xrefs for that string. It cannot currently be tied to the
AtmosphereMaterial scalar or to planet approach behavior. Evidence IDs:
ev_f8caa88a27918707fd343da5c6da3ac74732a3cf0183fa46032c8efbfbbb87e0,
ev_f3db5c79a4b1d06aa2beb663dc40b4a92770bee52e46e6c8d0505dec6a9c038c, and
ev_72cc06093c3862094e1804654cf2dabd7d369edf2fa28cf2c3ae623634ddaec2.
These negative results are limited to Ghidra's defined strings, analyzed
procedures, and recovered references; they do not prove the behavior is absent
from Retail. The exported evidence is preserved in the [REA bundle](atmosphere-fade-rea-20261024.json).

The current C# damage path is concrete: ServerWorld.ApplyDamageZones samples
GameWorld.ZoneDamageAt each server tick, multiplies the zone's damage-per-second
value by elapsed time, and calls SHealthComponent.DamageZone. The latter
bypasses shields and routes hull damage through the common destruction path.
The local invulnerability option stops hull health at a 9% floor, so a destruction
comparison requires invulnerability off. This confirms the implementation path
from source, but not a live Retail/Client outcome.

The visible planet-shell atmosphere is a separate renderer path.
GameWorld.InAtmosphere only answers a gameplay/HUD spatial query using
atmosphere_range; it does not draw or fade the planet shell. AtmosphereMaterial
passes Fade to the fragment shader, but Atmosphere.frag.hlsl currently does
not read it. A controlled close-approach capture from both clients is still
needed to establish parity and map the Retail Fade behavior. The Client-only
capture linked above updates the visual baseline but cannot answer that comparison.

## Client-only close-approach baseline (2026-10-24)

A packaged NAP Client capture at 4,000 units from Atka's center shows a thin
blue-violet atmosphere rim around the visible planet limb. The save, screenshot,
manifest verification outputs, runtime log, and capture script are preserved in
`Data/NAP/QA/atmosphere-parity-20261024/`; its `README.md` records hashes and
setup. This confirms the current C# renderer draws a visible shell at this
approach distance, but does not establish Retail parity or the Fade equation.
A matching Retail capture and controlled movement through the shell remain open.

## Retail SpaceDust zone effects (2026-10-24)

REA analyzed Retail `Freelancer.exe` (SHA-256
`ea4cb797acb1a31a7841f67200fb022a056af4df7b2f7216f8ae6424cb6d1fe9`) and its
matching local `common.dll` (SHA-256
`e6c08a7cfdfc5cf8c5d00047cc0b5e361bcaf31cdd91fe89f384d5920dd8c483`). This is
separate from the planet-shell atmosphere shader path above.

Retail `FUN_0054beb0` in `Freelancer.exe` consumes the zone property bit
`0x200000`, obtains a SpaceDust effect name and maximum particle value from the
zone data, and sets the active effect parameter to `max_particles * 0.002 *
weight`. When the effect name changes, it retains the previous effect and
updates the previous/current pair with complementary weights. The decompiled
routine therefore supports overlapping effects during transitions. Its second
virtual zone call supplies the weight, but the exact geometry-to-weight rule
has not yet been recovered (Evidence `ev_ed9ea9efeff693b28094457f058b0dda407e45b42c359dca2f6c2421edc98b98`).
The associated transformer `FUN_0054c320` copies the current transform into an
effect object (Evidence `ev_a56c504902db9ca1039febd30c1c859490498f1829a345405d6b40f7aaff2071`).

### Dynamic zone lookup follow-up

A fresh Ghidra trace of `FUN_0054beb0` shows that Retail obtains the zone object
through an indirect vtable call at offset `0x30`, passing property mask
`0x200000`. It then calls offset `0x78` to retrieve the effect nickname and
particle maximum, and calls slot `0x00` with the current position to obtain
the weight used by the complementary current/previous effect scaling (Evidence
`ev_14ea0a9b9fd8ee21837417a13c746c140cb0e1876bbc1e406af979d71687da13`). Its
direct caller is `FUN_00554eb0`; the recovered source path identifies
`StarSys.cpp`, and that caller invokes the dust update with the active camera
context (its code also logs an error if no active camera is available) (Evidence
`ev_ec3760038c94990dfdf41d1821f87bf6cbb06e0fef454631f9b05c228e521520`,
`ev_7e829749a1f88535644b58e6ae2dbc6d24df511b6f1aff574923353182d18c61`).

In `common.dll`, `CSimple::update_zones` obtains a zone-like object by passing
the current position through a manager vtable call at `0x2c`, stores it at
`this+0xa4`, then calls that object's first virtual method with the same
position and stores the returned float at `this+0xa8`. `CShip::update` calls
this path (Evidence
`ev_4020b3ff0a60b700c17465863815763bc548dcc9cb71d015dc92c92689b2a16a`). This
is consistent with a position-dependent zone weight, but does not prove both
call sites receive the same implementation. `Universe::get_zone` overloads
resolve by ID or nickname, not by position (Evidence
`ev_02a664aaf08fe96fab3eca63b48cb052c69acce7927e113ac3192c92260f4862`,
`ev_44037ef126778c8d1bd635a24ddc05c2d62063876af39c7074e758a0d21f02ef`).
Ghidra did not recover an `IZone` data type or a named implementation for the
first virtual method. The `common.dll` PDB reference reports load state unknown;
no usable type was recovered. Exact weight computation and zone-priority
selection remain unresolved.

`common.dll`'s `IObjInspectImpl::get_zone_props` delegates to a zone-property
object and returns its flags; it does not calculate the SpaceDust weight
(Evidence `ev_1a0fe2a6e390bad807a7b6c5ddd398abddcd476c1bfb856cc7ee0276c5c644e`).
The companion Retail `CSolar::get_atmosphere_immersion` instead returns a
binary 1.0/0.0 result for whether a point lies inside the solar object's
configured `atmosphere_range`; it is used from `CShip::update` and is not a
continuous shell fade (Evidence `ev_6c7175b85b8676f84c0822f420821bc1e98a0b35947002e12faa7d500651a0f4`,
`ev_6a8dedb0c48581542f5c0e19bd3ba6074ea9ac4c291d9d907d3b570eafd081c`).

The C# client parses zone `Spacedust`, `SpacedustMaxParticles`, `EdgeFraction`,
and property flags. Patch 2559 adds a runtime consumer: it selects an in-zone
spacedust definition, creates a `ParticleEffectRenderer`, and applies Retail's
`max_particles * 0.002` parameter scale to current and previous zone effects.
A follow-up correction keeps the system-level effect running independently, as
Retail does after the zone-effect branch; the two effects can therefore be
active together. `GameWorld.InAtmosphere`
remains a separate binary containment query. Retail evidence establishes effect
scaling and the two-effect zone transition model, but not how the virtual weight
maps to the parsed `EdgeFraction` or whether highest `Sort` matches Retail's
`0x200000` property query. The system effect is a separate third path in Retail;
its interpolation between two system dust states uses the same global scalar
that gates zone dust, and is not yet reconstructed in C#.
The edge band and overlap selection are explicit approximations, not recovered
Retail logic. Full REA records are preserved in
[`retail-zone-spacedust-rea.json`](../../../../Data/NAP/QA/atmosphere-parity-20261024/retail-zone-spacedust-rea.json)
and summarized in the [QA README](../../../../Data/NAP/QA/atmosphere-parity-20261024/README.md).

`./build.sh BuildEngine` succeeded on 2026-10-24. A NAP-only LI01 runtime smoke
was launched from
`Data/NAP/QA/atmosphere-parity-20261024/spacedust-runtime-2559/` after verifying
its active manifest. At a save position 4,100 units from Li01_01's center, the
new build shows a dark cloud and bright motes around the ship. The frozen
application labelled 2554 shows a similar effect at the same position, so this
comparison does not isolate Patch 2559's contribution. The capture confirms
that the scene renders without a runtime failure, but whether the visible cloud
is the new zone effect or another existing effect remains unverified. Captures,
logs, manifest checks, adjusted saves, and hashes are recorded in the QA README.
The Retail transition and exact zone-weight mapping remain open.

### Retail zone-query follow-up

`common.dll`'s `CSimple::update_zones` obtains an `IZone`-like object for the
current object position through an interface call at vtable offset `0x2c`, then
calls that zone object's first virtual method with the position and stores its
float result. `CShip::update` calls this zone update. The separate SpaceDust
routine also obtains a zone weight and uses it for particle scaling. This is
consistent with the object-local spatial weight, but the exact pointer
relationship between the two routines is not resolved. The evidence does not
name the weight's backing field or equate it to `edge_fraction` (Evidence
`ev_34ee304fff08daa50ddbc81c9cddba6ea3e394b16887147db411471b82e3a923`).

The two named `Universe::get_zone` overloads found in `common.dll` look up a
zone by numeric ID or by system ID plus nickname. They are not the positional
lookup used by `CSimple::update_zones` (Evidence
`ev_02a664aaf08fe96fab3eca63b48cb052c69acce7927e113ac3192c92260f4862`,
`ev_44037ef126778c8d1bd635a24ddc05c2d62063876af39c7074e758a0d21f02ef`).
Ghidra has no exact `Universe::IZone` data type for this DLL, so its layout and
virtual target remain unresolved (Evidence
`ev_33517e7c833f05ebff3e84fc97d3f5e9356c148863a046b2604bf08f86bd9b7e`).
The position-to-zone query, virtual weight implementation, and overlapping-zone
selection still need to be mapped before implementing equivalent runtime
behavior. The new records are in
[`retail-zone-methods-rea.json`](../../../../Data/NAP/QA/atmosphere-parity-20261024/retail-zone-methods-rea.json)
and [`retail-zone-weight-rea.json`](../../../../Data/NAP/QA/atmosphere-parity-20261024/retail-zone-weight-rea.json).

### Retail dispatch boundary follow-up (2026-10-24)

Retail `FUN_005545a0` assigns `DAT_00679954` from
`Universe::get_system(system_id)`. Its `StarSys` update routine
`FUN_00554eb0` calls `FUN_0054beb0` with that active system and the camera from
`FUN_0040f130`. In `common.dll`, `CSimple::update_zones` separately calls the
system zone manager's position lookup at vtable offset `0x2c`, stores the
returned `IZone` pointer at `this + 0xa4`, then invokes its first virtual method
with the position and stores the returned float at `this + 0xa8`. A missing
zone stores zero. These traces establish the object/call boundary, but they do
not recover the concrete `ISystem` lookup implementation or the `IZone` weight
formula. Consequently the C# highest-`Sort` selection and `EdgeFraction` fade
remain approximations.

The 31-record Freelancer.exe bundle is
[`retail-spacedust-zone-dispatch-followup-rea.json`](../../../../Data/NAP/QA/atmosphere-parity-20261024/retail-spacedust-zone-dispatch-followup-rea.json)
(SHA-256 `d2ebee4cd03dac0fafd194c097f6f124230c1ee2831b902683226ea3fd59f693`);
the Ghidra snapshot hash is `afc43838559470139f86bc312270d18b6bd572871e34586f82a3fbca33936784`.
The supporting 19-record `common.dll` boundary bundle is
[`retail-common-zone-weight-boundary-rea.json`](../../../../Data/NAP/QA/atmosphere-parity-20261024/retail-common-zone-weight-boundary-rea.json)
(SHA-256 `5204e7287154e917e0e9c96b2fef26af392fb1b2e6abee002c38841c9beb5b2a`);
its Ghidra snapshot hash is `8d1a012bd8474c82dabedd8266255c450025e9a5bbe785b886b0c841f1aa5d88`.

### C# SpaceDust reconstruction (patch 2559)

The client attaches current and previous zone/system dust renderers to the
space-gameplay object, but updates their effect transform from the current
camera view matrix and queries the dust zone at the camera position. This
follows Retail's `StarSys` caller, which supplies the active camera to the
SpaceDust update. On effect-name changes, the previous and current particle
parameters are set to `previous_max * 0.002 * (1 - weight)` and
`current_max * 0.002 * weight`, following the Retail scaling and dual-effect
blend observed in `FUN_0054beb0`. The active dust zone is currently selected by
highest `Sort`; that tie/priority rule is a C# policy because Retail's
property-filtered positional selection method remains unresolved.

For sphere and ellipsoid zones, the C# weight fades linearly across the outer
`EdgeFraction` of normalized zone distance. This is an explicit reconstruction
assumption, not a verified copy of Retail's virtual weight function. Other
shapes currently use full weight. `./build.sh BuildEngine` succeeded on
2026-10-24. A NAP-only LI01 capture at 4,100 units from Li01_01 shows a dark
cloud and bright motes near the ship; the frozen application labelled 2554
shows a similar effect at the same position, so this does not isolate Patch
2559's contribution. No Retail screenshot is available for visual parity.

The fresh camera-follow capture, prelaunch verification, and runtime log are
preserved in `Data/NAP/QA/atmosphere-parity-20261024/spacedust-runtime-2559/`;
the QA README records SHA-256 hashes and NAP provenance.

### Independent system-dust path follow-up (2026-10-24)

A fresh decompilation of `FUN_0054beb0` confirms that when its global scalar is
`<= 0.75`, Retail releases the current and previous zone effects. Above that
threshold it queries the camera's zone context and crossfades the previous and
current zone effects using complementary spatial weights. After that branch, a
separate system-level effect is updated regardless of the zone threshold. Its
parameter blends two system dust maxima using the global scalar. The source of
that scalar and the two system states is not yet mapped to Client data or
configuration. Patch 2560 gives the C# zone and system effects independent
renderers, so zone dust no longer replaces system dust; the system renderer
currently uses the active system's configured maximum without Retail's
transition blend. This is a confirmed parity improvement with that remaining
limitation explicit.

The fresh REA bundle `retail-zone-weight-followup-rea.json` has SHA-256
`6b1e739fbf6291773417bfad53da6e5446d4323b135fab620898f41e4fd959e4` (5 records).
It includes Retail `FUN_0054beb0`, its `StarSys` caller, a zone procedure search,
and the global scalar's exact references.

A Patch 2560 Release `BuildEngine` NAP capture revalidated the concurrent
system/zone path at the LI01 near-surface save. The 1280x720 frame renders the
cloud and motes with no runtime failure. The active manifest passed immediately
before launch; package inputs remain the same NAP-only snapshot. This does not
provide controlled visual attribution or a Retail A/B. See the QA README for
artifact hashes and setup.

### Retail dust-detail control follow-up

The global scalar read by Retail SpaceDust is registered under the name
`space_dust_detail`. A registration block at `0x54c380` stores its name and a
callback at `0x54c3e0`; that callback writes its float argument directly to
`0x614080`. The scalar gates zone dust at `0.75` and blends system dust
separately. C# has no corresponding user setting yet. The default, UI label,
range, persistence path and owning settings screen remain unknown, so this
trace is not sufficient to choose a compatible default or range. The REA
bundles and instruction evidence are recorded in the QA README.

A further read of initialized Retail image bytes confirms `0x614080` starts at
IEEE-754 `1.0f`. This is consistent with the default zone-dust path being
enabled above `0.75`. The setting registration also exposes callbacks reading
`-0.6` and `0.6` from adjacent static fields, but the callback roles are not
resolved; those values are not claimed as the UI range. At default, the C#
renderer behavior matches the scalar's enabled state, but user-adjustable
`space_dust_detail` and its non-default system blend remain unimplemented. See
the updated QA README and 8-record REA bundle. The setting-range and non-default behavior questions remain open.

### Retail detail callbacks and Client setting implementation (2026-10-24)

A follow-up REA trace found that Retail callback table `0x60fcf0` references
three accessors: `0x54c3f0` and `0x54c400` both read `-0.6f` at `0x5e0950`,
while `0x54c410` reads `0.6f` at `0x5e0954`. Their UI roles are unresolved;
these values are not asserted to be slider bounds. Retail `common.dll`'s
`DataConfig::startup` loads world and archetype data and does not resolve this
renderer option. The owning UI and persistence mechanism remain unknown.

Patch 2563 adds a persisted Client `space_dust_detail` float with Retail's
observed startup value `1.0`, round-trip-safe INI serialization, copy/apply
support, and finite nonnegative validation. At runtime the zone effects are
released at or below Retail's observed `0.75` threshold. Above it, the C# zone
transition remains active. System dust is updated independently and scaled by
the setting clamped to `[0, 1]`, preserving default behavior. This is a
practical control approximation; Retail's system interpolation was not yet mapped
at this point in the investigation. The displayed label, accepted range and
settings UI placement remain unresolved.

The Retail callback and owner trace is in the 11-record REA bundle
`retail-space-dust-detail-setting-rea.json` (SHA-256
`d9b0487d73bb02fa0ebdfc0276d17979b1c004bcffeeb25e934b198117085f59`) and the
11-record snapshot `retail-space-dust-detail-setting-ghidra.json` (SHA-256
`20f2d4557d745148211da1e9d200769d5515b76061725deb89f6cd16bdc03166`). The QA
README records the callback/table/data-loader evidence identifiers.

The Release `BuildEngine` succeeded and its Linux Client was staged beside the
existing NAP-only application snapshot. Both active manifests were verified
immediately before launch and matched the known NAP SHA-256. The patched Client
reached the paused LI01 scene and wrote a 1280x720 frame showing the dark cloud
and bright motes without a runtime error. A second launch with
`space_dust_detail = 0.5` in an explicit config file also reached LI01 and wrote
a 1280x720 frame; a same-save default control was captured. The lower-detail
frame qualitatively shows fewer bright motes while retaining the system cloud.
Particle positions vary between launches, so the captures do not provide a
quantitative density comparison. Both runs used application and data manifests
reverified immediately before launch. Config, screenshots, logs and verification
hashes are recorded in the QA README. This confirms config-driven non-default
operation; an in-game settings control remains unimplemented.


### Retail system SpaceDust detail interpolation (2026-10-24)

A follow-up REA trace of Retail `Freelancer.exe` (`ea4cb797…`) resolved the
system-dust branch in `FUN_0054beb0`. Its initialized globals are set by
`FUN_0054bde0`: `0x006797a8 = 80` and `0x006797ac = 30`. The system effect's
SParam is computed as `(1 - space_dust_detail) * 30 + space_dust_detail * 80`,
then multiplied by `0.002`. This path runs independently after the zone branch,
so the system effect continues at detail values at or below the zone threshold
`0.75`. Zone effects continue to use the zone's own maximum and spatial weight.

Patch 2566 aligns the C# system effect with the observed Retail interpolation;
it no longer scales the system's `spacedust_maxparticles` field directly. The
C# detail value is clamped to `[0,1]`, matching the implemented control domain;
Retail's UI range itself is not proven by this callback trace.

The 29-record bundle `retail-space-dust-detail-system-blend-rea.json` is stored
under `Data/NAP/QA/atmosphere-parity-20261024/`. Relevant evidence includes:
initialization at `0x0054bde0`, system update at `0x0054beb0`, global writes at
`0x0054bdf1`/`0x0054bdfb`, and reads in the system blend at `0x0054c23f` and
`0x0054c249`. This establishes the formula from shipped-artifact static analysis;
no claim is made that the UI exposes a normalized slider directly.

The corrected Client built with `dotnet build src/LibreLancer/LibreLancer.csproj
-c Release --no-restore` (0 errors) and was staged into a fresh application copy
under `Data/NAP/QA/atmosphere-parity-20261024/spacedust-runtime-2566/`. A
config-driven `space_dust_detail = 0.5` run loaded LI01 and captured a
1280x720 frame. Application and data NAP manifests were verified directly
before launch and both had SHA-256
`3ab8e3b80092665679e8838e56c78c7113894ee4cddc11d77db1244fa1788d61`. This
confirms the corrected blend runs in the Client; it does not establish a
quantitative particle-count match to Retail. The QA README records artifact
hashes and runtime system-entry/screenshot-readback evidence.

Detailed evidence IDs in the 29-record REA bundle: initialization pseudocode
`ev_96757abbfaca07c2184c882c3012d170e842374a74cf51d9aa9ff7acb3f9a143`,
system update pseudocode `ev_4da015eb23c4e02cae8fc00669ab3ab17c09acca0b2c95f07a210cf4cad0a688`,
and update assembly `ev_bbad48859f5c2d05e318df0c3b030411608659a5fa92495ee4e159c2210dce44`.
The endpoint writes are observed at `0x54bdf1`
(`ev_8bbcf4c2c29fa76edf22d73cb05e0422d4911186c2722815ee4ee4c9235ae5ed`)
and `0x54bdfb` (`ev_b3cb87b530ca5852d18a337bf3f2dbd4b608a59326dd3da386547cd5748a419d`).

### Retail control-range follow-up

A fresh trace reconfirmed that the `space_dust_detail` registration points to
the callback at `0x0054c3e0`; its first instruction reads the callback argument,
and `0x0054c3e4` copies that value directly into global `0x00614080`. The
registration record at `0x005e0930` contains adjacent float values `-0.6` and
`0.6`, but their field roles are not established, so they are not treated as
accepted input limits. The initialized global remains `1.0f`; the exact UI range
and persistence owner remain unresolved. No Client range change follows from
this trace.

The complete 60-record REA bundle is
`Data/NAP/QA/atmosphere-parity-20261024/retail-space-dust-detail-range-followup-rea.json`
(SHA-256 `b344437b2fbfbeff6787560af54d29b57c2121a6ea55d566dc4091f159df12f1`);
its Ghidra snapshot is
`Data/NAP/QA/atmosphere-parity-20261024/retail-space-dust-detail-range-followup-ghidra.json`
(SHA-256 `97c3faaf14bb126b79897e939c9f6fb9f7f443bb3298cb0d9df8aaf8a88e122c`).
