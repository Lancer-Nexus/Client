# Bretonia Elite SDL_GPU NAP A/B on RTX 5060 (2026-10-23)

This is a fixed diagnostic draw through the production Freelancer PBR shader
variants on SDL_GPU/Vulkan. It loads the CMP, MAT, diffuse texture and
supplemental Surface maps from the active NAP snapshot, then compares Surface
maps on and off with the same model, camera, GPU and shader build. It does not
run the full game render graph and is not a material-quality acceptance.

## NAP provenance

The active package is `br-elite-renderer-qa-20261019`, sourced only from
`Data/NAP/`. Before both runs, the package size and SHA-256 matched
`active.json`: 111,401,506 bytes and
`8031335a3380a197fe6d53c073aff57a107473544afac81c25e9b55d752e84c2`.
The verified snapshot and archive were copied into
`Data/NAP/QA/legacy-envmaps-rtx5060-20261023/sdl3-selfcontained/packages/`.

## Runs and result

Both runs used the current self-contained SDL3 Linux publish, Steam Linux
Runtime 4, SDL_GPU/Vulkan, NVIDIA PRIME offload, and the GeForce RTX 5060 Laptop
GPU. The draw was `Models/ships/bretonia/br_elite/br_elite.cmp`, part `Root`,
material `B_player01_256`, at 640×360. The real compressed MAT diffuse texture
and NAP BC5 normal plus BC4 roughness and metallic maps were uploaded for the
maps-on pass. Both runs reported 4/4 VMesh coverage probes.

| Surface maps | Production PBR sample | Coverage |
|---|---:|---:|
| On | `(143,147,149,255)` | 4/4 |
| Off | `(178,183,186,255)` | 4/4 |

The captures differ at 44,311 pixels with a channel delta above 2; maximum
channel delta is 230 and RGB RMSE is 42.319390. The captures and full logs are
preserved under `Data/NAP/QA/legacy-envmaps-rtx5060-20261023/newbuild/` as
`br-elite-vmesh-sdl3.ppm`, `br-elite-vmesh-sdl3-off.ppm`,
`br-elite-vmesh-sdl3.log`, and `br-elite-vmesh-sdl3-off.log`.

Capture SHA-256 values:

| Artifact | SHA-256 |
|---|---|
| Surface maps on | `1c5940a460b7a65a6cb44a70b868ceb6eaecfd72413b2b7285b0cef704396d38` |
| Surface maps off | `c8ac2ae57372cd1c8cfac0e886725477b72ce21b75b03ecc609c4c6d4ee8f439` |

## Limits

This confirms the current SDL3/Vulkan path can parse an active NAP package,
upload a real Freelancer VMesh and its compressed diffuse and Surface textures,
execute production PBR variants, and produce a measurable fixed-draw A/B on the
RTX 5060. It does not validate the full CMP assembly, in-game lighting,
environment reflections, scene composition, or visual fidelity against retail.
The diagnostic render has synthetic panels and a normalized camera; full-game
renderer acceptance remains open.
