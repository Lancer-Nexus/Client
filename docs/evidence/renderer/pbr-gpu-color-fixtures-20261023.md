# Production PBR GPU color fixtures (2026-10-23)

The production PBR shader was exercised through SDL_GPU/Vulkan with an RGBA16F
scene target and a swapchain-format-specific display output. The test uses the
production Freelancer `FVFVertex` declaration and embedded PBR shader variants;
it reads output pixels back from the GPU and fails on unexpected color or blend
results.

## Readbacks

Commands used the built Release client with SDL3 3.4.18 on the local X11 display.
The SDL GPU backend reported `vulkan` and SPIR-V shader support.

| Probe | GPU readback | Result |
|---|---|---|
| `--sdl-gpu-smoke` | Production PBR `(200, 150, 0, 255)`; visible shadow `(127, 100, 52, 255)`; occluded shadow `(0, 0, 0, 255)` | Passed expected production PBR and shadow pixel checks. |
| `--sdl-gpu-pbr-transparency-smoke` | Opaque luma `241`; 50%-opacity luma `120` | Passed source-over blend check over black. |
| `--sdl-gpu-pbr-spotlight-smoke` | In-cone luma `241`; off-cone luma `0` | Passed production spotlight response check. |

The environment requested NVIDIA offload (`__NV_PRIME_RENDER_OFFLOAD=1` and
`__VK_LAYER_NV_optimus=NVIDIA_only`), and the host exposes an NVIDIA GeForce RTX
5060 Laptop GPU with driver 580.196.07. SDL's smoke output reports only its
Vulkan backend, not the selected physical adapter ID; these pixel results are
therefore recorded as an SDL_GPU/Vulkan host run and are not attributed to the
RTX 5060.

## Scope limits

These synthetic fixtures verify production PBR output encoding, alpha blending,
spotlight response and shadow pixels for the active swapchain format. They do
not cover the legacy OpenGL shader family, retail-authored color assumptions,
transparent effects, fog, real material calibration, HDR/LDR image equivalence,
or a fixed in-game scene. Existing CPU transfer tests remain separate from
these GPU readbacks.

The source binary was `bin/librelancer-linux-x64/lancer` (SHA-256
`bd58f4446daff4bde09964437fd85e63800488a1d8c8d9b64cd5ee6272dfc3bb`). Raw
outputs and their checksums are retained under
`Data/NAP/QA/renderer-color-fixtures-20261023/`: `sdl-gpu-smoke.log`,
`pbr-transparency-smoke.log`, `pbr-spotlight-smoke.log`, and `sha256.txt`.
