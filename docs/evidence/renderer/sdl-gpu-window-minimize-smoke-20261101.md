# SDL_GPU minimize, clear and restore smoke (2026-11-01)

The asset-free `lancer --sdl-gpu-context-smoke` ran on the SDL3 Vulkan driver
through the production `RenderContext` path. After the first 96×64 readback, the
test minimized the actual SDL window and waited until SDL reported
`SDL_WINDOW_MINIMIZED`. It then issued a clear and readback while minimized,
restored the window, resized to 128×80 and completed the HDR/Bloom/SSAO/SMAA
frame and pixel assertions.

Observed output:

```text
SDL_GPU minimized window remained drawable at 96x64; clear/readback completed.
SDL_GPU resized HDR/Bloom/SMAA Renderer2D/readback passed at 128x80
```

On this host SDL_GPU still returned a readable 96×64 swapchain image while the
SDL window carried its minimized flag. This verifies the minimize/restore and
post-restore resize lifecycle, but does not exercise the missing-swapchain-image
branch. The separate hidden-window binding smoke covers a non-drawable frame;
this run does not establish that every platform reports minimization the same
way. The diagnostic uses no game-data assets.

Patch 2815 adds the same minimize/clear/readback/restore sequence to the
SDL2/OpenGL render-target resize smoke. SDL2 reported the minimized state at
128×96, completed clear and readback, then restored through the 160×120,
95×71 and 128×96 resize sequence. LDR MSAA edge resolve and HDR ACES readbacks
passed at every target size. The test skips only the minimize-specific section
if the platform does not report the minimized flag within 120 frames; all
resize and render-target checks still run.
