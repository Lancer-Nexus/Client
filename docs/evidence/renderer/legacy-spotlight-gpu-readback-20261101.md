# Legacy spotlight production shader GPU readback

On 2026-11-01, the Release `--sdl-gpu-pbr-spotlight-smoke` rendered two
spotlight directions through both the embedded production PBR shader and the
embedded production `Basic_FVF` shader. The synthetic FVF triangle faces a point
spotlight at `(0, 0, 1)` with normal `(0, 0, 1)`; the second draw reverses the
spotlight direction and places the fragment outside its cone.

The PBR in-cone/off-cone readbacks were luma 241/0. The legacy `Basic_FVF`
readbacks were luma 357/0, both with alpha 255. The legacy path uses the
production pixel shader and its production lighting/material uniform blocks.
Its spotlight direction check therefore exercises the removed
`dot(normal, Direction)` rejection in the actual shader bundle.

The run used the bundled Linux x64 SDL3 library and Vulkan Lavapipe with SDL's
offscreen video driver:

```sh
SDL_VIDEODRIVER=offscreen \
VK_ICD_FILENAMES=/usr/share/vulkan/icd.d/lvp_icd.json \
SDL_GPU_DRIVER=vulkan \
DOTNET_ROOT=/opt/dotnet-10 DOTNET_ROOT_X64=/opt/dotnet-10 \
LD_LIBRARY_PATH="$PWD/bin/natives/x64:$PWD/bin/natives${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}" \
src/lancer/bin/Release/net10.0/lancer --sdl-gpu-pbr-spotlight-smoke
```

The Release build completed with zero errors. This is a synthetic software-GPU
readback, not a hardware performance result or an Ingame visual acceptance. It
loads the compiled production shader bundle and supplies diagnostic uniforms;
it does not exercise `BasicMaterial.Use()` uniform population, retail spotlight
profiles, or the full Freelancer scene lighting selection.
