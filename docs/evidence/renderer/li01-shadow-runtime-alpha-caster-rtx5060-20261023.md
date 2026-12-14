# Li01 shadow-map runtime and alpha-caster target (2026-10-23)

The current Release client was launched from
`Data/NAP/QA/renderer-alpha-shadow-20261023/application`. The active NAP
manifest passed `nexus-pack verify-active` immediately before launch; its
SHA-256 is
`3ab8e3b80092665679e8838e56c78c7113894ee4cddc11d77db1244fa1788d61`.
The test save was generated from NAP's `Runtime/EXE/newplayer.fl`, with the
M01A story block removed, a valid `ge_fighter` loadout retained, and its system
and position set to Li01 near `Li01_11`. The original NAP save was not changed.
The client ran with `--invulnerable=on --render-shadows=on` on OpenGL 4.3,
NVIDIA GeForce RTX 5060 Laptop GPU, driver 580.196.07. It selected the SDL2
fallback backend.

The startup capture is
`Data/NAP/QA/renderer-alpha-shadow-20261023/li01-space.png` (SHA-256
`b2a61babdae85750a73e0c058ecd8247ae1c88c60aa0c171665c5c5052d3b9af`). The
same-session debug overlay reports `Shadow map: active 'System_LIGHT' dir
rgb=(1.000,1.000,1.000) Y=1.000`; it also shows one asynchronous shadow-map
GPU sample of 0.001 ms. The scrolled overlay capture is
`Data/NAP/QA/renderer-alpha-shadow-20261023/li01-debug-scrolled.png` (SHA-256
`c0d41f024f9005d8accc7a3c92000839fca4094e8190941b8b50c66af7dba383`). This is
one timing sample, not a performance baseline.

![Li01 active shadow-map debug state](../../../Data/NAP/QA/renderer-alpha-shadow-20261023/li01-debug-scrolled.png)

The client pause menu saved the station-facing player transform as
`Data/NAP/QA/renderer-alpha-shadow-20261023/li01-alpha-pose.fl` (SHA-256
`d651d27db77df33847c02b72967954f0ff536e0ac9fd57469c479903c672f6b1`). Fresh
ON and OFF starts loaded that exact save, the same active NAP snapshot, the
same renderer configuration and separate `XDG_DATA_HOME` directories. The
only renderer argument changed was `--render-shadows=on|off`.

The first-space captures are both 1280×720:

- OFF: `Data/NAP/QA/renderer-alpha-shadow-20261023/li01-pose-off.png`, SHA-256
  `46735cb5ac4f92b574f206f5bba72c3eda77a6b7900405b9128037d05888ac28`.
- ON: `Data/NAP/QA/renderer-alpha-shadow-20261023/li01-pose-on.png`, SHA-256
  `2654e96f019cdba79adc1e187dc13c3f47f88e5db45722b944bcc8274de9c5f8`.
- Repeat OFF: `Data/NAP/QA/renderer-alpha-shadow-20261023/li01-pose-off-repeat.png`,
  SHA-256 `f7cc0646c163f9f091adf936b531a7d880b5a2eac8b196b06f4532bda23f93b3`.

The station framing is aligned. In the `(250,200)-(1000,500)` station ROI,
mean absolute pixel difference was 7.58 for OFF↔ON and 3.71 for OFF↔repeat
OFF. In the `(0,0)-(1280,180)` upper background ROI, OFF↔ON was 0.66. Nearby
traffic differs between starts, but the static background is nearly stable.
With the default transient-light options, the station appeared brighter in the
ON image, while nearby traffic differed between starts. This first pair did
not separate shadowing from scene-light variation.

A second pair kept the same save and renderer configuration and also disabled
transient effect and weapon muzzle lights in both starts. Only the shadow
switch changed. A second OFF capture measured ordinary run-to-run variation:

The active manifest was verified before each start; its SHA-256 remained
`3ab8e3b80092665679e8838e56c78c7113894ee4cddc11d77db1244fa1788d61`. Exact
commands and verification output are retained in
`Data/NAP/QA/renderer-alpha-shadow-20261023/li01-static-pair-commands.txt` and
`Data/NAP/QA/renderer-alpha-shadow-20261023/li01-static-pair-verification.txt`.

- OFF: `Data/NAP/QA/renderer-alpha-shadow-20261023/li01-static-off.png`,
  SHA-256 `bfacc3b60d8f11cffde55f42205cba9aff58a3f8cebcbba84236a9e2b1a30efd`.
- ON: `Data/NAP/QA/renderer-alpha-shadow-20261023/li01-static-on.png`,
  SHA-256 `f40d7fecd8deb16bc8c1c136f6a58f379d47157acc6ff5511900dc77b3fdf4a7`.
- Repeat OFF: `Data/NAP/QA/renderer-alpha-shadow-20261023/li01-static-off-repeat.png`,
  SHA-256 `cb15829d509ff0cff330e2ad12943565c3ec7c75bfa544cc2b188806281afba6`.

In the same station ROI, OFF↔ON mean absolute difference was 1.818; OFF↔OFF
was 1.902. The tower ROI was 2.758 versus 3.201, and the crossbar ROI was
2.020 versus 1.759. The shadow-on difference is therefore not distinguishable
from repeat-run variation in these captures. The initial brightness change
was not reproduced after disabling transient lights, but that does not prove
they caused it. This pair does not visually confirm the alpha-cutout shadow.

The NAP material/model inventory identifies `Li01_11` as `smallstation1`,
using `station_small_b_lod.cmp` and alpha-tested materials
`alpha_mask_small_station_a` / `alpha_mask_small_station_b` from
`solar_mat_dockable02.mat`. The filtered same-pose captures do not show a
station difference above the repeat-OFF variation. Visual alpha-shadow
confirmation remains open.

## Depth-only transparent-command routing fix (2026-10-23)

A source-path audit found why the alpha-cutout caster could be omitted even
though `CanCastShadow` accepted it. `BasicMaterial` marks alpha-tested
materials transparent; `RigidModel.DrawBuffer(opaqueOnly: true)` correctly
kept cutouts, but `CommandBuffer.AddCommand` still moved them into its
transparent queue. The shadow-map callback draws casters inline and never
flushes that queue. Patch 2538 makes depth-only commands draw inline, where the
depth shader applies the existing alpha discard, and adds a regression test
for the queue decision.

The full Release engine build and all 1,082 client tests pass after the fix.
A fresh NAP-only Li01 ON/OFF/repeat-OFF run used the same save and renderer
settings with transient and muzzle lights disabled. The active 13-package
manifest was verified before each start; its SHA-256 remains
`3ab8e3b80092665679e8838e56c78c7113894ee4cddc11d77db1244fa1788d61`. The
application, manifest, archives, save, logs, and captures are under
`Data/NAP/QA/renderer-alpha-shadow-20261023/`.

- ON: `li01-cutout-fixed-on.png`, SHA-256
  `0d2f6be159afb9ab6f28a2a90b2cb9269b7a86871c18d62314ba25102221c395`.
- OFF: `li01-cutout-fixed-off.png`, SHA-256
  `301cd599d7d97a74635c0af28f9c6edda8fae96d2bc43aad05cd00a66f1d333c`.
- Repeat OFF: `li01-cutout-fixed-off-repeat.png`, SHA-256
  `51536327b3edd8a67bd160bb828c10f538a2fbd4c9095a6224b247e57d5f8083`.

In the station ROI `(250,200)-(1000,500)`, ON↔OFF mean absolute difference
was 2.062 and OFF↔OFF was 1.994. The crossbar ROI measured 0.861 and 0.828.
This remains within scene variation; the code-path omission is fixed, but a
visible alpha-cutout shadow is still not confirmed. Exact invocations and
verification output are retained in
`Data/NAP/QA/renderer-alpha-shadow-20261023/li01-cutout-fixed-run-commands.txt`
and `Data/NAP/QA/renderer-alpha-shadow-20261023/li01-cutout-fixed-run-verification.txt`.


## Fresh controlled captures after the current Release build (2026-10-23)

After a fresh `./build.sh Test` (1,082 passed) and `./build.sh BuildEngine`
succeeded, the current published apphost under
`Data/NAP/QA/renderer-alpha-shadow-20261023/application-current` was used for
a new three-run capture. The client loaded the same `li01-alpha-pose.fl` for
each run, with `--invulnerable=on`, transient effect lights off, and weapon
muzzle lights off. Only `--render-shadows` changed between ON and OFF.
`--capture-space-frame` saved the first space frame after loading. Each start
was preceded by a successful `nexus-pack verify-active`; the active manifest
SHA-256 was `3ab8e3b80092665679e8838e56c78c7113894ee4cddc11d77db1244fa1788d61`.
The apphost and all NAP archives, save data, per-run user data, logs, manifest
checks and captures are under `Data/NAP/QA/renderer-alpha-shadow-20261023/`.

- ON: `li01-fresh-on.png`, SHA-256
  `a791931eff4c625fce0d987ea7f652f41843aa8cb23e7c813741e906b2726d05`.
- OFF: `li01-fresh-off.png`, SHA-256
  `a51096467f68f3b891ef1fd993d26787b1dd37bef658c601f4c859e77ef57458`.
- Repeat OFF: `li01-fresh-off-repeat-rerun.png`, SHA-256
  `bbbba46a844ed4901a4fff973d8e7841e5fdee6d696ffae137ba98824a1adf56`.

All captures are 1280×720. Mean absolute RGB differences (per channel) were
0.943 for ON↔OFF and 0.809 for OFF↔repeat OFF in the station ROI
`(250,200)-(1000,500)`. In the roof ROI `(580,310)-(715,353)`, the values
were 3.324 and 3.260; in the tower ROI `(610,225)-(675,320)`, 7.754 and
5.124. The crossbar ROI `(290,430)-(995,500)` measured 0.814 and 0.167.
Thus the station-wide and roof differences are within or near the observed
repeat-run variation; the tower is more variable, consistent with moving
traffic. This controlled run does not visually confirm the alpha-cutout
shadow. The depth-only routing fix remains source- and test-verified, while
a fixed visual caster/receiver target is still required for runtime acceptance.

Exact commands and per-run manifest verification outputs are retained in
`Data/NAP/QA/renderer-alpha-shadow-20261023/li01-fresh-current-build-commands.txt`
and the matching `li01-fresh-*-verification.txt` files. The first OFF-repeat
attempt was empty because its process was stopped before the image write
finished; it is invalid and excluded. The rerun waited for a non-empty PNG
before shutdown.
The measurements are reproducible with the retained Pillow script `Data/NAP/QA/renderer-alpha-shadow-20261023/li01-fresh-compare.py`; its output is `li01-fresh-compare-analysis.txt`.

## Five-run ON/OFF capture matrix (2026-10-23)

To reduce the effect of moving traffic and per-start timing, five ON captures
and five OFF captures were taken from the same `li01-alpha-pose.fl` save. Every
start used `--invulnerable=on`, disabled transient effect and weapon-muzzle
lights, and differed only in `--render-shadows`. Each start verified the active
NAP snapshot before launch and captured the first eligible space frame after
120 simulation ticks. The capture/verification logs, ten PNGs, runner script,
and analysis are under `Data/NAP/QA/renderer-alpha-shadow-20261023/` with the
`li01-median-` prefix. All ten checks refer to the same active-manifest SHA-256
`3ab8e3b80092665679e8838e56c78c7113894ee4cddc11d77db1244fa1788d61`.

The analysis compares all 25 ON/OFF pairs and the ten within-mode pairs in
each ROI. Median mean-absolute RGB differences per channel were:

- Station ROI: ON/OFF `0.7517`; ON repeat `0.7715`; OFF repeat `0.7633`.
- Crossbar ROI: ON/OFF `0.5289`; ON repeat `0.6001`; OFF repeat `0.5137`.
- Roof ROI: ON/OFF `2.9113`; ON repeat `1.4150`; OFF repeat `3.2996`.
- Tower ROI: ON/OFF `4.3374`; ON repeat `5.9293`; OFF repeat `2.6755`.

The station and crossbar differences remain within repeat variation. The roof
is also below the OFF repeat difference, while the tower is dominated by
traffic variation. This matrix does not confirm a visible retail alpha-cutout
shadow. The production shader path itself is independently validated by the
[SDL_GPU PBR alpha-shadow smoke](sdl-gpu-pbr-alpha-cutout-shadow-smoke-20261023.md);
a scene-level static caster/receiver target remains needed for runtime
acceptance. The exact pairwise measurements are in
`li01-alpha-ab-median-analysis.txt`; the command loop is
`li01-alpha-ab-median.sh`.


## Retail Alpha-Mask PBR Readback (2026-10-23)

The Li01 station's `alpha_mask_small_station_a` and `_b` materials were selected
from `solar/dockable/station_small_b_lod.cmp` and
`solar/solar_mat_dockable02.mat` through the active NAP provider. The SDL_GPU
probe now enables the production PBR alpha test for `alpha_mask*`, matching
`Material.cs`, and reads back both a transparent texel and geometry coverage.
The verified active manifest SHA-256 was
`3ab8e3b80092665679e8838e56c78c7113894ee4cddc11d77db1244fa1788d61`. All
packages, captures, and logs remain under
`Data/NAP/QA/renderer-alpha-shadow-20261023/`.

- `alpha_mask_small_station_a`: transparent PBR sample `(186,101,0,0)` was
  discarded; 1/4 geometry probes remained visibly covered.
- `alpha_mask_small_station_b`: transparent PBR sample `(127,67,0,0)` was
  discarded; 1/4 geometry probes remained visibly covered.

Both SDL_GPU runs exited successfully with their alpha-test validation enabled.
This proves the real Retail DXT1 diffuse alpha is sampled and cut out in the
PBR path, with visible station geometry retained. It does not yet prove that a
fixed scene-level retail shadow caster changes a receiver in the running game;
the Li01 scene A/B remains within its measured capture variance. Logs and PPMs
are named `li01-station-alpha_mask_small_station_{a,b}-alpha-test.*`.

## Per-part shadow LOD and material inventory (2026-10-23)

The one-shot station diagnostic now records each active part of the first
`station_small` model, its selected shadow LOD, `Switch2` boundaries, shadow
frustum result, and the diffuse material inventory for every available LOD.
This was added because the earlier first-part observation could not establish
what the other station parts contributed. The diagnostic does not alter LOD or
shadow rendering decisions.

The retained earlier capture `li01-shadow-diagnostics-candidate-runtime.log`
shows why this inventory is needed: the active Li01 pass had 226 depth draws,
with two alpha-tested draws sourced only from `shipyard_a.3db/Root`; the first
station part was `station_small_b_lod.cmp/cntrl_twr_lod1`, selected at LOD 1,
1211 units away, and inside the shadow frustum. It does not establish whether
other parts or LODs of that station carry alpha-mask materials. Rebuild and
capture the Li01 save with this diagnostic before drawing a conclusion about
missing LOD casters. The current source compiles and the full 1082-test suite passes. The active-NAP
runtime inventory was captured below; it confirmed the per-part material/LOD
difference but did not by itself establish the correct alternate shadow LOD.

The expanded inventory was captured from the built client on the active NAP
snapshot. Both `application-current` (runtime) and `application` (game data)
passed `verify-active` before launch. The runtime used the Li01 pose save,
`--invulnerable=on`, shadows enabled, and transient/muzzle lights disabled. The
full runtime log, filtered summary, and 1280×720 capture are retained as
`Data/NAP/QA/renderer-alpha-shadow-20261023/li01-shadow-lod-inventory-runtime.log`,
`li01-shadow-lod-inventory-summary.txt`, and `li01-shadow-lod-inventory.png`.
The active manifest remained
`3ab8e3b80092665679e8838e56c78c7113894ee4cddc11d77db1244fa1788d61`.

At the Li01 station, the `cntrl_twr_lod1` part at distance 1211 selected LOD 2;
its LOD 2 contains `alpha_mask_small_station_b`, while LODs 0 and 1 do not.
`ring_lod1` selected LOD 1 at distance 938; it has the alpha-mask material only
at LOD 2. `Root` selected LOD 1 at distance 983; it has both station alpha-mask
materials at LODs 2–4, but neither at LODs 0–1. The three dock door and three
poly parts have no alpha-mask materials at any available LOD. Thus per-part
`Switch2` selection explains why the actual Li01 shadow pass reported only the
shipyard's `x_pnl_a.tga` alpha draws even though alpha-mask materials exist in
the station asset. The inventory does not by itself show whether the more
opaque low-LOD geometry should be replaced, supplemented, or shadowed exactly
as currently rendered. Keep the shadow pass on the view-selected LOD pending a
fixed scene-level receiver comparison; do not force a higher LOD based only on
material presence.

## Li01 far-pose LOD-2 shadow A/B (2026-10-23)

The original pose kept the `Root` and `ring_lod1` below their LOD-2 threshold.
`lod_multiplier=1.3` makes the effective `Switch2` threshold 1300 units, so a
QA-only copy of the pose save was moved 450 units farther from the station.
Its only save edit is the player `pos` value; the source save remains unchanged.
Each launch used the same far-pose save, invulnerability on, transient and
muzzle lights off, and a freshly verified active NAP snapshot for both the
runtime and game-data directories. The active manifest SHA-256 remained
`3ab8e3b80092665679e8838e56c78c7113894ee4cddc11d77db1244fa1788d61`.

The far pose selected LOD 2 for `cntrl_twr_lod1` at 1652 units,
`ring_lod1` at 1382, and `Root` at 1433. In the active Li01 shadow pass the
renderer reported six alpha-tested draws, with both `small_station_lod_a.tga`
and `small_station_lod_b.tga` and sources in all three station parts, plus the
shipyard's `x_pnl_a.tga`. This confirms the production depth pass draws the
station alpha masks when those LODs are selected.

Three 1280×720 captures per mode were compared using per-pixel median images.
In the station ROI `(250,200)-(1000,500)`, ON-median versus OFF-median MAE was
1.2695 RGB levels/channel; for the crossbar ROI it was 0.4519. Roof and tower
ROIs were 7.0533 and 4.0072, but they include moving traffic and HUD targeting
indicators; an ON repeat also had a large outlier. The median captures show no
clear, repeatable station-wide receiver change. Thus caster submission is
confirmed, while visible receiver impact remains unconfirmed in this live
scene. The images, per-run manifest checks/logs, median images, matrix runner,
and analysis are retained under `Data/NAP/QA/renderer-alpha-shadow-20261023/`
with the `li01-shadow-lod2-far-` prefix.

## Li01 shadow-depth-map readback (2026-10-23)

The renderer now supports a one-shot OpenGL depth readback when
`LANCER_CAPTURE_SHADOW_DEPTH` names an output file. The request is sampled after
the real SystemRenderer depth pass; the asynchronous readback writes raw
little-endian `depth32f` samples and a JSON sidecar containing dimensions,
light name, and `ViewProjection`. No capture work is scheduled unless the
variable is set.

The LOD-2 far-pose Li01 run passed `verify-active` for both `application-current`
and `application` immediately before launch, used the active NAP manifest
`3ab8e3b80092665679e8838e56c78c7113894ee4cddc11d77db1244fa1788d61`, and
reported six station/shipyard alpha-tested draws. The resulting 1024×1024 map
contains 312 written depth samples (0.0298%); the rest are clear depth. From
the captured light-space projection, its bounds span about 64,879 × 36,945
world units, or **63.36 × 36.08 world units per texel**. Station alpha details
smaller than a texel cannot be represented reliably, even though their
materials are submitted to the depth pass. This explains why the earlier
receiver image A/B was weak. The raw map, JSON, generated visualization,
analysis script, runtime log, and manifest checks are under
`Data/NAP/QA/renderer-alpha-shadow-20261023/` as `li01-shadow-depth-far-*`.

The current single 50,000-unit directional fit is inadequate for nearby
station cutout detail at 1024². Raising shadow LOD alone cannot restore
sub-texel geometry. Patch 2541 implements a 5,000-unit near cascade and a
50,000-unit far cascade in a two-tile 1024×2048 depth atlas.

## Li01 two-cascade atlas runtime (2026-10-23)

The final Release came from `./build.sh BuildEngine` with patch 2541 applied.
`./build.sh Test` passed 1083/1083, including the near/far camera texel-scale
test and shadow-shader contract. The full overlay verifier reconstructed all
1234 files. The runtime used the Li01 far-pose save from `Data/NAP/QA/`, with
invulnerability on, shadows on, and transient/muzzle lights off. Both
`application-current` and `application` passed `nexus-pack verify-active`
immediately before launch; the active manifest SHA-256 was
`3ab8e3b80092665679e8838e56c78c7113894ee4cddc11d77db1244fa1788d61`.

The first atlas attempt produced a clear texture: OpenGL converts scissor Y
from top-left while the shadow viewport uses bottom-left coordinates. Patch
2541 flips the scissor tile to match each viewport. The final runtime then
reported 374 depth draws and 12 alpha-tested draws, including
`small_station_lod_a.tga`, `small_station_lod_b.tga`, and `x_pnl_a.tga`. The
captured `depth32f` atlas is 1024×2048 (8,388,608 bytes). The near tile contains
8,818 written depth pixels (0.84095%) and covers 7,411×4,618 world units, or
7.24×4.51 world units per texel. The far tile contains 312 written pixels
(0.02975%) and covers 64,879×36,945 units, or 63.36×36.08 per texel. The near
projection therefore allocates about 8.8× finer texels on X and Y while the
far tile retains the original 50,000-unit reach. PCF taps are clamped within
their atlas tile to prevent cross-cascade bleeding.

The raw map, JSON matrices, analysis script and report, screenshot, runtime
log, and binary hashes are retained under
`Data/NAP/QA/renderer-alpha-shadow-20261023/` with the
`li01-shadow-cascade-depth-final` and `li01-shadow-cascade-final` prefixes.
This depth-map evidence confirms both tiles contain casters. The live screenshot
does not by itself establish a repeatable visible receiver improvement; a
controlled same-pose receiver ON/OFF acceptance remains open.

## Static Li01 receiver comparison with capture pause (2026-10-24)

Patch 2544 adds `--pause-after-space-load` for standalone captures. It pauses
the embedded server world and client simulation after the space scene finishes
loading, without opening the pause menu. A fresh Release build was staged under
`Data/NAP/QA/renderer-alpha-shadow-20261023/lancer-release-stage-2544/`, copied
into the NAP-only `application-cascade-2544/`, and passed
`nexus-pack verify-active` immediately before each launch. Both runs used the
same Li01 far-pose save, invulnerability, and transient/muzzle-light settings;
the shadow switch was the only renderer option changed.

The paused ON screenshot contains the station with no pause overlay. Its log
reports `System_LIGHT`, 376 depth draws, and 12 alpha-tested draws. The OFF and
ON images are retained as `li01-shadow-paused-off-2544.png` and
`li01-shadow-paused-trial-2544.png` in the NAP QA directory. RGB mean absolute
differences are 0.1828 for the station crop and 0.3091 for the crossbar crop;
roof and tower crops measure 0.1199 and 0.0915. This pair still does not show a
repeatable visible receiver improvement. The controlled renderer acceptance
remains open; the pause option makes static captures practical for the next
receiver investigation.

## Atlas PCF tile-boundary correction

Patch 2541 initially clamped PCF sample centers by only half an atlas texel at
the internal near/far boundary, while the 3×3 kernel offsets by one atlas texel.
A tap could therefore read the neighboring cascade at the boundary. Patch 2542
uses a 1.5-atlas-texel center margin (one full tap plus the nearest-sample half
texel) on both ends of the tile. The shader contract regression checks both
limits. A fresh OpenGL 4.6 run on Intel Iris Xe (RPL-P, Mesa 25.2.8) loaded
Li01 and reported 374 depth draws / 12 alpha-tested draws. Its screenshot,
depth atlas, and runtime log are under `Data/NAP/QA/renderer-alpha-shadow-20261023/`
with the `li01-shadow-cascade-pcf-*` prefix. The visible receiver comparison
remains open.

## Li01 cascaded shadow refresh after Patch 2543 (2026-10-24)

The freshly built Patch 2543 client was run from the NAP-only
`application-cascade-2543` copy with the same `li01-alpha-pose-lod2-far.fl`
save. Each start verified the active package manifest first. Both runs used
`--invulnerable=on`, disabled transient and muzzle lights, and differed only
in `--render-shadows`. Logs and captures are retained under
`Data/NAP/QA/renderer-alpha-shadow-20261023/` with the
`li01-shadow-cascade-2543-` prefix.

The ON run selected `System_LIGHT` and reported 374 depth draws, including 12
alpha-tested draws from the station LOD-2 parts and shipyard. Its 1024×2048
atlas hash is `6b285661830d353d81098e3e83ee1f6b4d6c15acbd762db4183373fe97d6af63`.
The ON/OFF screenshot pair was captured at 1280×720. Mean absolute RGB
Differences per channel in the station, crossbar, roof, and tower regions were
0.4451, 0.2856, 1.2665, and 1.1032. These are below the earlier five-run
repeat variation for each region, so this refreshed single pair does not prove
a visible retail receiver improvement. The controlled static
caster/receiver scene acceptance remains open.

## Reserve the shadow light in each material's packed light set (2026-10-24)

Patch 2548 gives an eligible active shadow light first priority in the eight
source-light slots packed for each material. Before the fix, the paused Li01
receiver diagnostic logged 22 material variants with
`shadowLightPacked=False`; this included the station's LOD-2 diffuse materials.
After the fix, 46 logged variants all report `shadowLightPacked=True`, including
`small_station_lod_b.tga`, `STAWIN2_128.TGA`, `STAWINS_128.TGA`,
`STADTL1_256.tga`, `STADTL2_256.TGA`, `STADTL3_256.TGA`, and `stadtls2_128 .tga`.
The runtime also reports 384 shadow depth draws and six alpha-tested draws,
including the station and shipyard sources.

The Release build passed `./build.sh BuildEngine`; the full test target passed
1085/1085. The 2548 runtime was copied into a stage under `Data/NAP/QA/` and
launched only after `nexus-pack verify-active` passed for its NAP application.
The LDR visibility capture, runtime log, prelaunch verification, paired natural
captures, binary hashes, and capture scripts are retained there with the
`li01-shadow-visibility-ldr-reserved-light-2548` and
`li01-shadow-reserved-light-*-2548` prefixes.

The paired natural captures still do not prove visible station-shadow
improvement: the receiver-region ON/OFF deltas are comparable to or below the
same-setting repeat variation. For the left crossbar crop, ON/OFF mean absolute
RGB deltas are (0.0274, 0.0270, 0.0266), versus OFF-repeat deltas of
(0.0203, 0.0447, 0.0336). Across the broader station crop, ON/OFF deltas are
(0.1446, 0.1776, 0.1528), below OFF-repeat deltas of
(0.4331, 1.2226, 2.3437). The light-selection defect is fixed and covered by a
regression test, but controlled visible receiver acceptance remains open.
