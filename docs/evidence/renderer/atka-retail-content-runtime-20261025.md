# Atka Retail-content NAP runtime comparison — 2026-10-25

## Setup

The Client renderer ran against an isolated QA application under
`Data/NAP/QA/atmosphere-frozen-20261025/retail-content-match/application-full`.
Its active NAP snapshot was verified before each retained capture. All package
inputs were staged under `Data/NAP/QA/` before packing; no production NAP
package or Retail installation file was changed.

The `retail-atka-v2.nap` overlay supplies Retail `atmosphere.txm`,
`icewhiteblue.txm`, `detailmap_rock01.txm`, `planet_ice_blue.mat`, and the
Atka-related `SolarArch.ini` entries. The `retail-atka-quiet-v2.nap` QA overlay
starts from the NAP IW02 file, sets `density = 0` only in its 58 encounter
zones, and sets Atka's spin to Retail's `0, 0, 0`. The original typed
`density_restriction` entries are retained. The effective archive paths are
`solar/...` and `universe/...`; the active NAP archive was inspected to confirm
them.

Earlier experimental overlays used either incorrect `World/` and `Material/`
virtual prefixes or malformed one-component `density_restriction` values. Their
captures (`retail-match-1` through `retail-match-10`) are superseded and are not
used for the conclusions below. The corrected package produces no
`density_restriction` parse errors in either retained runtime log.

The retained diagnostics report the same player and camera transforms, Atka at
`(-21825, 0, 848)`, Atka spin `0,0,0`, and 31 world objects with no nearby
population. Each run used a separate `XDG_CONFIG_HOME`, explicitly set
`render_hdr_exposure = 0.0` in the capture config and passed
`--render-hdr=on --render-hdr-exposure=0`. Both frames were read back at
1280x720.

## Image comparison

The retained captures are `retail-match-11.png` and `retail-match-12.png`.
Their raw RGB mean absolute difference is 8.88. In the planet region of
interest (x=260..999, y=110..489), channel means differ by an almost uniform
gain of 0.825 (capture 12 is about 1.21x brighter than capture 11). After
applying that per-channel gain, the ROI mean absolute difference is 0.46.

Captures `retail-match-19.png` and `retail-match-20.png` add renderer and
framebuffer diagnostics. Both report the same active color pipeline:
HDR requested/active, exposure 0, Bloom and SSAO requested/active, and AA None.
The OpenGL default backbuffer is RGBA 8/8/8/8, double-buffered, without
multisample buffers, not sRGB-capable, and `GL_FRAMEBUFFER_SRGB` is disabled.
Despite identical pipeline and framebuffer state, capture 20 is 1.134x brighter
than capture 19 in the full frame. Independently fitted gains are 1.1338 for the
planet ROI, 1.1342 for the top HUD and 1.1339 for the bottom HUD; the full-frame
mean absolute residual after gain correction is 0.37 RGB levels. The uniform
scale is therefore already present in the application's composed framebuffer
before window presentation. The origin remains unresolved; the new logs narrow
the investigation to the render graph or framebuffer output, rather than a
changed capture format or configured HDR exposure.

Against the previous HD/NAP capture `near-11.png`, the same ROI has a
brightness-normalized mean absolute difference of 2.72. This supports that the
Retail material and detail-map inputs affect the rendered planet surface, but
is only a Client-to-Client content comparison. It is not a direct
Retail-versus-Client runtime comparison and does not establish the Retail
`AtmosphereMaterial.Fade` formula or exact visual parity.

## Verification artifacts

- Retail-content overlay: `retail-content-match/application-full/packages/data/retail-atka-v2.nap`
- Corrected encounter-free overlay: `retail-content-match/application-full/packages/data/retail-atka-quiet-v2.nap`
- Active manifest SHA-256: `62735130c7862e8cc7f876a6fef1928e438295cc384b16c7d56d8a1f047a3a5a`
- Retail-content overlay SHA-256: `4b0c6ab590f6c0ec968dabdf476c4714bde3a88b5a5f3b8cd41f30c30c09f09d`
- Corrected encounter-free overlay SHA-256: `ad7252cac2a4cd7b3cf17c1ecff881ad8b2701247b1de8cb5d0edb44dd0d0970`
- Retained capture SHA-256 values are in `retail-content-match/capture-hashes-clean-density.txt` and `capture-hashes-srgb-state.txt`.
- Captures, verification output, logs, package sources and test-only overlays are under
  `Data/NAP/QA/atmosphere-frozen-20261025/retail-content-match/`.

A direct Retail runtime capture remains open: the isolated Wine profile is at
the Retail EULA dialog. No Retail EULA was accepted during this comparison.

## Brightness drift without HDR (2026-10-25)

Captures `retail-match-21.png` and `retail-match-22.png` repeat the same Atka
scene with HDR, Bloom, and SSAO disabled. Both logs confirm those settings are
inactive, AA is None, the backbuffer is RGBA 8/8/8/0, double-buffered, has no
multisample buffers, and has sRGB conversion disabled. Capture 22 is 1.2406x
brighter across the full frame than capture 21; the planet, top-HUD and
bottom-HUD gains are 1.2407, 1.2402 and 1.2407. The gain-corrected full-frame
mean absolute residual is 0.34 RGB levels. The repeatable global scale therefore
also occurs without the HDR tone-map and bloom path; HDR is not its sole cause.
Both active NAP snapshots were verified before launch. Hashes are recorded in
`retail-content-match/capture-hashes-hdr-off.txt`.


## Intro fade caused the capture brightness drift (2026-10-25)

A further pair, `retail-match-23.png` and `retail-match-24.png`, logs the
SpaceGameplay fade state at the capture point. Both runs had HDR, Bloom and SSAO
disabled. Capture 23 was still fading in with black-overlay alpha 0.889362;
capture 24 was at 0.671121. Their scene and camera transforms are effectively
the same, and the measured whole-frame gain from 23 to 24 is 3.1533 with a
brightness-normalized mean absolute residual of 0.77 RGB levels. The fade alpha
fully explains the direction and near-uniform nature of the brightness drift:
the capture was taken while the whole viewport was being tinted black. The
120-frame delay did not guarantee fade completion because frame count is not a
wall-clock duration, particularly while the renderer is starting up.

Patch 2589 makes the standalone space-frame capture wait until the state fade
has completed, then retains the 120-frame settling delay. It also records the
fade parameters in capture diagnostics so future captures can verify this gate.
With the capture gate enabled, `retail-match-25.png` and `retail-match-26.png`
were both captured with `active=False` and `overlayAlpha=0`. Their fitted
whole-frame RGB MAE is 0.0201 levels (2.018% of pixels differ). In the
planet-region ROI, RGB MAE is 0.0028 (0.596% of pixels differ); in the
plume-core crop (x=750..1019, y=430..569), RGB MAE is 0.0063 (1.746% of
pixels differ). The close repeat confirms that waiting for fade completion
removes the previously measured whole-frame brightness drift for this repeated
NAP scene. These figures are raw pairwise image differences; they do not
compare against a Retail-rendered frame.

The regression pair's SHA-256 values are in
`retail-content-match/capture-hashes-fade-state.txt`; the post-fix pair is in
`retail-content-match/capture-hashes-fade-gate.txt`. Active NAP snapshots were
verified before all four runs.
