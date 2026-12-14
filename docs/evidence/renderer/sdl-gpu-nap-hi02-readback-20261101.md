# SDL_GPU NAP Hi02 runtime and screenshot readback (2026-11-01)

The existing NAP-only client profile under
`Data/NAP/QA/sdlgpu-space-frame-20261101/client.ini` points to the application
snapshot at
`Data/NAP/.runtime-test-stage/bloom-framegraph-20261031/application`. The
active manifest was verified with `Nexus.Packaging.Cli verify-active` before
each launch. The package and QA inputs remain under `Data/NAP/`.

## Shader bundle rebuild dependency

The first SDL_GPU/Vulkan run aborted while constructing the Debug overlay with
`Size-aware SDL_GPU uniform blocks require version-3 shader metadata`. The
engine project had newer shader bundles, but Base's embedded bundles predated
the shader compiler metadata and were still stale. `Shader.targets` tracked
shader source dependencies but not the local compiler toolchain. Patch 2876 now
includes the compiler output directory and available DXC binary as incremental
inputs. Rebuilding `LibreLancer.Base` regenerated its bundles without changing
shader source files. The subsequent Debug client build completed 22 projects
with zero errors.

The failing run is preserved in
`Data/NAP/QA/sdlgpu-space-frame-20261101/runtime-2875-sdlgpu-hi02.log`.
The fixed run reached `Entering system Hi02` and paused after loading in
`runtime-2876-sdlgpu-hi02.log`.

## Backend-specific screenshot row order

A deterministic 1920×1080 screenshot was captured after the corrected SDL_GPU
run entered Hi02. The initial PNG appeared vertically inverted relative to the
OpenGL capture. The live scene itself was not upside down: OpenGL `ReadPixels`
returns bottom-up rows, while the SDL_GPU presentation target readback returns
top-down rows. The screenshot writer had always flipped rows. Patch 2877 exposes
the row order through `RenderContext` and flips only bottom-up readbacks.

The corrected image
[`runtime-2877-sdlgpu-hi02.png`](../../../../Data/NAP/QA/sdlgpu-space-frame-20261101/runtime-2877-sdlgpu-hi02.png)
shows the HUD in its expected arrangement: navigation display at the top,
target list at bottom left, and equipment panel at bottom right. Its paired
runtime log is
[`runtime-2877-sdlgpu-hi02.log`](../../../../Data/NAP/QA/sdlgpu-space-frame-20261101/runtime-2877-sdlgpu-hi02.log).
The earlier vertically flipped capture is retained as
`Data/NAP/QA/sdlgpu-space-frame-20261101/runtime-2876-sdlgpu-hi02.png`.

This confirms a full NAP-backed Hi02 frame on SDL3/Vulkan and the screenshot
readback orientation. It is not a pixel-matched OpenGL/Vulkan quality A/B and
does not complete retail material, feature, GPU-driver, or platform parity.
