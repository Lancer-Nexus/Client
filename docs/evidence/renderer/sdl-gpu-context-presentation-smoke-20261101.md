# Live SDL_GPU context presentation smoke (2026-11-01)

The asset-free `lancer --sdl-gpu-context-smoke` command selected the live
`SDL3GpuRenderContext` through the shared `GameConfiguration` path. It
initialized `RenderContext`, rendered two `SMAALow` frames at different window
sizes, exercised HDR tone mapping, Bloom and SSAO on the resized frame, and
captured pixels through `Game.ScreenshotSave`.

Command:

```sh
LD_LIBRARY_PATH=/home/masterbee/.steam/debian-installation/steamrt64 \
  dotnet src/lancer/bin/Release/net10.0/lancer.dll --sdl-gpu-context-smoke
```

At 96×64, the LDR frame read back opaque green `(0, 255, 0, 255)` at the center,
opaque magenta `(255, 0, 255, 255)` at the corner, and exact red, green, blue,
and white pixels at the four texture-quadrant probes after SMAA. The overlay
contains a regular white `A` and a bold italic lime `B`, built as two
`RichTextTextNode` spans and drawn through `RichTextEngine.RenderText`.

After resize to 128×80, the scene used an HDR target with Bloom enabled
(threshold 0.5, strength 1, radius 2) and SSAO enabled. The sampleable depth
target contains three adjacent depth planes at 0.35, 0.65 and 0.35 against a
depth-1 background. Scissored clears through `RenderContext.ClearDepth(float)`
create the fixture. With diagnostic SSAO radius/strength/bias set to
50/4/0.0001, the near-plane edge pixel reads `(10,47,10)` while an interior
pixel on the same plane reads `(40,52,40)`. The uniform scene color makes that
difference evidence that the SSAO shader responds to neighboring geometry
depth. The HDR green rectangle center maps to `(0,233,0)`; the Bloom probe 20
pixels to its right reads `(0,44,0)`. All four UI texture quadrants remain exact
after postprocessing, and exactly one successful SSAO subpass marker is
observed. The text overlay produces 26 white-glyph and 67 lime-glyph pixels in
its probe regions. The renderer reports `vulkan`; the process exits with status
0. This run maps `Arial` to Arimo through host fontconfig; glyph coverage can
vary with installed fonts.

The OpenGL render-target resize smoke also issues a scissored `ClearDepth(0.5)`
and restores the default clear before checking MSAA and HDR. This exercises the
GL clear entry point and state path, but does not compare GL SSAO pixels.

This validates live context startup, embedded uncompressed DDS byte uploads,
dynamic geometry and state application, 2D texture upload/UV/sampling,
system-font atlas upload, mixed rich-text styles, SMAA edge/weight/neighborhood
passes, an HDR scene draw through Bloom and ACES tone mapping, SSAO darkening at
a synthetic depth discontinuity, resize, screenshot readback and BGRA channel
order on the Steam Runtime SDL3 Vulkan driver. Fullscreen postprocess draws now apply
their requested target and graphics state. SMAA flips the sampled scene's
vertical coordinate so offscreen content retains its expected screen position.
This synthetic run does not establish retail material or UI parity, SSAO tuning
on real meshes, full rich-text formatting or behavior on other Vulkan drivers.
It uses no game-data assets. No retail DATA staging tree or NAP archive is
available under `Data/NAP` for a full client run.
