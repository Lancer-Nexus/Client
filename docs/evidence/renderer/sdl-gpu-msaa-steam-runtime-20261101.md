# SDL_GPU MSAA smoke on Steam Runtime SDL3 (2026-11-01)

The Release `lancer` diagnostic ran with the installed Steam Runtime SDL3 and
selected the Vulkan driver with SPIR-V shader support. It used only synthetic
FVF/PBR fixtures and did not read or package any game-data files.

Command:

```sh
LD_LIBRARY_PATH=/home/masterbee/.steam/debian-installation/steamrt64 \
  dotnet src/lancer/bin/Release/net10.0/lancer.dll --sdl-gpu-msaa-smoke
```

The 4x multisample triangle rendered, resolve clear and center-pixel readback
matched, the resolved color texture blitted to an acquired swapchain image, and
the deferred retirement fence completed. The process exited with status 0.

This confirms the SDL_GPU Vulkan diagnostic path on the installed runtime. It
does not exercise the new `SDL3GpuRenderContext`, launch the game client, or
establish retail image parity. `Data/NAP` contained no `.nap` archives when this
run was performed.
