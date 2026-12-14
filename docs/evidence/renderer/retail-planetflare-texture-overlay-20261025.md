# Retail `planetflare` texture in atmosphereburn — 2026-10-25

## Asset comparison

Retail `Effects/fx/space/atmosphereburn.ale` and the selected NAP copy are
byte-identical (SHA-256
`237ce6a468b284b1c5368a9d8a8ee3c42f35877237a26d6e4061f0998996f8ed`). Its
`FxBasicAppearance` node uses `BasicApp_TexName=planetflare`. The referenced
texture differs:

| Input | SHA-256 | Top mip |
|---|---|---|
| Retail `FX/planetflare.txm` | `34f56a02d85ed3966c1021430f476788156af2cc943f7a86cf5ec3bc716c3c65` | 64×64 TGA32 |
| Selected NAP `Material/fx/planetflare.txm` | `51c419e54350867cf0a27edb31b270d92b30a009ec1c5b2369a83e114e4b6eb7` | 256×256 TGA32 |

The Retail TXM has one explicit `MIP0`; NAP supplies `MIP0` (256×256),
`MIP1` (128×128) and `MIP2` (64×64). Comparing Retail `MIP0` to NAP `MIP2`
at matching 64×64 dimensions gives per-channel RGBA MAE `(25.2126, 21.5278,
10.9265, 1.4604)` on the 0..255 scale. Thus NAP's matching-size mip is also
visibly different in RGB, while alpha remains close. This input comparison
does not determine which level each renderer samples.

## Client TXM load path

`TxmFile` enables its TGA-mip path when a texture node has multiple children
and includes `MIP0`. `TextureData.Initialize` creates the base texture with mip
allocation in that case, then uploads each explicit `MIPn` at its numbered
level. The OpenGL `Texture2D` path advances the maximum available level as
those levels are uploaded. NAP therefore exposes levels 0–2 to sampling. For
textures with multiple levels, the OpenGL backend uses the configured mip
filter; for a one-level texture it falls back to linear or nearest filtering.
Retail's one-child MIP0 is loaded without an explicit mip chain, and Retail's
own generated-mip behavior is not established.

The first live A/B replaced the complete TXM, changing pixel content, mip
availability and OpenGL minification filtering together. A follow-up used two
QA-only variants: Retail pixels resampled into the same 256/128/64 three-level
chain as NAP, and the original NAP pixels with MIP1/MIP2 removed. Those captures
used equal ship/camera coordinates, but had different particle layouts and
dropped 22–23 stale ticks. The old 120-render-frame trigger did not control
particle age. Patch 2589 now waits for the gameplay fade to finish before that
fixed particle settling interval, and freezes camera and render time for the
first space-frame capture.

For standalone particle captures, `--capture-space-frame` now pauses the local
simulation after startup, seeds each effect's random stream from its nickname
and initial position, then advances particle render updates 120 times at 1/60s
before freezing the render clock and camera. `world.RenderUpdate(0)` continues
so renderers can prepare their final buffers without advancing time. The capture
waits for GPU readback and the completed PNG write before resuming the local
simulation; multiplayer behavior is unchanged. Dynamic world population can
still differ between standalone restores, so whole-frame hashes need not match.

This is the atmosphere-burn particle texture, separate from the planet-shell
`atmosphere.txm` and the `AtmosphereMaterial.Fade` parameter.

## NAP-only overlay comparison

The Retail texture was staged under `Data/NAP/QA/` and packed as a one-entry
NAP overlay at `fx/planetflare.txm`. It was mounted after `material` with the
explicit manifest override. The overlay archive SHA-256 is
`706622abcf85e3211e22e5fa9ff55b637a86acfd68071143498583584850c9c4`.
The same Release build and save launched with the baseline and overlay; both
active manifests and their NAP archives passed verification before launch.

The original follow-up pair had different particle arrangements and dropped
stale ticks. A new controlled trio was captured with the current Release build:

- `runs/retail-content-same-mips/internal.png`: Retail pixels resampled into
  the NAP 256/128/64 three-level chain.
- `runs/nap-content-same-mips/internal.png`: original NAP pixels with the same
  three-level chain; this isolates texture pixels from mip count.
- `runs/nap-base-only/internal.png`: original NAP MIP0 only; compared with the
  preceding run, this isolates the explicit mip chain.

All three images are valid 1280×720 PNGs. Each run log records the standalone
pause, 120 fixed particle render updates, identical ship/camera/Atka transform
diagnostics, and actual 1280×720 readback. In two Retail-texture repeats the
plume-core crop `(750,430)-(1020,570)` is pixel-identical even though traffic
outside it makes whole-frame hashes differ. Comparing the first repeat to the
two controls in that crop gives:

| Comparison | RGB MAE (0..255) | Changed pixels | Maximum channel delta |
|---|---:|---:|---:|
| Retail pixels vs NAP pixels, same three MIPs | 1.0331 | 69.823% | 10 |
| NAP three MIPs vs NAP MIP0 only | 0.3211 | 56.971% | 3 |

This supports a bounded Client-side observation: in this plume crop, changing
texture pixels has a larger measurable effect than changing explicit MIP
availability. The absolute deltas are small, and the result does not identify
Retail's filtering behavior or establish full-frame/renderer parity. No
canonical NAP asset was replaced. Direct Retail runtime comparison remains open;
the Retail client remains stopped at its EULA dialog.

Reproduction instructions, active-manifest hashes and captures are in
[`Data/NAP/QA/atmosphere-frozen-20261025/retail-atmosphere-burn-20261025/planetflare-retail-overlay/README.md`](../../../../Data/NAP/QA/atmosphere-frozen-20261025/retail-atmosphere-burn-20261025/planetflare-retail-overlay/README.md).
