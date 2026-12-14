# SDL_GPU graphics-pipeline owner smoke (2026-10-31)

Patch 2751 moves the diagnostic pipeline descriptor into
`SDL3GpuGraphicsPipeline`. The owner creates an immutable pipeline from its
shader handles, vertex layout, target format, depth-test selection and blend
mode. It retires the native pipeline through `SDL3GpuWorkQueue` after the last
submitted use.

Command:

```sh
LD_LIBRARY_PATH=/home/masterbee/.steam/debian-installation/steamrt64 \
  dotnet src/lancer/bin/Release/net10.0/lancer.dll --sdl-gpu-pbr-alpha-shadow-smoke
```

The Vulkan PBR run created the scene, copy, standard PBR, shadow PBR and
alpha-caster pipelines through the new owner. Production PBR color, shadow and
alpha-depth readbacks passed, and deferred resource retirement completed before
device release.

The owner currently covers the diagnostic triangle-list state: one color
target, one sample and optional D32 depth. Patch 2752 translates the renderer's
blend factors, color write mask, depth function/write, culling, wireframe and
polygon offset into pipeline descriptors. Stencil-enabled states are rejected
as unsupported. Patch 2753 adds a render-thread cache keyed by both shader
handles, target format, translated state and a copied, structural vertex
layout. The diagnostic requests pipelines through it and checks that an
identical request returns the same handle. Multiple render targets,
multisampling, complete state application and live `IRenderContext` draws
remain open. Patch 2754 adds `SDL3GpuRenderPass`, which owns pass begin/end,
suppresses repeated pipeline and dynamic-state binds, and wraps vertex/index,
sampler and storage-buffer/texture binding plus draw calls. The production PBR
diagnostic uses it for scene geometry, fragment samplers and skinned bone
storage; `SDL3GpuShader` pushes uniforms before pass begin and now resolves the
fragment sampler resources from original bindings. This accepts sampler-only
descriptor sets and rejects mixed sets until typed resource metadata exists.
At the patch-2754 checkpoint the Vulkan readback smoke had not yet been rerun;
only the Release build and clean overlay reconstruction had passed at that
point.

After patch 2762, the Release build passed (22 projects, 0 errors, 31 warnings).
The first alpha-shadow run failed its legacy sampled-texture comparison with
`(0,0,0,0)` from the acquired B8G8R8A8 swapchain texture. SDL documents
acquired swapchain textures as write-only, so that result could not establish
whether the draws produced fragments. Patch 2762 then moved the production PBR,
shadow, and alpha-caster output to a regular readable color target, copied that
target to the swapchain for display, and gave the copy pipeline the FVF vertex
layout required by its shader. The rerun still produced a uniformly black
640x360 capture and failed the same center probe with `(0,0,0,0)`. It completed
pipeline creation, fixture uploads, all four production draw passes, target
compositing, and deferred resource retirement without a Vulkan error. The
follow-up probes read the target corner as opaque clear `(0,0,0,255)` and the
HDR scene center as `(0.293,0.293,1.000,1.000)`, while the center of the
readable target after the copy pass is `(0,0,0,0)`. Replacing the copy fragment
temporarily with a solid magenta output produced `(255,0,255,255)` at that
pixel, confirming rasterization and target storage. Restoring the production
copy shader and substituting a known opaque RGBA fixture for the HDR source
still produced transparent black. A direct FVF diagnostic draw using the
existing smoke shader and sampling the HDR target produced `(75,75,255,255)`.
The remaining fault is specific to sampled output from the production copy
fragment path; vertex layout, target clear and HDR texture readability work
independently. The production shader was restored after the solid-color
experiment. The active-NAP DFM comparison still needs an available, verified
application manifest. The capture is
`Data/NAP/QA/sdl-gpu-slot-binding-20261031/pbr-alpha-shadow-offscreen-readback.ppm`.

Patch 2765 fixed the Vulkan sampled-texture layout: the runtime is available
from SteamRT4 at `/home/masterbee/.steam/debian-installation/steamrt64`, and
SDL_GPU selects Vulkan. Copy and smoke fragment shaders now reflect one
`SampledImage` descriptor instead of separate image and sampler bindings. With
`LANCER_SDL_GPU_COPY_TEXTURE_CONTROL=1`, the uploaded RGBA fixture reads back as
`(204,153,0,255)` and the copy shader produces its expected ACES result
`(192,172,0,255)`. Patch 2766 adjusts that diagnostic's expected value to its
selected source. PBR variants 512 and 768 now use combined sampler descriptors;
the fixture pass records `(200,150,0,255)` and passes its HDR/LDR color-space
check. The default HDR-source smoke still fails its center comparison
`(23,118,174,255)` versus `(226,214,230,255)` and needs a separate probe review.
Patch 2768 extends the combined descriptor convention to other paired material
and postprocessing shaders. Patch 2770 extends pipeline creation audit to both
assemblies: 3,516 pipelines across 27 game and 11 Base bundles create and release
on Vulkan. It also reports 24 separate-image and 12 separate-sampler descriptors
in the three SMAA bundles. These shaders still lack a live resource-binding
path; the audit does not bind or draw them. The live `IRenderContext` adapter
also remains open. The Release build and metadata audit pass. These are synthetic
Vulkan results; no verified active NAP manifest was used.

Patch 2760 recognizes `SeparateSampler` resources as SDL sampler slots. The production PBR diagnostic now accepts the reflected sampler map for paired separate-image/sampler SPIR-V; unpaired separate images remain outside the sampler binding contract.
Patch 2761 replaces the invalid internal opaque blend pair with valid disabled-blend factors in SDL pipeline descriptors. The verified active-NAP skinned-DFM run on Vulkan/RTX 5060 creates the PBR pipelines and records production PBR draws without a Vulkan/device error. Reflection reports vertex storage binding `set 0, binding 9 -> SDL slot 0`; the 1,792-byte bone buffer is passed through that slot.

Patch 2762 moves DFM readback to a regular `R8G8B8A8_UNORM` color target and uses readable color targets for production smoke output instead of downloading the write-only swapchain. The DFM clear probe reads opaque black correctly. All nine earlier DFM captures remain uniformly black, including a standard non-skinned PBR draw from a synthetic control triangle and known opaque fixture texture. The updated alpha-shadow smoke capture is also uniformly black after the offscreen-target migration and copy-pipeline FVF layout correction. Runtime controls now show that the FVF layout, target clear, and HDR sampling through the basic smoke shader work; the sampled output of the production copy fragment remains transparent black. `LANCER_SDL_GPU_DFM_COPY_CONTROL=1` adds an optional copy-shader draw into the DFM target, and still needs a verified active-NAP DFM run. Visual GPU skinning remains unverified. The DFM probe's former assertion for background outside a full-viewport draw was removed.

SDL's [swapchain acquisition contract](https://wiki.libsdl.org/SDL3/SDL_WaitAndAcquireGPUSwapchainTexture) explicitly makes acquired swapchain textures write-only. The SDL_GPU smoke pixel probes now read the offscreen target; the swapchain is only used for presentation.
