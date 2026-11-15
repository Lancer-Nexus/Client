# SDL_GPU uniform binding map smoke (2026-10-31)

Patch 2746 maps original HLSL uniform-buffer bindings to compact SDL_GPU push
slots for the supported production PBR shader variants. The PBR diagnostic
prints the resolved maps while creating the shaders, then performs its normal
draw and readback checks.

Command:

```sh
LD_LIBRARY_PATH=/home/masterbee/.steam/debian-installation/steamrt64 \
  dotnet src/lancer/bin/Release/net10.0/lancer.dll --sdl-gpu-smoke
```

Mesa/Vulkan resolved the vertex bindings `0->0, 1->1, 4->2`. The standard
fragment variant resolved `2->0, 3->1, 6->2`; the shadow variant added
`7->3`. The SDL_GPU smoke passed its synthetic FVF3 draw, production PBR HDR
and LDR readbacks, shadow checks, and deferred resource-retirement fence.

The Release build succeeded across 22 projects with 0 errors and 169 warnings.
The binding map rejects noncompact or duplicate slots and shader stages that
require more than SDL_GPU's four push-uniform slots. Other shaders can still be
parsed for catalog audits; shaders above that limit need block aggregation or
another upload design before they can run in the SDL_GPU backend. This smoke
does not route the live game renderer through SDL_GPU or validate NAP assets.


The follow-up `--sdl-gpu-pbr-alpha-shadow-smoke` also passed with pushes addressed through original bindings. Its DEPTH_ONLY fragment UBO (`3->0`) received the PBR payload in slot 0; the shadow variant used binding `7->3` for shadow parameters. The split-alpha readback retained transparent depth `1.000` and opaque depth `0.500`, then passed the visible-shadow and shadowed-PBR pixel checks.
