# SDL_GPU uniform-block metadata smoke (2026-10-31)

Patch 2748 adds reflected descriptor set, original binding, and 16-byte-aligned
block size to version-3 shader metadata. The SDL_GPU reader checks the metadata
against each stage's descriptor remaps and reflected uniform-buffer count. The
PBR probe reports sizes and uses a size-aware uniform-block cache to push
payloads by original HLSL binding.

The shader compiler was rebuilt in Debug, then a clean Release client build
regenerated the embedded bundles. The build succeeded across 22 projects with
0 errors and 180 warnings. Runtime checks used the rebuilt Release output:

```sh
LD_LIBRARY_PATH=/home/masterbee/.steam/debian-installation/steamrt64 \
  dotnet src/lancer/bin/Release/net10.0/lancer.dll --sdl-gpu-pbr-alpha-shadow-smoke
LD_LIBRARY_PATH=/home/masterbee/.steam/debian-installation/steamrt64 \
  dotnet src/lancer/bin/Release/net10.0/lancer.dll --sdl-gpu-shader-bundle-audit
```

On Vulkan, the standard PBR variant reported vertex blocks `0/128B, 1/208B,
4/16B` and fragment blocks `2/912B, 3/176B, 6/16B`. The shadow variant also
reported binding `7/160B`; the alpha `DEPTH_ONLY` fragment contained binding
`3/176B`. The alpha-shadow render and its depth/pixel readbacks passed.
The probe uses the same `SDL3GpuUniformBlockSet` planned for a shader adapter:
blocks start zeroed at their reflected sizes, partial updates preserve trailing
bytes, and declared blocks are pushed at their compact stage slots.

The production shader audit passed all 27 bundles and 3,496 variants: every
variant had validated SDL_GPU maps and uniform-block metadata, with no legacy or
empty entries. This validates shader metadata and the diagnostic PBR draw, not
the live game renderer or NAP asset rendering. Older version-2 bundles remain
readable; they do not carry block-size metadata and cannot use the generic
size-aware SDL_GPU uniform path until recompiled.


Patch 2750 adds `SDL3GpuShader`, which implements `IShader`, owns the vertex/fragment SDL_GPU shader handles through the queue retirement wrapper, caches blocks at reflected sizes, and exposes `PushUniforms` for draw recording. The production PBR probe now creates and uses this adapter for its standard, shadow and `DEPTH_ONLY` variants. The same alpha/depth/color readbacks passed, and shader handles retired through the queue before device shutdown. The adapter is not yet installed in the live `RenderContext`.
