# FP7 intro renderer feature matrix — 2026-10-17

Visual smoke captures from the same Linux/NAP runtime and the early FP7 intro
camera. They are near the same scene time (about 5.6–5.9 s). The active
`lancer-pbr-lighting-qa-20261017` manifest was checked before launch: 13 NAP
archives, declared sizes and SHA256 values matched, and the install had no
loose root `DATA` directory.

| Capture | Render options |
|---|---|
| `default.png` | Default renderer settings; debug overlay enabled for pass and frame data. |
| `surface-maps-off.png` | Full post/light options, with Normal Maps, PBR maps, environment maps and generated tangents explicitly off. |
| `all-options-on.png` | Surface profile Full; normal/PBR/environment maps, generated tangents, per-pixel and dynamic lighting, HDR, Bloom, depth prepass, shadows, SSAO, soft particles, SMAA High and anisotropy 16 enabled. |

All three captures show blue polygon patches on the station. They are visible in
the legacy default capture and remain when surface maps are explicitly disabled;
they also remain in additional captures with shadows/depth prepass disabled and
with HDR disabled. This does not identify their source or establish whether they
match retail Freelancer. A same-camera retail comparison and material/mesh trace
remain open before changing the legacy path.

The all-options run reached `Game: Finished loading game data` and
`UI: Interface loaded`, entered the intro, and ran for more than 30 seconds
without a RenderGraph exception. The debug overlay reported OpenGL 4.6 on Mesa
23.2.1 / Intel HD Graphics 4600, 36.38 FPS at capture, frame interval
p50/p95/p99 24.98/32.51/372.41 ms, and asynchronous GPU samples including
Opaque 5.081 ms, Transparent 1.762 ms, SMAA resolve 3.318 ms, SSAO 1.480 ms,
Bloom extraction 0.685 ms and tone map 1.017 ms. These are startup-scene samples
on one older integrated GPU, not a representative performance baseline.

The debug panels are part of the screenshots and cover portions of the scene.

## Asset trace (2026-10-19)

The related intro system data defines `Li01_01` as `planet_earthgrncld_4000`
with `base = Li01_01_Base`. Its retail and NAP sphere geometry have the same
SHA-256 (`4def2ca7562b0680ffd14f807b155bcd0ac5e8263e2234f0e2e9867ba1978beb`).
The NAP planet material and texture library differ from the installed retail
files; both are explicitly listed as HD-pack overrides in
`Data/tools/hd_overrides.txt`. This confirms that the NAP build uses the HD
material assets, but does not connect those files to the blue polygons in these
captures. The specific rendered object/material and same-camera retail output
remain to be identified before changing the legacy shading path.

## Cityscape mesh/material inventory (2026-10-23)

The room script `li_01_cityscape_hardpoint_01.thn` instantiates the
`li_01_cityscape` scene; the corresponding NAP model is
`Data/NAP/Models/bases/liberty/li_01_manhattan_cityscape.cmp` (SHA-256
`52bfd7fdc6bcce192c24e67596e6600271c39e2b42c0c4a6330d7984ef32751e`). A
read-only inventory through LibreLancer's CMP/VMesh/MAT readers records each
mesh part, material CRC, triangle count, diffuse material and texture. The
complete output and audit utility are under
`Data/NAP/QA/fp7-cityscape-material-audit/`.

The `Root` part contains `padpiller2.tga` (326 triangles), `frontrt.TGA` (130),
`animatedpiller2.TGA` (104), plus two pad detail materials (8 and 4 triangles)
and `detailmap_padbottom` (2). `Building_main` contains `frontrt_mdgrnd.tga`
(207), `palacemid.tga` (144), `palacetop.tga` (130), and `palaebottom.tga`
(90). The listed materials have white diffuse constants. This narrows the
source to geometry and authored diffuse textures in these parts; the inventory
does not map screen pixels to a part or identify a renderer fault.

## FP7 object isolation (2026-10-23)

A QA-only NAP run identified the main station object as `fp7base`, loaded from
`solar/dockable/freeport7_dmg.cmp`. Removing only its main `RenderComponent`
before drawing removed the blue polygons while leaving the three domes,
transport, ships and background visible. This assigns the pixels to geometry
in the Freeport CMP, but not to a CMP part, material or renderer defect.
Palette overlays for `freeport7.mat`, `STADTL2_256`, `utility_transport.mat`
and `cv_ships.mat` changed other geometry without changing the blue patch;
turning off legacy environment maps also left it visible. Disabling
`edge_light2` and the THN `Light_fill` together did not remove it. The evidence
and captures are under `Data/NAP/QA/fp7-cityscape-material-audit/`.

A targeted part/texture/vertex-color probe and same-scene retail comparison
are still required before changing legacy shading or assets.

## FP7 Root material isolation (2026-10-23)

A temporary QA draw filter suppressed selected material CRCs only on the
Freeport CMP `Root` part, including its opaque, depth and shadow draws. Hiding
`STADTLS2_128G` (`FBAB4E8E`) or `STADTLS1_128G` (`E61A4408`) reduces the
saturated-blue pixel count in a fixed 60×40 crop around the patch from 338 to
51. Hiding `STADTL2_256` (`FC27E50E`) leaves the count at 338. Hiding Root
removes the patch entirely. The probe therefore narrows the geometry and
material contributors, but does not show a renderer fault or isolate exact
triangles/UVs. The corresponding captures and texture samples are under
`Data/NAP/QA/fp7-cityscape-material-audit/`.

The extracted `STADTLS1_128 .TGA` has mean RGB 117.3/131.6/142.0, while
`STADTLS2_128 .TGA` is nearly neutral at 167.0/166.0/165.7. Authored texture
color may contribute to the appearance. A same-scene retail capture and a
triangle-to-UV mapping remain necessary before changing the renderer or assets.
