# SDL3 OpenGL lifecycle checkpoint (2026-11-01)

The existing OpenGL render-target resize diagnostic was launched with the SDL3
native library discoverable through the Steam Runtime:

```text
LD_LIBRARY_PATH=/home/masterbee/.steam/debian-installation/steamrt64 \
  dotnet src/lancer/bin/Release/net10.0/lancer.dll --gl-render-target-resize-smoke
```

The log reported `SDL: Using SDL3` and OpenGL 4.6 on Mesa Intel Iris Xe. Window
minimize/restore, drawable resizing, LDR MSAA resolve and HDR ACES readback all
passed. This confirms that SDL3 can run the current OpenGL render-target path on
this Linux host.

The `--gl-render-context-smoke` compares the same four texture quadrants, solid
rectangle and two rich-text spans on SDL3/OpenGL. It uses an MSAA target and
normalizes the pixel lookup for OpenGL's bottom-up `ReadPixels` rows. Both the
96×64 initial readback and 128×80 post-minimize/restore readback passed; the
first measured 26 white and 44 lime glyph pixels, and the resized frame measured
21 white and 44 lime glyph pixels. The initial failed probe sampled OpenGL rows
as if they were top-down. Correcting the probe orientation resolved the apparent
missing texture/text; no renderer change was needed.

The SDL3/Vulkan `--sdl-gpu-context-smoke` was also rerun. Renderer2D solid and
textured draws, rich-text glyphs, minimize/restore, and resized
HDR/Bloom/SSAO/SMAA readback all passed. Pixel evidence is shared by the
SDL3/OpenGL/Vulkan diagnostic but does not constitute retail-scene visual or
performance parity.

SDL3 selection depends on the native `SDL3` library being discoverable. Without
it, `GameConfiguration.SDL()` currently falls back to SDL2. The completed
checkpoint therefore does not establish packaged SDL3 runtime availability on
all supported operating systems.
