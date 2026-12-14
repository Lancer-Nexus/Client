# SDL_GPU render-context contract audit (2026-10-31)

## Current boundary

The SDL_GPU work in patch 2738 validates device, window/swapchain, command-buffer,
copy-pass upload, shader, indexed draw, depth, HDR target and readback behavior
inside a diagnostic executable path. `SDL3Game` still creates only
`GLRenderContext`; there is no SDL_GPU implementation of `IRenderContext`, and
the live game renderer does not use the probe's resources or commands.

The gap is broader than selecting another backend at startup. `IRenderContext`
is an immediate-looking API used by `RenderContext`, while SDL_GPU requires
explicit graphics pipelines, render passes and command-buffer lifetime. A real
backend must translate the existing state and resource contracts into recorded
GPU commands and defer destruction until submitted work has completed.
SDL_GPU exposes four push-uniform slots per shader stage rather than explicit
uniform-buffer objects. Payloads are pushed on the command buffer, must follow
std140 member alignment, and remain active for later draws until replaced
([SDL uniform push API](https://wiki.libsdl.org/SDL3/SDL_PushGPUFragmentUniformData),
[GPU uniform-slot overview](https://wiki.libsdl.org/SDL3/CategoryGPU#uniform-data)).

## Contract groups and implementation order

| Contract group | `IRenderContext` surface | SDL_GPU work needed |
| --- | --- | --- |
| Device and window | `MakeCurrent`, `SwapWindow`, `GetDrawableSize`, `Init` | Device owner, window claim, swapchain resize/present and drawable-frame handling; the first two ownership primitives exist in the probe only. |
| Resource creation | shaders, vertex/index/storage buffers, 2D/cube textures, depth buffers, render targets, multisample targets | `SDL3GpuBuffer` and `SDL3GpuTexture` cover probe buffers plus compressed DDS mip chains with deferred ownership. `SDL3GpuTexture2D` now maps engine 2D surface formats, validates mip/region and compressed-block uploads, batches texture staging transfers, and supports synchronous typed readback plus asynchronous full-level readback for uncompressed color formats. `Rgba1010102`, compressed/depth readback and depth initialization are explicitly unsupported. `SDL3GpuDepthBuffer` queries per-device depth support and selects D32/D24/D16 or D32S8/D24S8; sampleable depth textures query the matching sampler-plus-depth usage; `SDL3GpuRenderTarget2D` validates color/depth device and extent compatibility; and `SDL3GpuOffscreenSession` records a non-swapchain pass with selectable clear/load behavior and the existing draw dispatcher. These primitives are not yet wired through `IRenderContext`; cube texture storage and uploads now exist, but production creation and material-slot binding remain, while MSAA target allocation and automatic color resolve now exist in the offscreen path; target readback and live screen presentation remain. Version-3 SDL_GPU shader metadata carries each uniform block binding and aligned byte size; version 4 carries resource kinds, version 5 category-local bind slots, and version 6 the engine sampler slot paired by the OpenGL shader metadata. The Release build regenerates production shader bundles with the v6 layout; `SDL3GpuUniformBlockSet` caches full-sized stage blocks and the PBR probe routes/pushes them through the reflected map. `SDL3GpuShader` now implements `IShader` and handles size-aware block updates/pushes for the probe. `RenderContext`/`IRenderContext` integration, storage-buffer updates, production cube-map binding, target readback and presentation through `IRenderContext` remain. |
| State and pipeline | `ApplyState`, viewport/scissor, target, shader, blend, texture/sampler slots, camera | `SDL3GpuUniformPush` validates push-slot indices against reflected stage counts and the SDL limit. `SDL3GpuUniformBindingMap` resolves original UBO bindings and selects the production PBR probe push slots; it rejects gaps, duplicates, and unsupported stage counts. Other production shaders remain readable for catalog audits even when their UBO count exceeds SDL_GPU’s four push slots. `SDL3GpuGraphicsPipeline` owns immutable pipelines and translates supported `GraphicsState` blend, color-write, depth, stencil, cull, wireframe and polygon-offset fields. `SDL3GpuGraphicsPipelineCache` reuses them by shader, target, state and structural vertex layout. `SDL3GpuRenderPass` caches dynamic viewport/scissor/stencil-reference values and pipeline binds. Target transitions and full `IRenderContext.ApplyState` remain; draw-state matching now accepts the active offscreen target. |
| Commands | clear, barriers, draw with/without vertex buffers, readback | `SDL3GpuRenderPass` owns begin/end and exposes cached pipeline/viewport plus vertex/index, sampler and storage bindings and indexed/non-indexed draw encoding; the PBR diagnostic routes fragment samplers and skinned bone storage through it. `SDL3GpuShader` now maps original fragment sampler bindings to compact SDL slots and rejects missing, duplicate or unknown resources. The binding map includes resource kinds, global compact descriptor bindings and category-local SDL bind slots, and supports resolving sampled-image and storage bindings within mixed descriptor sets; paired separate-sampler resources now bind through `SDL_GPUTextureSamplerBinding`; unpaired separate images and generic resource application remain. Uniform data is pushed before pass begin. `SDL3GpuFrame` now owns one acquired swapchain image and command buffer through submit/fence or cancellation; missing images cancel cleanly for minimized windows. MSAA resolves and presentation through the live renderer remain; offscreen targets still do not connect to the game render graph. |
| Completion and profiling | fences, `AfterGpuWork`, `CompleteGpuWork`, timer queries | `SDL3GpuWorkQueue` now maps queue fences to ordered deferred callbacks and waits for completion; the diagnostic smoke verifies callback-before-release. The live `IRenderContext` adapter and GPU timer queries remain unimplemented. |
| Capabilities and diagnostics | antialiasing, anisotropy, feature query, renderer name, wireframe, RenderDoc markers | Report device-supported capabilities and provide deliberate fallbacks for features or markers unavailable on the selected SDL_GPU driver. |

## Recommended sequence

1. Add an explicit backend selection/factory in `SDL3Game` while retaining the
   current OpenGL default; initialize and shut down one owned SDL_GPU device and
   swapchain without yet routing game draws through it.
2. Complete resource contracts for per-draw uniform packing, typed descriptor
   metadata, dynamic updates and render targets, then route live creation/destruction through the validated
   upload batch and deferred-retirement queue. Current wrappers are verified
   only by the diagnostic path; the DDS runtime check uses a synthetic fixture.
3. Implement shader binding, pipeline/state translation, render-pass recording
   and draw commands behind `IRenderContext`.
4. Add render-target resolve, readback, resize and presentation; then run the
   existing renderer smokes through the live game path on NAP data.
5. Compare feature/capability behavior with OpenGL and keep SDL_GPU opt-in until
   scene, UI, effects, resize and shutdown paths pass on more than one driver.

The next coding slice is applying the reflected shader resources and per-draw state through the pass wrapper, followed by wiring the renderer's real frame, render-target and presentation lifetimes. Backend startup selection still waits on these
contracts. This audit does not establish live SDL_GPU game rendering.

## Evidence and limits

The upload, swapchain, production PBR diagnostic and synthetic Vulkan results
are recorded in [the SDL_GPU window-binding smoke](sdl-gpu-window-binding-smoke-20261031.md).
The reflected uniform-binding resolver is exercised by the [uniform binding
map smoke](sdl-gpu-uniform-binding-map-smoke-20261031.md); version-3 block sizes
and all production bundles are verified in the [uniform-block metadata smoke](sdl-gpu-uniform-block-metadata-smoke-20261031.md). Pipeline ownership is exercised in the [pipeline-owner smoke](sdl-gpu-pipeline-owner-smoke-20261031.md).
This audit is a source-contract review, not evidence of live-client SDL_GPU
rendering or a complete backend implementation.

## Backend lifetime update (2026-10-31)

`IRenderContext` now inherits `IDisposable`. `RenderContext.Dispose()` closes
the frame-retirement queue, disposes owned renderer resources, and then disposes
the backend while aggregating cleanup errors. `GLRenderContext.Dispose()` deletes
its SDL2/SDL3 OpenGL context exactly once; `NullRenderContext` provides a no-op
implementation. The Release `lancer` build succeeds with both implementations.
The existing `--gl-render-target-resize-smoke` also completed its resize,
MSAA, HDR tone-map, readback and GPU-completion checks and exited through the
SDL2 cleanup path without an exception.
This establishes the backend teardown contract needed for a future SDL_GPU
owner, but does not yet add SDL_GPU startup or live rendering.

Patch 2775 adds `SDL3GpuVertexBuffer` and `SDL3GpuElementBuffer` implementations
of the engine buffer contracts, plus `SDL3GpuBufferHost` for allocation,
batched staging uploads, GPU-to-GPU expansion copies and deferred staging
retirement. `SDL3GpuPassDrawDispatcher` now binds vertex/index buffers and
encodes indexed and non-indexed primitive counts against an active pass.
Immediate-index draws now upload a transient index buffer and retire it against
the owning frame fence; frame cancellation retires it after earlier upload
work. `SDL3GpuFrameSession` joins swapchain acquisition, clear/store pass,
dispatcher attachment, upload flush and frame submission/fence. No production
render context constructs the session, so this adds a complete frame-side
building block without establishing live SDL_GPU game rendering. The session
can now own `SDL3GpuDrawState`, which translates engine viewport/scissor/blend/
raster state, chooses a cached pipeline by shader and vertex layout, and pushes
shader uniform blocks before each draw. Texture/storage binding remains a
resolver callback. `SDL3GpuSamplerCache` maps engine min/mag/mipmap filters and
repeat/mirror/edge address modes to cached SDL samplers; ClampToBorder is
rejected because SDL_GPU has no matching mode. The new 2D texture wrapper is
still a building block: it is not constructed by a production context and its
sampling has not been exercised in a live game frame. Cube textures, depth
targets, offscreen targets, camera synchronization, and production
`IRenderContext` wiring remain open.

Patch 2776 adds a type-safe bridge from `SDL3GpuTexture2D` to the reflected
sampler resources: it checks sampler usage and device identity before creating
a binding consumed by `SDL3GpuShader.BindFragmentSamplers` or
`BindVertexSamplers`. Samplers are cached by mip limit so they do not expose
levels above the highest uploaded mip. Texture readback now submits earlier batched uploads
before queuing its download. This closes wrapper-to-sampler resource assembly,
but the live renderer still needs to resolve engine texture slots/materials,
bind them during draws, and validate actual sampled pixels in scene rendering.


Patch 2777 adds `SDL3GpuDepthBuffer` and `SDL3GpuRenderTarget2D` attachments and
an `SDL3GpuOffscreenSession` that creates a non-swapchain command-buffer frame,
begins a target pass with clear or preserve load actions, applies the existing
pipeline/draw-state translator and submits through the same buffer-upload and
retirement path.
Target/depth device and extent compatibility are checked. The current target
implements attachment creation and pass recording; color target blits, MSAA resolve,
depth-only drawing, and `IRenderContext`/game integration remain unimplemented at
this patch's point in the sequence.
No runtime offscreen pixel smoke has yet exercised this new path.

Patch 2778 implements color `BlitToBuffer` for SDL_GPU targets while an
`SDL3GpuOffscreenSession` is active. The session closes its current render pass,
records `SDL_BlitGPUTexture` on the same command buffer, then resumes the source
target with load actions and the prior draw state/resource callback. Destination
clipping preserves the OpenGL offset semantics for negative and out-of-bounds
positions. Depth-only blits remain unsupported. The Release build compiles this
path, but no runtime pixel smoke has exercised the SDL blit yet.


Patch 2779 replaces the fixed D32/D32S8 assumption with per-device format
selection. Non-stencil attachments try D32, D24, then D16; stencil attachments
try D32S8 then D24S8. Sampleable depth textures probe the combined sampler and
depth-target usage and report their selected texel size accurately. SDL documents
that D24/D32 support varies by device and recommends querying formats before
creation ([SDL_GPUTextureFormat](https://wiki.libsdl.org/SDL3/SDL_GPUTextureFormat)).

Patch 2780 carries the selected attachment format into pipeline creation and
includes it in the pipeline-cache key. Without this, a device that selected
D24 or D16 would still receive a pipeline declaring D32, so the fallback would
not be usable for depth-tested draws. Depth-enabled draws require an attachment
format from the active target.

Patch 2781 translates stencil compare functions and fail/depth-fail/pass
operations to SDL_GPU, carries the compare and write masks in the immutable
pipeline state, and applies the stencil reference dynamically on the render
pass. Draws that enable stencil require a target with a stencil attachment.
This compiles with the current renderer but is not yet exercised by an SDL_GPU
SMAA runtime frame.

Patch 2782 enables depth-only offscreen sessions and describes pipelines with
zero color targets when the active target has only a depth/stencil attachment.
The pipeline descriptor retains the target depth format even when the current
draw state disables depth testing, so it matches the render pass attachments.
Existing smoke pipelines that enable depth now declare their D32 attachment
format explicitly. SDL allows a pipeline target description to specify zero
color targets ([SDL_GPU target info](https://wiki.libsdl.org/SDL3/SDL_GPUGraphicsPipelineTargetInfo));
the zero-color draw path has only been compile- and overlay-verified so far.

Patch 2783 adds `SDL3GpuTextureCube` for six-face SDL_GPU cube textures, mip and
region uploads (including compressed block validation), packed-channel
conversion, deferred ownership and sampler-resource creation. The cube wrapper
implements `ITextureCube`, but it is not yet created by a production render
context or resolved from the live material texture slots; environment-map
sampling is therefore still unverified on SDL_GPU.

Patch 2784 adds `SDL3GpuTextureSlots`, which resolves reflected sampled-image
bindings by their original engine slot and binds either the SDL_GPU 2D or cube
texture with its selected sampler. Draw state can use this for vertex and
fragment samplers while keeping storage-resource binding on its separate
callback. The production render context still does not own these slots or wire
them to `RenderContext.Textures`/`Samplers`, and separate image/sampler pairs
remain unsupported by this resolver.

Patch 2785 lets swapchain and offscreen frame sessions receive one
device-matched `SDL3GpuTextureSlots` instance and carry it through pass rebinds.
This provides the ownership seam for a future SDL_GPU `IRenderContext`; the
current game still constructs `GLRenderContext`, so the live `RenderContext`
slot arrays do not yet reach these sessions.


## Sampler-unit metadata update (2026-11-01)

Shader bytecode format version 6 appends the reflected sampler slot to each SDL_GPU binding remap. This preserves the engine's separate texture (`tN`) and sampler (`sN`) numbering: texture resources are still selected by their original texture binding, while filtering and addressing state come from the matching sampler slot. The compiler derives that pairing from the OpenGL shader's texture metadata. Conflicting reflected pairs are marked unavailable and the SDL_GPU texture-slot resolver reports them rather than silently applying the texture-unit state. When the GL translator emits no pair metadata for an already-combined stage, the compiler uses the sampled-image binding as the sampler binding. A source scan found 64 literal HLSL `Texture.Sample*` sites, with no differing `tN`/`sN` registers or unresolved sampler references. The production bundle audit parsed 3,496 variants across 27 bundles and validated sampler-slot and uniform-block metadata with zero legacy or empty variants; `Basic_FVF` uses bytecode version 6. This is still a building block: it does not establish live SDL_GPU rendering through `IRenderContext`.


## Swapchain target-blit building block (2026-11-01)

Patch 2788 adds an SDL_GPU frame-session operation that copies a completed color target into the acquired swapchain image. It clips negative and out-of-bounds offsets, checks device ownership and source usage, closes the active render pass before recording the blit, then reopens a load/store pass and rebinds the previous draw state so later commands can continue. The full Release solution build succeeds. No pixel runtime smoke has exercised this operation yet, and `SDL3GpuRenderTarget2D.BlitToScreen` is not wired to a live `IRenderContext`; this is a presentation primitive, not live renderer integration.


## Multisample target allocation and resolve (2026-11-01)

Patch 2789 adds `SDL3GpuMultisampleTarget`, which checks color/depth formats and sample-count support on the active device, owns matching multisample color/depth attachments, and resolves the color attachment to a single-sample texture at pass end. The generic offscreen session can now render to either regular or multisample targets, and immutable pipelines include sample count in their cache key. The Release solution build succeeds. This has not been pixel-tested at runtime and is not yet created or selected by the live `IRenderContext`.
