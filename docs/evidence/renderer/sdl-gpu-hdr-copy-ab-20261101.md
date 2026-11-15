# SDL_GPU HDR target clear/draw A/B (2026-11-01)

The asset-free SDL_GPU/Vulkan smoke now has a clear-only source control. It
keeps the same RGBA16F target, copy pipeline, sampler binding and readback, but
clears the source to `(1.6,1.2,1.774,1.0)` and skips the source geometry draw.

| Source mode | HDR source center | Copy output center | Result |
|---|---:|---:|---|
| Clear only (`LANCER_SDL_GPU_HDR_CLEAR_SOURCE_CONTROL=1`) | `(1.600,1.199,1.773,1.000)` | `(226,214,230,255)` | Pass |
| Production smoke geometry | `(1.600,1.199,1.774,1.000)` | `(23,118,174,255)` | Fails expected `(226,214,230,255)` |

## Fix

The copy shader's UV input was declared at vertex location 2, but the
Freelancer FVF declaration assigns `Texture1` to location 3. SDL_GPU therefore
received the default `(0,0)` UV and sampled the HDR target's clear corner. The
uniform fixture control concealed this because every texel contained the same
color. `SDLGPUSmoke.vert.hlsl` now reads UV at location 3. With the production
copy shader restored, the ordinary draw smoke reads the expected center
`(226,214,230,255)` and exits successfully.

The clear-only run proves the RGBA16F sample, combined descriptor, copy shader,
ACES conversion and readback work in this setup. The failure depends on the
rendered source content or its interaction with the next sampling pass. This
does not yet identify whether the source draw, render-pass transition, or
sample coordinates cause it. The earlier raw-sample experiment read the low
clear color instead of the drawn center; the production copy shader has been
restored.

Commands:

```sh
LANCER_SDL_GPU_HDR_CLEAR_SOURCE_CONTROL=1 \
  LD_LIBRARY_PATH=/home/masterbee/.steam/debian-installation/steamrt64 \
  dotnet src/lancer/bin/Release/net10.0/lancer.dll --sdl-gpu-smoke
LD_LIBRARY_PATH=/home/masterbee/.steam/debian-installation/steamrt64 \
  dotnet src/lancer/bin/Release/net10.0/lancer.dll --sdl-gpu-smoke
```

The clear-only command and post-fix ordinary command both exit successfully.
The table records the pre-fix ordinary result. Both runs use synthetic data and
no NAP archive.
