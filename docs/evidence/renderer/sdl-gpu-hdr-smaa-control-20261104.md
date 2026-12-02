# SDL_GPU/Vulkan HDR-SMAA control (2026-11-04)

Asset-free render-context smoke runs (`--sdl-gpu-context-smoke`) on a fresh
`dotnet build src/lancer/lancer.csproj -c Release -r linux-x64` (the overlay
`build.sh` was not run). Hosts: X11 `:0`, Intel Iris Xe and NVIDIA GeForce RTX
5060 Laptop GPU (driver 580.196.07).

## Findings

- The earlier NVIDIA resize-timeout note (2026-11-01) came from a Release build
  dated 2026-11-01 03:49; 145 source files were newer. Not reproduced on the
  rebuilt tree in that form.
- Smoke bug fixed: the SMAA scene-input diagnostic read an HDR input
  (`HdrBlendable`, 8 bytes/pixel) as `Bgra8`, raising `Texture readback destination
  is too small or has the wrong element size`. It now logs a skip line for HDR
  input (`src/lancer/SdlGpuContextSmoke.cs`).
- Optional diagnostic: `LANCER_SDL_GPU_SMOKE_DUMP_PREFIX` writes the screenshot
  as raw BGRA (`<prefix>-<w>x<h>-phase<n>.bgra`).

## Control matrix (resized 128x80 probe)

| Run | Result | `SMAA output edge rows` 37 (blend/green) |
|---|---|---|
| SDL3/OpenGL, Intel, `--gl-render-context-smoke` | pass, exit 0 | not applicable |
| SDL3/Vulkan HDR, default ICD | fail: UI readback (`diagonal blend pixels 0`) or resize timeout (2 of 5 runs) | not recorded |
| SDL3/Vulkan HDR, NVIDIA ICD | fail: `diagonal blend pixels 0` | `0/687` |
| SDL3/Vulkan LDR (`LANCER_RENDER_CONTEXT_MATCHED_LDR=1`), NVIDIA ICD, 2 runs | pass, exit 0 | `3/416` |
| SDL3/Vulkan LDR (`LANCER_RENDER_CONTEXT_MATCHED_LDR=1`), default ICD, 2 runs | pass, exit 0 | `3/416` |

## Resize timeout root cause (X11, default Vulkan)

The smoke allowed 120 frames for the window-manager resize acknowledgement.
Uncapped Vulkan frames are fast, so the budget was often shorter than the
round trip. With a 10 s wall-clock budget the resize applied after 42–107
frames (about 0.10–0.12 s) in all four runs. The smoke now waits on elapsed
time and logs `resize applied after N frames`.

## HDR SMAA A/B (same build, default Vulkan ICD)

Same resized 128×80 HDR probe, once with SMAA (`SMAALow`) and once with
`LANCER_RENDER_CONTEXT_AA=none` (new control value, HDR probe only):

- Edge region x 4–34, rows 37–57: 651 pixels, 70 differ by more than 8 per
  channel, maximum channel difference 99.
- So SMAA does change the HDR output at the diagonal edge. The LDR criterion
  (`diagonal blend pixels`) is still not a valid HDR acceptance test.

## Interpretation

- The diagonal-blend criterion (`R>240 && B>240`, green over magenta) is valid
  only for LDR output. Under HDR tone mapping the magenta clear colour becomes
  dark gray, so the criterion cannot detect blending there.
- A pixel dump of the HDR 128x80 frame shows neutral gray gradients along the
  diagonal edge and no magenta. This is consistent with the criterion mismatch,
  but does not prove that SMAA blends in the HDR path.
- The HDR A/B above shows SMAA alters the edge. The smoke still fails only on
  the LDR-specific diagonal criterion, so the HDR probe is not yet a passing
  acceptance test.
- The earlier X11 resize timeout was a frame-budget race (see above), now fixed
  in the smoke.

## In-process HDR A/B (current criterion)

The resized HDR probe now renders the same fixture a second time in the same
process with antialiasing `None` and compares the edge region against the SMAA
frame. Pass threshold: at least 20 differing pixels and a maximum channel
difference of at least 16 (measured: 70/651, max 99; the threshold is a
judgement, chosen to reject noise).

- default Vulkan ICD: pass, exit 0, two runs (70/651, max 99)
- NVIDIA Vulkan ICD: pass, exit 0 (70/651, max 99)
- Matched-LDR Vulkan, 2 runs: pass, exit 0
- OpenGL on Intel Iris Xe: pass, exit 0 (after the minimize wait was also
  changed to wall-clock time, 2 runs)

## NAP Hi02 scene check (current build)

Container: `Data/NAP/.runtime-test-stage/hi02-current-20261104/application/bin`,
a new directory assembled only from `Data/NAP/` inputs:

- `packages/` hard-linked (`cp -al`) from the verified
  `bloom-framegraph-20261031` snapshot (the game loads packages from its own
  binary directory, `AppContext.BaseDirectory`).
- `EXE/` copied from `soft-particles-live-20261023` plus `dacom.ini` from
  `renderer-rtx5060-hi02-20261023/inputs/Runtime/EXE/`.
- `bin/` holds the current Release `linux-x64` build from
  `src/lancer/bin/Release/net10.0/linux-x64`.

`nexus-pack verify-active .../bin` passes. Earlier attempts failed because the
game does not read packages from `freelancer_path`, and the packages were
missing from the binary directory.

Evidence: `Data/NAP/QA/sdlgpu-hi02-parity-20261104/` (captures, logs, manifest
record). All three runs enter Hi02 and render planet, ship, nebula, HUD and
traffic. Each run was launched with `--new-game --invulnerable=on
--pause-after-space-load --capture-space-frame=...`.

- SDL3/Vulkan, Intel Iris Xe (default ICD): entered Hi02, captured.
- SDL3/Vulkan, NVIDIA RTX 5060 ICD: entered Hi02, captured.
- SDL3/OpenGL, Intel Iris Xe: entered Hi02, captured.

Parity difference, not yet diagnosed: in the OpenGL capture the bottom energy
and shield bars and the top-right menu icons are filled. In both Vulkan captures
they are empty or missing. The scene, planet, nebula and ship match. Ship
orientation and the target list differ, which may come from timing.

## HUD parity investigation (Hi02, 2026-11-04)

Findings from temporary, env-gated instrumentation (`LANCER_DEBUG_GAUGE=1`),
since removed from the fork source:

- Gauge input is identical on both backends: `powergauge`/`shieldgauge`
  `PercentFilled` values match exactly (1.000, 0.090, 0.000, 0.226 …).
- Clip rectangles are identical on both backends, including the bottom energy
  bar `856,1064,225,10` and the target-panel clips.
- So the difference is in how SDL_GPU draws clipped fills, not in game state.
  The SDL_GPU scissor is passed through unchanged (top-left origin, no Y flip),
  while the GL path flips Y. Which of these is wrong is not yet established.
- Not yet verified: the actual SDL_GPU scissor sequence during the clipped draws.

Process note: those debug edits were made directly in fork source files
(`Gauge.cs`, `DrawList2D.cs`, `SDL3GpuRenderPass.cs`) and reverted. The
`SdlGpuContextSmoke.cs` changes from this session are also direct edits in a
file under `src/lancer`. `AGENTS.md` requires Nexus client changes to live in
`patches/series`; those smoke edits still need to be moved into a patch.
Instrumentation for the scissor question must also be a patch.

## HUD scissor measurement (patch 2955, 2026-11-04)

Patch `2955-trace-sdl-gpu-scissor-state.patch` logs every SDL_GPU scissor set when
`LANCER_SDL_GPU_TRACE_SCISSOR=1`. Hi02, default Vulkan ICD, 60 s:

- Each gauge clip is set exactly as recorded by the UI clip list, for example
  `856,1064,225,10` for the energy bar, and is followed by the parent clip
  `0,0,1920,1080` after the draw.
- So the scissor is not the cause. The clipped `DisplayModel` callback runs with
  the correct clip.
- Affected elements: only the three gauge fill models `powergauge`,
  `shieldgauge` and `hullgauge`. The other `DisplayModel` elements in
  `uixml/hud.xml` (for example `gaugecontainer`, `shipinfobox`, `navbox4`) render
  on SDL_GPU, so the 3D model path works in general.
- Patch `2956-trace-displaymodel-gauge-materials.patch` (`LANCER_UI_TRACE_DISPLAYMODEL=1`)
  shows that the callback runs for `powergauge`, `shieldgauge` and `hullgauge` with
  `drawModel=True`, one drawable part (active, mesh present) and the correct clip.
  So `DrawImmediate` is reached and the parts are not skipped.
- Their material is `BasicMaterial` with shader `DcDtOcOt`, Dc white and a diffuse
  texture. This is the same material type that renders for the working
  `gaugecontainer` parts.
- The difference is the diffuse texture. The fill models use gradient textures
  `HUD_energygradient3.tga`, `HUD_shieldgradient4.tga` and `HUD_hullgradient4.tga`.
  The working container uses other TGAs (for example `backgroundpattern.tga`,
  `framedtexture.tga`).
- These gradients are only inside the `.nap` packages, so their format is not yet
  read. Not yet established: whether the texture decodes, its size or format, or how
  SDL_GPU samples it.

- Patch `2957-trace-gradient-texture-and-blend-state.patch`
  (`LANCER_TRACE_GRADIENT_TEXTURES=1`) measured the rest of the path, and it matches
  on both backends:
  - Texture binding: `HUD_energygradient3.tga` resolves to the same `Texture2D`,
    format `Bgra8`, not disposed, on SDL3/Vulkan and on OpenGL.
  - Sampler flags: `Default` on both.
  - Material blend state: `blend=1286`, alpha and Oc enabled, opacity 1.000, Dc
    white, on both.
- So the gradient texture object, sampler, blend state, clip and draw call are the
  same. The remaining candidate is the SDL_GPU shader output for the `DcDtOcOt`
  variant (the Oc/diffuse combination, or its SPIR-V resource binding). This is not
  yet established. It needs a shader-output readback of that variant, not further
  CPU-side tracing.

## HUD gauge-fill root cause and fix (2026-11-04)

Patch `2958-add-basic-material-dcdtocot-probe.patch` adds a standalone probe
(`--sdl-gpu-material-probe`, `--gl-material-probe`) that draws a real `BasicMaterial`
(`DcDtOcOt`, gradient texture, the gauge's `XYZ, TEX1` vertex format) on each backend.
At quad depth z=0 or z=+0.5 the two backends match exactly. At z=-0.5 SDL_GPU draws
nothing, while OpenGL draws the gradient.

Cause: the SDL3 pipeline enables depth clipping (`enable_depth_clip = true`), so it
keeps only z in [0,1]. OpenGL clips to [-1,1]. The identity camera used for
unprojected UI 3D models passed NDC depth through unchanged. HUD gauge fills sit at
negative depth, so they were discarded on SDL_GPU.

Fix: patch `2959-remap-sdl-gpu-identity-camera-depth.patch` remaps z from [-1,1]
to [0,1] in the SDL3 identity camera only. OpenGL is unchanged.

Verification after the fix:
- Probe at z=-0.5 on SDL_GPU matches OpenGL (`101,126` at y=32, `177,29` at y=56).
- Hi02 SDL_GPU captures on Intel Iris Xe and NVIDIA RTX 5060 now show the energy,
  shield and hull gauges and the top-right icons, matching the OpenGL capture.
  Files: `Data/NAP/QA/sdlgpu-hi02-parity-20261104/vulkan-{intel,nvidia}-hi02-depth-fix.png`.
- Regression: `--sdl-gpu-context-smoke` (default and matched-LDR, Vulkan), and
  `--gl-render-context-smoke` all exit 0, including the in-process HDR SMAA A/B.

Diagnostic patches `2955`–`2958` stay in the series, gated by environment variables
(`LANCER_SDL_GPU_TRACE_SCISSOR`, `LANCER_UI_TRACE_DISPLAYMODEL`,
`LANCER_TRACE_GRADIENT_TEXTURES`, `LANCER_PROBE_Z`). They can be removed once the
fix is committed.

## Open

1. Retail scenes beyond Hi02 and other GPU drivers (AMD, older Intel/NVIDIA
   generations) are not verified. Only Intel Iris Xe and NVIDIA RTX 5060 were tested.
2. The depth remap is applied to the SDL3 identity camera. Other SDL3 draws that rely
   on identity projection with depth testing are not yet checked in a Retail scene.
3. The uncommitted AntialiasTarget refactor, the smoke changes, patches `2954`–`2959`
   and the NAP container are not yet committed or reviewed. Commit and roadmap
   update need the user's approval.

## Additional driver and side-effect checks (2026-11-04, after patch 2959)

- Lavapipe (software Vulkan, `lvp_icd.json`): the material probe matches the
  reference values (`101,126` at y=32, `177,29` at y=56), and the Hi02 SDL_GPU
  capture shows the energy, shield and hull gauges and the top-right icons. Capture:
  `Data/NAP/QA/sdlgpu-hi02-parity-20261104/vulkan-lavapipe-hi02-depth-fix.png`.
  Together with Intel Iris Xe and NVIDIA RTX 5060, three Vulkan implementations now
  show the gauges.
- Identity-camera callers: engine start (`RenderContext`), HUD 3D models
  (`DisplayModel`, depth test disabled there), the interface editor
  (`ResourceWindow`), and the material probe. The HUD models draw with depth test off,
  so the remap changes only which negative-depth fragments survive clipping. That is
  the behaviour the OpenGL path already has. The 2D smokes with exact pixel readback
  (Renderer2D, text, rich text, HDR/SMAA) pass after the change.
- Other Retail space scenes: the only space start in the available data is Hi02
  (`--new-game`). The FP7 savegames start in a base mission, so they cannot produce a
  space frame. Retail-scene verification of the remap therefore remains open.

## Attempted second Retail space scene (2026-11-04)

A copy of the FP7 savegame with `base` cleared was loaded with `--load-save` on
SDL_GPU Vulkan. The engine entered `FP7_system` and then crashed in
`GameObject(Ship, ...)` (`ServerWorld.SpawnPlayer`, `ship.ModelFile` null), because the
save contains no ship. This is a savegame-to-space load issue, not a renderer result.
No second space scene was captured, so the identity-camera remap remains unverified in
any space scene other than Hi02.

## Second Retail space scene: FP7_system (2026-11-04)

Working start: the new-player save template (`RuntimePackage/EXE/newplayer.fl`,
decoded with the XOR codec) with `Mission = ` cleared and `MissionNum = 0`. This is a
copy under `Data/NAP/QA/sdlgpu-hi02-parity-20261104/fp7-space-nomission.fl`. The
story mission `Mission_01a` otherwise loads the base triggers and freezes the capture.

- SDL3/Vulkan (Intel, patched identity camera) and OpenGL both enter `FP7_system` in
  space and capture a 1920x1080 frame:
  `vulkan-fp7-space-depth-fix.png`, `opengl-fp7-space.png`.
- Side-effect check on the 3D scene area (x 300–1600, y 150–750, HUD excluded):
  mean max-channel difference 0.28, 0.01 % of pixels above 8, 0.0 % above 32,
  maximum 25. The remap does not change the non-HUD scene on this scene.
- Remaining: other scenes and drivers (AMD, older generations) and the commit.

## AMD and older Intel Vulkan attempts (2026-11-04)

- `radeon_icd.json` (RADV) and `intel_hasvk_icd.json` (Haswell-era HasVK) were tried
  with `--sdl-gpu-material-probe`. Both fail to create an SDL_GPU Vulkan device
  (`SDL_HINT_GPU_DRIVER vulkan unsupported`) and fall back to OpenGL. Those runs are
  not Vulkan evidence. No AMD or older Intel GPU is present in this environment, so
  AMD and older GPU generations remain unverified.

## Lavapipe context smokes (2026-11-04)

On Lavapipe (`lvp_icd.json`), `--sdl-gpu-context-smoke` (default, including the
in-process HDR SMAA A/B) and the matched-LDR run both exit 0.
