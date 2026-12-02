# SDL_GPU Material-State Runtime Fix (2026-11-01)

## Diagnosis

The first production draw trace showed hundreds of opaque and transparent 3D
submissions using `Shader2D.bin[0]`. Comparing `SDL3GpuVertexBuffer.Draw` with
the OpenGL implementation showed that OpenGL applies `RenderContext` state
before every draw, while SDL_GPU dispatched the draw without applying the
latest material shader and state. Patch 2856 adds that apply call to all four
SDL_GPU vertex-buffer draw paths.

Once the intended shaders were active, SDL_GPU exposed missing descriptors for
samplers that OpenGL tolerated as unbound: legacy Basic material variants keep
both Et and Bt sampler bindings reflected, and the particle shader keeps its
scene-depth sampler even when soft particles are inactive. Patch 2857 binds both
legacy Basic slots for TEX2 variants. Patch 2860 uses the primary particle
texture as the unused depth-slot fallback when the soft-particle depth texture
is absent. Patch 2859 keeps binding failures attributable to a shader stage and
source binding.

## Runtime evidence

- Release client build: 22 projects, 0 errors, 120 existing warnings.
- `scripts/verify-lancer-nexus-overlay.py`: 1422 files matched a clean patch
  reconstruction.
- Before each runtime launch, `Nexus.Packaging.Cli verify-active` passed for
  `Data/NAP/.runtime-test-stage/bloom-framegraph-20261031/application`. The NAP
  payloads remained the active package inputs from `Data/NAP/`.
- SDL3/Vulkan launch with `LANCER_SDL_GPU_TRACE_DRAWS=1` remained alive through
  a 35-second menu observation and then entered playable Hi02 with
  `--new-game --invulnerable=on --pause-after-space-load`. The Hi02 trace
  recorded up to 1,098 draws and more than 20 shader variants, including Basic,
  DetailMap, IllumDetailMap, Atmosphere, Nebula, Particle, ParticleBeam,
  Billboard, AsteroidBand and SunRadial. The deterministic frame capture
  reports `fade active=False`; the desktop capture shows the lit planet, player
  ship, HUD, nebula and traffic. The SDL3 run was manually stopped after
  observation, without a renderer error.
- Captured 1920x1080 main-menu frame:
  `Data/NAP/QA/sdlgpu-basic-sampler-fix-20261101/sdlgpu-renderer-current.png`.
  The starfield, nebula, star, planet surface and menu are visible.
- Captured 1920x1080 Hi02 desktop frame:
  `Data/NAP/QA/sdlgpu-space-frame-20261101/desktop-current.png`. The internal
  deterministic frame readback and full draw trace are beside it.
- Run log:
  `Data/NAP/QA/sdlgpu-space-frame-20261101/runtime.log`.

The process was stopped by the 35-second timeout after observation, so exit
code 124 on the menu observation is expected and is not a runtime crash. The
Hi02 SDL3/Vulkan space frame is now visibly rendered, resolving the previous
black-frame reproduction for this scene. A same-config OpenGL run was attempted
after its own `verify-active`, but crashed on `GL_INVALID_OPERATION in
glDrawElements` before a comparable capture; its log is at
`Data/NAP/QA/sdlgpu-space-frame-opengl-20261101/runtime.log`. Additional Retail
scenes, a valid backend comparison and other GPU drivers remain open.
