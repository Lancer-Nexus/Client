# OpenGL shadow texture slot binding — 2026-10-24

## Fix

`GLRenderContext.SetTextureSlot` now keeps the highest pending texture slot with `Math.Max`. `BasicMaterial` installs the shadow atlas at slot 6 before binding lower-numbered material textures; the old assignment replaced the high-water mark and skipped slot 6 during OpenGL state application. The draw could therefore sample a stale texture from slot 6.

## Runtime evidence

The QA captures use the active NAP snapshot under `Data/NAP/QA/renderer-alpha-shadow-20261023`; the launch script verifies the active manifest before starting and the stage/application hashes match for the runtime assemblies.

- Before the fix, the same-session receiver comparison showed a zero direct sample for station pixels whose projected UVs addressed atlas depths around 0.75.
- After the fix, in the same-session capture, 90.9% of 4,582 sampled station-region pixels were within 0.02 of the depth-atlas readback. The mean absolute depth error was 0.016; remaining differences are concentrated at changing/edge pixels in the consecutive captures.
- In normal rendering, the paused ON/OFF pair changed 350 station-region pixels, compared with 118 pixels between repeated ON captures. The crossbar ROI changed 72 pixels ON/OFF versus 12 pixels between repeated ON captures. This supports an actual shadow contribution beyond the capture-to-capture variation.
- The final ON frame returned to the initial ON appearance within the small repeated-frame variation.

Capture scripts, screenshots, atlas binaries/metadata, active-manifest verifications, and hash records are kept under `Data/NAP/QA/renderer-alpha-shadow-20261023/`, with stems `li01-shadow-same-session-diagnostic-2554` and `li01-shadow-direct-same-session-2554`.

## Build and tests

`./build.sh Test` passed: 1,085 passed, 0 failed, with editor scripts compiled. `./build.sh BuildEngine` succeeded and validated all publish outputs.

## RTX 5060 hardware confirmation — 2026-10-24

A fresh NAP-only run used the verified active application snapshot and NVIDIA PRIME offload. The runtime identified OpenGL 4.3 NVIDIA 580.196.07 and the NVIDIA GeForce RTX 5060 Laptop GPU. The `System_LIGHT` shadow map was active with 988 depth draws, including 12 alpha-test draws for the station textures.

The same-session capture completed the five-frame ON/OFF/ON sequence. In the station region `(300,250)-(1000,650)`, ON-A versus OFF-A changed 1,839 pixels at a grayscale difference threshold above 8; repeated ON-A/ON-B changed 637 pixels and repeated OFF-A/OFF-B changed 613. Full-frame mean absolute grayscale differences were 0.306 ON/OFF and 0.098 ON repeat. The returning ON frame was within 1,091 changed station-region pixels of ON-A. This confirms a shadow contribution on the RTX 5060 after the slot-binding fix.

The captures are not fully static: repeated-frame variation remains material, so these counts confirm activation/effect rather than shadow quality, exact caster attribution, or calibrated bias. Captures, runtime log, and manifest verification are under `Data/NAP/QA/renderer-alpha-shadow-20261023/` with stem `li01-shadow-direct-same-session-2554-rtx`. The reproducible launch script verifies the manifest and refuses to accept a run unless the RTX adapter appears in the runtime log.
