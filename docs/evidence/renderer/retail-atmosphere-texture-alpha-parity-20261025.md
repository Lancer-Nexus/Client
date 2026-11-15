# Retail atmosphere texture alpha parity — 2026-10-25

## Inputs

The Retail texture library is
`/home/masterbee/Dokumente/FL/DATA/SOLAR/PLANETS/atmosphere.txm`, SHA-256
`922a51bddd9f22009ad251c346d3f742baf7d133b3f7814782d72121a3619ba6`.
The active NAP source is
`Data/NAP/Material/solar/planets/atmosphere.txm`, SHA-256
`a2c5ef40134c07e74f3ed7bb0c73dc002baec95406ccf5fd5221f87c1f197f61`.

Both UTF files contain `Texture library/atmosphere/MIPS` as a DXT5 DDS texture.
Retail is 64x64 with five mip levels; NAP is 256x256 with seven mip levels.
The atmosphere fragment shader samples this texture at `(facingRatio, 0)` and
uses the sampled alpha as part of output alpha (`sample alpha * material Alpha`).

The planet-wide material audit found 39 matching Retail/NAP
`AtmosphereMaterial` nodes. All 39 reference `Dt_name=atmosphere`, use
`Dt_flags=74` (`0x4a`) and set `Fade=1.1`; their `Alpha` and `Scale` values vary.
Thus the compared TXM is the shared atmosphere input for the full matched
planet set, not an Atka-only texture. The raw-node inventory and source hashes
are in
`Data/NAP/QA/atmosphere-frozen-20261025/retail-fade-followup-20261025/planet-atmosphere-material-comparison.json`.

Atka's Retail and NAP `AtmosphereMaterial` nodes both set `Dt_flags=74`
(`0x4a`): `Default` plus `ClampToEdgeU` and `ClampToEdgeV`. The Client's
`RenderMaterial.BindTexture` starts with repeat wrapping, then applies both
clamp flags, so its fixed shader coordinate `v=0` samples a clamped texture edge
rather than blending across a repeated top/bottom seam. The source comparison
checked both edge rows because the texture upload's vertical orientation still
determines which source row corresponds to shader `v=0`.

## Alpha comparison

Both top-level DDS images were decoded as RGBA with Pillow 10.2.0. The NAP
image was downsampled to 64x64 with BOX averaging, then compared against the
Retail top mip over all 4,096 pixels:

- Alpha RMSE: 0.761 on the 0..255 scale.
- Maximum alpha difference: 2.
- Exact alpha matches: 1,875 pixels.
- RGB differences: 348 pixels; all occur where at least one image has alpha
  zero. Among pixels where both alpha values are nonzero, RGB is identical.

The atmosphere MIP payloads were then compared at matching dimensions. The
script extracts each DXT5 mip from the UTF leaf, decodes it with Pillow 10.2.0,
and samples 256 linearly interpolated U positions along both stored edge rows.
The dimensions pair Retail mip 0 with NAP mip 2, through Retail mip 4 with NAP
mip 6. The per-edge alpha RMSE and maximum absolute error (0..255 scale) are:

| Retail / NAP mip | Size | Stored first edge RMSE / max | Stored last edge RMSE / max |
|---|---:|---:|---:|
| 0 / 2 | 64×64 | 1.039 / 3.375 | 0.606 / 1.000 |
| 1 / 3 | 32×32 | 2.686 / 11.250 | 0.946 / 2.875 |
| 2 / 4 | 16×16 | 4.479 / 13.625 | 1.524 / 3.000 |
| 3 / 5 | 8×8 | 12.857 / 33.500 | 3.688 / 8.828 |
| 4 / 6 | 4×4 | 3.000 / 3.000 | 9.882 / 24.781 |

The DDS loader passes stored mip bytes without a vertical row flip, and the
OpenGL DDS path uploads those compressed bytes directly. The Client binds
trilinear filtering by default. Which stored edge matters therefore depends on
backend texture-coordinate orientation; both are reported. The first stored
edge diverges substantially at 16×16 and 8×8, while the last edge is closer at
those sizes but diverges at 4×4. This contradicts the earlier broad conclusion
that the full one-dimensional alpha profile agrees to within one level: that
statement applied only to a top-level downsample, not the stored lower MIPs.

The NAP top mip still approximates Retail closely after downsampling. This
supports the high-resolution alpha source, but not the full distance-dependent
lookup. Lower-mip differences are a concrete candidate for visible divergence
when the planet is small on screen and the sampler selects coarser levels. The
edge analysis also sampled RGBA after linear interpolation. Raw RGB RMSE reaches
101.842 at the 64×64 stored last edge, but its linearized RGB multiplied by
alpha has RMSE 0.608 on that same edge. Across the 64×64 and 32×32 pairs,
alpha-weighted linear RGB RMSE is at most 2.689/255. At 16×16 through 4×4,
stored-edge RGB is either
identical or its alpha-weighted contribution tracks the alpha difference
closely. The large raw RGB differences therefore do not indicate a comparable
colored fringe under source-over blending; the measured lower-mip concern is
the alpha profile. These are sampled texture inputs before GPU lighting, not
rendered pixel differences. The reproducible extraction script and output are
`Data/NAP/QA/atmosphere-frozen-20261025/retail-fade-followup-20261025/compare-atmosphere-mip-profiles.py`
and `atmosphere-mip-profile-comparison.txt`.

## Scope and remaining gap

The top-level comparison rules out a large change in the high-resolution
source alpha profile, but the stored lower MIPs are not equivalent. The data
comparison does not establish which MIP Retail selects or whether its GPU
sampling matches the Client. Lighting, material opacity, and the material
`Fade` scalar are also unmeasured. Retail's `Fade` constant mapping and shader
equation remain unresolved; no formula is inferred from this asset comparison.
A paired Retail/Client approach capture remains the visual parity gate.

## Current Release distance sweep

To check whether the mip mismatch has a visible consequence in the current
Client, I captured Atka from five points on one approach axis at 10,000,
40,000, 80,000, 160,000 and 320,000 units. Each save was made from the same
`atka-far.fl` template, with only the player Z position changed. The run used
the current Release application and active NAP snapshot, paused after space
load, and captured a 1280x720 first space frame. Reproduction script, saves,
logs, PNGs, and SHA-256 lists are in
`Data/NAP/QA/atmosphere-frozen-20261025/atmosphere-mip-distance-sweep-20261025/`.

Atka's blue-violet limb remains visible at the farther distances, shrinking
with the planet; the 10,000-unit view shows the full shell. This confirms the
current NAP build renders the approach effect over a broad range, but it does
not identify the selected GPU mip or measure parity against Retail. It is
therefore not evidence that the lower-mip mismatch causes a visible defect.
The captures also show the known NAP-only nearby traffic/population content,
so only the planet region is relevant to this observation. The active manifest
hash was identical before and after the sweep for both application copies:
`3ab8e3b80092665679e8838e56c78c7113894ee4cddc11d77db1244fa1788d61`; every
archive and active manifest passed the packaging CLI verifier.

The most useful visual anchors are
[`10,000 units`](../../../../Data/NAP/QA/atmosphere-frozen-20261025/atmosphere-mip-distance-sweep-20261025/atka-10000u.png),
[`80,000 units`](../../../../Data/NAP/QA/atmosphere-frozen-20261025/atmosphere-mip-distance-sweep-20261025/atka-80000u.png),
and
[`320,000 units`](../../../../Data/NAP/QA/atmosphere-frozen-20261025/atmosphere-mip-distance-sweep-20261025/atka-320000u.png).
The run is repeatable with `run-distance-sweep.sh`; Retail comparison and
GPU-level mip instrumentation remain open.

## Controlled Atka asset A/B across approach distances (2026-10-25)

A NAP-only Release A/B now replaces only
`solar/planets/atmosphere.txm`: one clone mounts the exact Retail TXM staged
under `Data/NAP/QA/retail-atmosphere-reference-20261025/`, and the control
clone mounts the active NAP TXM. The QA packages were built from input folders
under `Data/NAP/QA/` and `Data/NAP/`; both archives and each active app/data
manifest passed the packaging verifier before and after capture. The manifest
hashes did not change during the six runs. App and data snapshots are private
QA clones; no production NAP archive or manifest was changed.

The three pairs use the same Release build, 1280x720 renderer configuration,
save template and Atka approach axis. Ship, camera and Atka transforms match
within each pair; the fade is complete at capture and HDR, Bloom and SSAO are
active. The Atka-centered disk mask uses estimated projected radii of 145, 18
and 5 pixels at 10,000, 80,000 and 320,000 units. Raw comparison results:

| Distance | Disk RGB MAE | Disk pixels changed | Limb-band RGB MAE | Full-frame RGB MAE |
|---:|---:|---:|---:|---:|
| 10,000 | 1.88862 | 65.964% | 0.10428 | 0.58900 |
| 80,000 | 3.13974 | 71.655% | 0.39797 | 0.24623 |
| 320,000 | 2.54733 | 67.901% | 0.72404 | 0.08955 |

The selected texture has a measurable effect on the Client's Atka output at
all three distances. At 10,000 units the two restores had 49 and 46 world
objects, so full-frame variation is not attributable only to the texture; the
reported disk mask focuses the comparison around Atka. Mask geometry, pixel
metrics, QA package hashes, manifests, saves, PNGs and runtime logs are
preserved in
[`planet-atmosphere-texture-ab-20261025`](../../../../Data/NAP/QA/atmosphere-frozen-20261025/planet-atmosphere-texture-ab-20261025/README.md).
The reproducible Pillow comparator is in that directory.

This is a Client-to-Client asset comparison. It establishes that the atmosphere
TXM changes the rendered pixels, but it does not show which output is closer to
Retail, which mip Retail selects, or the behavior of `AtmosphereMaterial.Fade`.
A matched Retail/Client runtime capture remains necessary before changing the
canonical NAP texture or the shader.

## Client shader equation anchor (2026-10-25)

The current `Atmosphere.frag.hlsl` computes
`facingRatio = clamp(dot(normalize(V), normalize(N)), 0, 1)`, samples the
atmosphere texture at `(facingRatio, 0)`, linearizes the sampled RGB, and
multiplies it by the material lighting term. The output alpha is the sampled
texture alpha multiplied by `Oc`, where `AtmosphereMaterial.Use` sets
`Oc = Alpha * OpacityMultiplier`. `Fade` is uploaded in the uniform block but is
not read by the fragment shader. These source facts make the Client's current
curve explicit; they do not identify Retail's curve or prove that its sampler,
lighting, or blend state matches. The source references are
[`Atmosphere.frag.hlsl`](../../../src/LibreLancer/Shaders/Atmosphere.frag.hlsl)
and [`AtmosphereMaterial.cs`](../../../src/LibreLancer/Render/Materials/AtmosphereMaterial.cs).

## Blend-state comparison (2026-10-25)

Retail `shading.dll` function `FUN_06eb2b40` applies render-state pairs through
the material device interface. The table at `0x06ed1100` supplies state IDs 19
and 20 with values 5 and 6. Under the D3D9 state enums used by this renderer,
these are `SRCBLEND=SRCALPHA` and `DESTBLEND=INVSRCALPHA`. The Client's
`BlendMode.Normal` uses the same source-alpha and inverse-source-alpha factors
for RGB, so the known color blend equation matches.

The Client OpenGL backend uses `BlendFuncSeparate`: alpha is accumulated with
`ONE` and `ONE_MINUS_SRC_ALPHA`, while the Retail material function does not
set separate-alpha blend states. This function alone cannot establish whether
Retail inherits a global separate-alpha state or what alpha equation the
complete scene pass uses. Similarly, the Client explicitly enables depth
testing, while this Retail material routine sets zero Z-bias but does not set
Z-enable; the enclosing Retail pass state remains unknown. These observations
show matching RGB blend factors, not full blend/depth-state parity. Retail
exports: `shading-atmosphere-render-method.md` and
`shading-constant-table-1100.md` under
`/home/masterbee/Dokumente/FL/reverse-engineering/librelancer/exports/2026-10-19-atmosphere/`.
Client references: [`AtmosphereMaterial.cs`](../../../src/LibreLancer/Render/Materials/AtmosphereMaterial.cs),
[`BlendMode.cs`](../../../src/LibreLancer.Base/Graphics/BlendMode.cs), and
[`GLRenderContext.cs`](../../../src/LibreLancer.Base/Graphics/Backends/OpenGL/GLRenderContext.cs).
