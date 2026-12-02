# SDL_GPU live render-context offscreen run

The Release `--sdl-gpu-context-smoke` ran on 2026-11-01 through the engine's
`SDLGpuVulkan` `IRenderContext` using SDL's offscreen video driver and Vulkan
Lavapipe. This uses the actual renderer context, not the lower-level
`SDL3GpuSmoke` drawing helpers.

At 96×64, solid and textured `Renderer2D` output, all four texture quadrants,
and regular/bold-italic rich text passed readback. After resizing to 128×80,
the HDR scene, Bloom, ACES, SSAO and SMAA checks passed. The SSAO depth fixture
read red 10 at the near-plane edge and 40 inside the same plane. Text coverage
was 26 white and 67 lime pixels.

The offscreen video driver cannot minimize a window. The optional
`LANCER_SDL_GPU_CONTEXT_SKIP_MINIMIZE=1` mode skipped only minimize/restore and
continued through resize and the full renderer checks. Window lifecycle remains
covered by the separate X11 SDL3/Vulkan and SDL2/OpenGL runs documented in the
renderer roadmap.

```sh
LANCER_SDL_GPU_CONTEXT_SKIP_MINIMIZE=1 \
SDL_VIDEODRIVER=offscreen \
VK_ICD_FILENAMES=/usr/share/vulkan/icd.d/lvp_icd.json \
SDL_GPU_DRIVER=vulkan \
DOTNET_ROOT=/opt/dotnet-10 DOTNET_ROOT_X64=/opt/dotnet-10 \
LD_LIBRARY_PATH="$PWD/bin/natives/x64:$PWD/bin/natives${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}" \
src/lancer/bin/Release/net10.0/lancer --sdl-gpu-context-smoke
```

The run exited 0. Lavapipe is a software Vulkan driver; this verifies pipeline
execution and readback but makes no hardware performance or retail asset parity
claim. The Client Release build completed with zero errors and zero warnings.
