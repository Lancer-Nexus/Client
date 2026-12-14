# SDL3 OpenGL / SDL_GPU context probe comparison (2026-11-01)

## Scope and setup

The Release binary ran the same `SdlGpuContextSmoke` fixture through the shared
`GameConfiguration`/`IRenderContext` path. The fixture draws a solid green quad,
a 4×4 four-color texture, and white/lime rich text at 96×64, then resizes to
128×80 and repeats the probe. Both runs skipped only minimize/restore because
the requested comparison was about rendering output.

Commands used the same X11 display and bundled SDL3 runtime:

```sh
env LANCER_SDL_GPU_CONTEXT_SKIP_MINIMIZE=1 SDL_VIDEODRIVER=x11 \
  DOTNET_ROOT=/opt/dotnet-10 DOTNET_ROOT_X64=/opt/dotnet-10 \
  LD_LIBRARY_PATH="$PWD/bin/natives/x64:$PWD/bin/natives${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}" \
  src/lancer/bin/Release/net10.0/lancer --gl-render-context-smoke

env LANCER_SDL_GPU_CONTEXT_SKIP_MINIMIZE=1 SDL_VIDEODRIVER=x11 \
  SDL_GPU_DRIVER=vulkan DOTNET_ROOT=/opt/dotnet-10 DOTNET_ROOT_X64=/opt/dotnet-10 \
  LD_LIBRARY_PATH="$PWD/bin/natives/x64:$PWD/bin/natives${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}" \
  src/lancer/bin/Release/net10.0/lancer --sdl-gpu-context-smoke
```

The OpenGL probe passed on Mesa 25.2.8 / Intel Iris Xe and again on NVIDIA
GeForce RTX 5060 Laptop GPU, driver 580.196.07. SDL_GPU selected Vulkan and
passed on the same X11 display; that run did not log its Vulkan adapter, so GPU
identity is unknown.

## Readback results

At 96×64, all three backend/driver runs returned the same sampled values:
opaque green `(0,255,0,255)` at center; red, green, blue and white at the four
texture quadrants; and 26 white plus 44 lime glyph pixels. These are exact
probe matches, not a whole-frame pixel-difference metric. The OpenGL target used
MSAA 2× while SDL_GPU used SMAA Low, so even this frame does not establish full
antialiasing parity.

At 128×80, OpenGL passed on both tested GPUs with a green center `(0,255,0,255)`
and exact texture quadrants. SDL_GPU/Vulkan passed the same texture probes; its
center was `(0,233,0,255)` after HDR/ACES, with Bloom probe `(0,44,0,255)` and
SSAO edge/interior red values 10/40. The resized frames are deliberately not a
matched image pair: GL renders LDR with MSAA 2×, while the Vulkan fixture enables
HDR, Bloom, SSAO and SMAA and adds a rich-text overlay. Its glyph counts (26
white/67 lime) therefore differ from GL (21/44).

## Offscreen driver observation

The same OpenGL smoke on SDL's offscreen video driver with NVIDIA 580 passed its
96×64 probes but failed at 128×80: the corner and top two texture quadrants
read black while the center and lower quadrants remained correct. Repeating the
smoke on X11 with the same NVIDIA GPU passed both sizes. This isolates the
observed discrepancy to the offscreen run/path; it does not currently identify
a general OpenGL renderer defect. Keep offscreen OpenGL readback behavior as a
separate follow-up if that driver is a supported validation target.

## Remaining parity work

This fixture contains no Freelancer assets. It does not compare culling, depth
conventions, alpha test, transparent sorting, material shaders, particle/beam
scenes, sRGB output, or retail UI. The Vulkan adapter was not identified and
there is no matched PBR/NAP image pair. Those checks remain open in the renderer
plan.
