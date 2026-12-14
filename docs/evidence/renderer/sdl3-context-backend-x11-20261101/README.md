# SDL3 render-context X11 comparison (2026-11-01)

These asset-free runs used the current Release `lancer` apphost and the same
`--*-render-context-smoke` fixtures. No NAP or Freelancer files were read.

## Successful runs

- SDL3/OpenGL on X11 identified Mesa 25.2.8 and Intel Iris Xe. The 96×64
  Renderer2D solid/textured and rich-text readback passed. After a 128×80
  resize, the same four texture quadrants and UI readback passed.
- SDL3/Vulkan on X11 with the default Vulkan loader passed the same initial
  solid/textured and rich-text readback. Its resized 128×80 HDR/Bloom/SSAO/SMAA
  probe passed, including SSAO edge/interior red values 10/40.
- The initial 96×64 center and four quadrant pixels match exactly between the
  OpenGL and Vulkan logs. The two resized paths are not a full pixel A/B:
  Vulkan enables its advanced HDR/postprocess fixture while the OpenGL probe
  does not, and the default Vulkan log does not identify the selected adapter.

## Failed or inconclusive runs

- SDL3/OpenGL with SDL's offscreen video driver produced the NVIDIA GL renderer
  string but failed the resized UI readback (black texture quadrants and
  magenta postprocess sentinel). The same OpenGL smoke passed on the X11
  display, so this offscreen result is not accepted as renderer parity evidence.
- Forcing `/usr/share/vulkan/icd.d/nvidia_icd.json` allowed the initial Vulkan
  readback but did not deliver the requested X11 resize before the smoke's
  frame-count timeout at 96×64. Forcing the Intel Vulkan ICD failed at the same
  resize wait. These runs show that the context/smoke resize needs investigation
  under explicit ICD selection; they do not prove a production game resize bug.
- `nvidia-smi` reported GeForce RTX 5060 Laptop GPU, driver 580.196.07. The
  explicitly selected NVIDIA Vulkan run is associated with that ICD, but it did
  not complete the full context smoke.

Logs are retained next to this report. Commands used the Release apphost with
`DOTNET_ROOT=/opt/dotnet-10`, `DOTNET_ROOT_X64=/opt/dotnet-10`, and
`LD_LIBRARY_PATH=$PWD/bin/natives/x64:$PWD/bin/natives:$LD_LIBRARY_PATH`.
X11 runs set `DISPLAY=:0 SDL_VIDEODRIVER=x11`; Vulkan runs set
`SDL_GPU_DRIVER=vulkan LANCER_SDL_GPU_CONTEXT_SKIP_MINIMIZE=1`. The NVIDIA run
also set `VK_ICD_FILENAMES=/usr/share/vulkan/icd.d/nvidia_icd.json`. The
OpenGL offscreen failure used `SDL_VIDEODRIVER=offscreen` and
`LIBGL_ALWAYS_SOFTWARE=1`.
