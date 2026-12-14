# SDL_GPU multisample resolve smoke (2026-11-01)

## Runtime setup

The host did not have a system SDL3 runtime. SDL 3.5.0 at revision `bd9f6ca`
was built under `/tmp/lancer-sdl3-runtime` with its Vulkan GPU driver and X11
video backend enabled. The smoke used that temporary library through
`LD_LIBRARY_PATH`; no SDL runtime files were added to the repository.

## Result

Command:

```sh
SDL_VIDEODRIVER=x11 LD_LIBRARY_PATH=/tmp/lancer-sdl3-runtime-build \
  dotnet src/lancer/bin/Release/net10.0/lancer.dll --sdl-gpu-msaa-smoke
```

The selected SDL_GPU driver was Vulkan with SPIR-V shader support. The smoke
created a 4x multisample pipeline and target, drew the synthetic FVF triangle,
read back the resolved clear and center pixels, blitted the resolve texture to
an acquired swapchain frame, and completed deferred resource retirement. The
process exited with status 0.

The first runtime attempt exposed a missing sampler-slot value in the internal
SDL_GPU test shader bundle, which has no GL-stage texture metadata. Patch 2791
uses the same-numbered texture/sampler slot for this combined-image case. The
smoke then completed successfully.

## Scope

This validates the diagnostic SDL_GPU target, resolve, readback, pipeline and
swapchain-blit path on one Vulkan driver. SDL3Game still creates the OpenGL
render context; this does not verify live game rendering, packaged SDL3
deployment, or `IRenderContext` integration.
