# Production PBR pixel fixtures on RTX 5060 (2026-10-23)

The production SDL_GPU/Vulkan shader fixtures were rerun from the current
Release client through Steam Linux Runtime 4. The runtime wrapper supplies SDL3
3.4.18 and its compatible Vulkan userspace; running the host binary without this
wrapper did not load SDL3. No Freelancer or NAP assets are used by these
synthetic GPU probes.

## Adapter and runtime

`vulkaninfo --summary` inside the same runtime, with
`__NV_PRIME_RENDER_OFFLOAD=1` and `__VK_LAYER_NV_optimus=NVIDIA_only`, reported
NVIDIA GeForce RTX 5060 Laptop GPU, vendor `0x10de`, device `0x2d19`, driver
580.196.7. The renderer smoke output identifies the SDL_GPU backend as Vulkan.
The adapter identity comes from Vulkan device enumeration in the same runtime
environment, not from an adapter field printed by the smoke itself.

The runtime executable was
`/home/masterbee/.steam/debian-installation/steamapps/common/SteamLinuxRuntime_4/run`.
The tested client binary SHA-256 is recorded in
`Data/NAP/QA/renderer-color-fixtures-20261023/rtx5060-sha256.txt`.

## Results

| Probe | GPU readback | Result |
|---|---|---|
| `--sdl-gpu-smoke` | Production PBR `(200,150,0,255)`; visible shadow `(127,100,52,255)`; shadowed sample `(0,0,0,255)` | Passed |
| `--sdl-gpu-smoke` HDR/LDR path | LDR sRGB `(200,150,0)`; HDR linear `(0.5796,0.3057,0.0000)` | Passed, tolerance `0.02` |
| `--sdl-gpu-pbr-transparency-smoke` | Opaque luma `241`; 50%-opacity luma `120` over black | Passed source-over check |
| `--sdl-gpu-pbr-spotlight-smoke` | In-cone luma `241`; out-of-cone luma `0` | Passed |

Each probe used the same client binary, SDL runtime, Vulkan offload variables,
and GPU. Raw logs and SHA-256 values are retained under
`Data/NAP/QA/renderer-color-fixtures-20261023/`.

## Scope limits

These runs verify the synthetic production PBR shader, shadow, color-transfer,
alpha-blend, and spotlight paths on the identified NVIDIA GPU. They do not test
legacy OpenGL shaders, retail-authored materials, transparent effects, or fixed
in-game scenes. Existing CPU color-transfer tests and the separate NAP runtime
captures remain necessary for those paths.
