# SDL_GPU combined sampler binding check (2026-10-31)

## Cause and change

The Vulkan renderer received HLSL textures and samplers as separate SPIR-V
resources. SDL_GPU's fragment sampler API binds texture/sampler pairs, so valid
uploads and draw calls still sampled as zero. The Copy and Smoke shaders now
compile to a single `SampledImage` descriptor per texture/sampler pair.

The PBR fragment shader uses the same representation for its paired material
maps and shadow-depth map. Its environment diffuse map previously reused the
environment sampler bound at a different descriptor index; DXC cannot legalize
that as one combined descriptor. It now has a matching sampler at binding 7.

## Verification

- `python3 scripts/verify-lancer-nexus-overlay.py`: passed, 1,360 overlay files
  reconstructed from the patch series.
- Release `lancer` build after patch 2772: passed with 0 errors. The SDL_GPU
  upload smoke passed after vertex, index, and storage-buffer initialization
  was routed through the reusable `SDL3GpuBuffer.CreateUploaded` path.
- Release client build with `EnableClusterIntegration=true`: passed, 22 projects,
  no errors.
- Vulkan smoke under the SteamRT4 SDL3 runtime: passed with
  `LANCER_SDL_GPU_COPY_TEXTURE_CONTROL=1`. The uploaded RGBA fixture reads back
  as `(204,153,0,255)` and the ACES copy result as `(192,172,0,255)`.
- The same smoke reports PBR variants 512 and 768 with three and four combined
  sampled-image descriptors. The production PBR fixture readback is
  `(200,150,0,255)` and its HDR/LDR color-space check passes.
- The expanded production pipeline audit initially found 24 separate-image
  and 12 separate-sampler descriptors across the three SMAA bundles. Patch
  2771 gives each SMAA pass its own paired sampler layout. The rebuilt Vulkan
  audit creates/releases 3,516 variants across 27 game and 11
  `LibreLancer.Base` bundles and now reports zero separate-image and
  separate-sampler descriptors. This checks metadata and pipeline creation;
  it does not submit per-variant binds or draws.
- Patch 2768 applies the combined binding annotation to the remaining paired
  renderer resources in Basic, detail-map, atmosphere, particle, nebula, bloom,
  SSAO, and tonemap shaders. Patch 2771 covers SMAA's edge, weight, and
  neighborhood passes with per-texture samplers. The live `IRenderContext`
  adapter and visual parity for each shader family remain open.
- The default HDR-source smoke failure was traced to the copy vertex shader
  reading UV at location 2 while the FVF layout provides it at location 3.
  Patch 2807 fixes the input location; the ordinary Vulkan smoke now reads the
  expected center `(226,214,230,255)`. Patch 2805 also separates the overlapping
  HDR/fixture readback ranges. Details:
  [HDR copy probe](sdl-gpu-hdr-copy-probe-20261101.md) and
  [HDR target clear/draw A/B](sdl-gpu-hdr-copy-ab-20261101.md).
- This is synthetic Vulkan evidence; no active NAP manifest or retail scene was
  used for this check.
