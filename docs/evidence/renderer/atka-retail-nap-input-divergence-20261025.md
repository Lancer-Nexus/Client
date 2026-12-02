# Atka Retail and NAP input divergence — 2026-10-25

## Compared inputs

The Retail reference is the local `Freelancer.exe` build with SHA-256
`ea4cb797acb1a31a7841f67200fb022a056af4df7b2f7216f8ae6424cb6d1fe9` and its
Retail data files. NAP uses the active Client package content, assembled from
the HD-era data set. This is an asset/configuration comparison; it is not a
Retail runtime screenshot.

Atka's Retail and NAP `Iw02.ini` entries agree on position
`(-21825, 0, 848)`, `atmosphere_range = 2100`, `burn_color = 255, 222, 160`,
and archetype `planet_ice_blue_2000`. They differ in `spin`: Retail has
`0, 0, 0`; NAP has `0, 0.01, 0`. The engine copies this value to
`ModelRenderer.Spin` and advances it in `ModelRenderer.Update`. Therefore NAP
rotates Atka during ordinary play while Retail leaves it static. The paused
capture time freeze prevents this difference from accumulating during the
current screenshot harness; it does not make normal gameplay equivalent.

The planet geometry is identical: Retail and NAP
`planet_ice_blue_2000.sph` both have SHA-256
`892476262982e176195344ccc5c52b07981c57e1ce64da9645717c51f1927d5d`.
The ice planet materials differ. Retail's `planet_ice_blue.mat` selects
`detailmap_rock01`, and Retail `SolarArch.ini` references
`detailmaps/detailmap_rock01.txm`. NAP's flattened HD material and
`SolarArch.ini` select `detailmap_ice`. This changes planet surface detail and
can affect close-approach screenshots, but does not by itself explain the
atmosphere shell's angular fade.

Although the complete MAT files differ, the `planet_ice_blue_atmosphere` node
is identical field by field in Retail and NAP. Both use `AtmosphereMaterial`,
`Dc=(0.8, 0.9, 1.0)`, `Ac=(1,1,1)`, `Alpha=0.7`, `Fade=1.1`, `Scale=1.025`,
`Dt_name=atmosphere`, and `Dt_flags=74` (`0x4a`). The reproducible UTF subtree
comparison and input hashes are recorded in
[`atka-atmosphere-material-match.txt`](../../../../Data/NAP/QA/atmosphere-frozen-20261025/retail-fade-followup-20261025/atka-atmosphere-material-match.txt).
This rules out different Atka atmosphere MAT values as the cause of a visual
difference; it does not establish shader or GPU sampling parity.

## Planet-wide atmosphere-material comparison

The comparison was extended to every matching planet MAT basename under
Retail `DATA/SOLAR/PLANETS` and `Data/NAP/Material/solar/planets`. All 40 files
exist on both sides. Thirty-nine contain an `AtmosphereMaterial` node; the
Retail and NAP node names and every stored leaf field match byte-for-byte in
all 39. One matched MAT has no atmosphere material on either side. The
reproducible UTF parser is `compare-planet-atmosphere-materials.py`; its JSON
report includes source hashes and every compared raw leaf under
`Data/NAP/QA/atmosphere-frozen-20261025/retail-fade-followup-20261025/`.

This rules out a Retail/NAP planet-MAT field difference for the sampled
atmosphere materials. It does not rule out differences in shared texture
payloads, planet meshes, lighting, render state, or shader behavior, and it
does not establish the Retail meaning of the `Fade` scalar.

The atmosphere texture libraries differ in resolution and mip contents.
Retail's `atmosphere.txm` contains a 64x64 DXT5 texture with five mip levels;
NAP's contains a 256x256 DXT5 texture with seven mip levels. Downsampling the
NAP top mip approximates Retail closely, but a comparison of the stored matching
mip levels finds larger differences in the fixed-edge alpha profile at lower
mips. With the Client's default trilinear filtering, that can affect distant
planet shells. Texture orientation and `Fade` behavior remain open. See
[`retail-atmosphere-texture-alpha-parity-20261025.md`](retail-atmosphere-texture-alpha-parity-20261025.md).

## Interpretation and next comparison

The NAP data is not byte-for-byte the Retail content for Atka. Renderer-only
claims should account for the spin and detail-map differences. To isolate the
atmosphere shader, compare Retail and Client with the same Atka pose and
Retail-derived atmosphere inputs; separately compare the maintained HD/NAP
content as the intended production dataset. No visual shader formula is
inferred from these data differences.

A Retail runtime screenshot was not captured in this audit. The isolated QA
Wine profile reaches the Retail EULA dialog; accepting that agreement requires
user authorization. The copied Retail installation and profile are preserved
under `Data/NAP/QA/retail-atmosphere-reference-20261025/`.

## Source hashes

- Retail `Iw02.ini`: `db4b8b77df87c167041211c906956cd19dd28b6814cf48a87a5cbeae979244ad`
- NAP `Iw02.ini`: `136707dec8616a76c0b4554a731584440ac2ec7088481d612da66d89455c6e59`
- Retail `SolarArch.ini`: `d3b59a8283b7d1844c65299133024236ce7ebba0b42a0d3bbd0c9acfc0b9967b`
- NAP `SolarArch.ini`: `a9a414867b8ce8a24f505d694e995522d59d526891ad8b2dcc4c90a771ad432b`
- Retail `planet_ice_blue.mat`: `8c59e69c92b2e134b3574c9c789173a143faf35189489991c4fefd12bfd1bbbc`
- NAP `planet_ice_blue.mat`: `d4a4062d1f5548cfde92ece2da030598c86404e03d38debfd63c8d0882473d3a`
- Retail `atmosphere.txm`: `922a51bddd9f22009ad251c346d3f742baf7d133b3f7814782d72121a3619ba6`
- NAP `atmosphere.txm`: `a2c5ef40134c07e74f3ed7bb0c73dc002baec95406ccf5fd5221f87c1f197f61`

## Renderer transform cross-check (2026-10-25)

The Atka atmosphere node's identical `Scale=1.025` is applied by the current
Client in `AtmosphereMaterial.Use` as a uniform scale multiplied into the
model world matrix before the normal matrix is calculated. The vertex shader uses the world transform for positions. It computes
`output.N` from the upper 3×3 of `World * View`; this is the normal used by the
fragment shader's atmosphere facing ratio. Separately, the shader computes
`output.normal` using the inverse-transpose `NormalMatrix` for the lighting
path. For Atka's uniform positive scale these transforms preserve the same
normal direction, and the geometry is the same Retail/NAP sphere file. This
source inspection found no concrete Atka-specific scale or normal-transform
discrepancy. It does not establish parity for nonuniformly transformed
atmosphere meshes.

The retained Retail-content captures are still Client renders. Their disk
comparison establishes sensitivity to the selected atmosphere TXM, while the
separate material audit establishes equal Atka atmosphere fields and equal
sphere geometry. Together these isolate the shared atmosphere texture and
renderer implementation as remaining variables, but cannot rank either TXM
against a Retail-rendered frame or establish Retail's shader, mip selection,
normal convention, or `Fade` behavior. No renderer code or canonical texture
change is justified by this evidence alone. A paired Retail/Client capture
with matched pose and pipeline remains the parity check.
