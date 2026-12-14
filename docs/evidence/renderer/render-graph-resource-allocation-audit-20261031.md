# Render-Graph resource allocation audit (2026-10-31)

## Scope

This is a source audit of the maintained Client overlay, not a claim that a
backend-neutral command recorder or allocator exists. The relevant source is
`src/LibreLancer.Base/Graphics/SystemRenderPass.cs`; the live forward pass
callbacks and target creation remain in `src/LibreLancer/Render/SystemRenderer.cs`
and `AntialiasTarget`.

## What the graph contracts provide today

- Main-pass and post-process subpass descriptors name logical resources using
  the `SystemRenderResource` bit mask and declare reads, writes, optional
  accesses and attachment load/store operations.
- Main passes declare target roles and color/depth/stencil contracts. Subpasses
  also describe source color/depth, a subset of formats, and selected sample
  counts.
- `SystemRenderPassGraph` compiles callback order from explicit edges and
  resource hazards. Runtime execution guards verify declared pass accesses.
- The callbacks still bind concrete targets and issue work through
  `RenderContext`; `SystemRenderer` currently creates OpenGL-backed targets.

These contracts are enough to check frame ordering and some attachment
compatibility. They are not yet a complete resource-allocation description.

## Missing information for safe allocation or aliasing

| Needed by an allocator | Current limitation |
|---|---|
| Resource ownership | `externalResources` marks availability for scheduling only. It does not say whether a resource is swapchain-owned, imported, persistent, transient, or who disposes it. |
| Shape and subresources | Contracts have no extent expression, mip range, array layer, view, or depth convention. Target dimensions are resolved in renderer code. |
| Creation usage | Reads/writes are frame-graph hazards, not texture usage flags. Sampling, attachment, storage, transfer, resolve and readback requirements are not fully declared. |
| Concrete compatibility | `ActiveTarget`, `CallerDefined` and `HdrBlendable` need backend/target resolution. Format, sample and resolve details are incomplete for some paths. |
| Lifetimes | The frame scheduler and post-process subpass runner are separate execution layers; there is no unified ordered lifetime interval across both. Conditional passes and failed/aborted work also need conservative treatment. |
| Synchronization and retirement | A logical last use does not establish GPU completion. Existing fence retirement remains owned by concrete resource managers. |

Consequently, reusing two resources because their current enum contracts look
similar would be unsafe. In particular, format equality alone cannot establish
matching dimensions, sample counts, usage, ownership, or completion of prior GPU
use.

## Required implementation sequence

1. Replace bit-only allocation identity with typed logical resource declarations
   while retaining the existing resource masks as a compatibility view during
   migration.
2. Declare imported/persistent/transient ownership, extent and subresource
   ranges, complete usage, format constraints, samples, and resolve behavior.
3. Compile a unified schedule spanning the system passes and post-process
   subpasses. Derive conservative first/last uses from that schedule, treating
   skipped conditional passes and aborts safely.
4. Add a backend-neutral allocation plan. Alias only disjoint lifetimes with
   fully compatible resolved descriptors; keep imported, persistent and
   externally visible resources out of transient alias pools.
5. Let each backend resolve abstract formats and allocate the plan. Keep GPU
   retirement tied to backend completion/fences, then exercise allocation
   failure, resize, shutdown, and recovery paths before moving production draws.

Step 1 is implemented: `SystemRenderResourceId` names the 21 logical graph
resources independently from their legacy flag bits. `SystemRenderResourceSet`
provides typed set operations and checked conversions to and from the old mask;
main-pass and post-process descriptors expose typed read/write views. Graph
nodes, dependency analysis, execution availability and sequence validation now
use typed sets internally. Existing renderer call sites retain their flag-mask
API as a compatibility view, and unknown bits are rejected at that boundary.
Tests cover all 21 mappings, set operations, descriptor views, pass ordering and
rejection of unknown legacy bits.

Step 2 has an initial backend-neutral declaration in
`SystemRenderResourceMetadata`. Each logical resource records its current owner
class, extent expression, aspect, required usage, format/sample constraint, and
resolve behavior. The declarations cover the framebuffer and presentation
targets, the shadow atlas, the bloom pyramid scales, and the two imported SMAA
lookup textures. They deliberately retain mode-dependent values such as
`ActiveTarget` and `ModeSelected` for renderer/backend resolution. Tests check
catalog coverage, external lookup ownership, the non-GPU `FrameState` token,
and the runtime bloom scales.

`SystemRenderResourceExtentResolver` now evaluates the declared framebuffer,
presentation, shadow-atlas and bloom expressions into width/height pairs. It
uses ceil division for the quarter-size extraction texture and the same rounded
scale behavior as the current blur target creation. Imported SMAA textures and
the `FrameState` token remain unresolved by design. Tests cover odd-sized
framebuffers, presentation size, shadow atlas height, all bloom scales,
unresolved resources, invalid dimensions, and checked shadow-atlas overflow.

The resource-flow audit found that pass contracts had reused `SceneColor` for
the MSAA-resolved image and the mutable post-process source. These are distinct
images after resolve, SSAO, or tone mapping. `ResolvedSceneColor` now names the
MSAA resolve result, while `PostProcessColor` names the current source consumed
and replaced by SSAO/tone mapping or sampled by Bloom/SMAA. The subpass source
attachments and scheduler mappings use those identities; `PresentationColor`
continues to represent the externally visible output. This removes a false
same-resource dependency from the inputs to the upcoming unified schedule.

The SystemRenderer now appends its MSAA resolve, post-process input binding,
post-process stage callbacks, presentation publication, and target restoration
to the same `SystemRenderPassGraph` that contains scene passes. The post-process
stages therefore participate in one dependency compilation and one frame
execution. A graph test verifies the cross-boundary order from scene rendering
through MSAA resolve and tone mapping to presentation.

Patch 2702 expands SMAA edge detection, blend-weight calculation, and
neighborhood blending into separate actions in that same schedule. Their
existing attachment contracts now order the shared edge/depth/stencil outputs,
lookup textures, post-process color, and presentation target across the three
actions. Each action still emits its GPU marker and restores the render state it
touches. Bloom extraction and its six blur directions remain grouped in the
Bloom stage.

Patch 2703 derives inclusive first-use and last-use intervals from the exact
compiled graph order. It records the nodes that start and end each interval,
and marks externally provided and optional resources. A pair is reported as a
possible alias only when both resources are renderer-owned, unconditional,
have identical declared allocation requirements, and their intervals do not
overlap. This is analysis only: it neither allocates nor binds GPU targets.
Patch 2704 expands Bloom extraction and all three horizontal/vertical blur
pairs into separate graph actions, followed by runtime output publication.
Their texture dependencies now contribute individual intervals. Optional
allocation and failure behavior remains conditional, so those resources are
not alias candidates under the current conservative rule.

Patch 2705 turns eligible intervals into a backend-neutral slot plan. Resources
are assigned in first-use order and share a slot only if each existing member
has matching declared requirements, attachment relationships, and a disjoint
interval. External, conditional, imported, frame-target-owned, and persistent
atlas resources are excluded from color slots. Depth/stencil aspects are
resolved as coupled attachments from subpass contracts.

Patch 2706 consumes the slot plan in `SystemRenderResourceTargetSet`: it
resolves extents, maps supported Bgra8/HDR formats, creates `RenderTarget2D`
objects through the active RenderContext backend, and disposes slots and shared
depth/stencil backings in ownership order. `AntialiasTarget` now builds its SMAA
edge/weight attachments from this path. Their color lifetimes overlap during
blend-weight generation, so they remain separate targets while sharing the
declared D24S8 backing. The Null backend allocation and attachment contracts
are covered; this is not evidence of native GPU rendering or memory savings.

Patch 2715 adds sampleable depth-texture allocations to the target set and
moves the `SystemRenderer` shadow atlas into the graph-derived plan for the
`ShadowMap` pass. The backend target remains a depth texture with the resolved
shadow-atlas extent; Null-backend tests cover its 1024×2048 sample allocation.
Patch 2716 also moves the soft-particle depth target to this plan. Its
conditional `ParticleDepthPrepass` produces a framebuffer-sized sampleable depth
texture, covered by a Null-backend test. A native shadow smoke loaded game data
on Intel Iris Xe but stalled before the first frame and produced no capture; it
does not validate shadow rendering. At that stage the SSAO output and the
standalone Bloom path also remained direct; patches 2722 and 2723 migrate those
paths. `AntialiasTarget` still creates its HDR/LDR scene, resolve, and tone-map
targets directly, while its SMAA attachments and SSAO depth target use the
resource plan.

Patch 2717 routes the SSAO depth target owned by `AntialiasTarget` through the
same graph-derived allocation path. The target remains single-sample and uses
the active framebuffer extent. A Null-backend construction test verifies that
the SSAO target is exposed to postprocessing with its depth texture intact.

This remains an allocation contract inventory, not a resolved multi-subresource
plan. Mip/layer views, unsupported backend format resolution, conditional
failure recovery, synchronization, GPU retirement, and remaining renderer
target migrations are still outstanding. No sharing occurs for current SMAA
targets because their lifetimes overlap; production memory savings have not
been demonstrated.

Patch 2719 adds the typed `RenderResourceAllocationException` to the
`SystemRenderer` SSAO/HDR fallback filters. The resource-target unit test injects
a failure for `SampleableSceneDepth` and verifies that its resource identity and
backend exception are preserved. This covers error propagation and fallback
eligibility, not an end-to-end injected renderer fallback.

Patch 2720 exercises the renderer fallback through an injected target factory:
SSAO failure retries without SSAO, an HDR-only failure drops HDR, and a second
HDR failure after the SSAO retry records both disabled features. Patch 2721
records the remaining post-process allocation boundary. Patch 2722 adds
`SsaoOutputColor` with a framebuffer extent and scene-compatible format
contract, then routes the SSAO pass's resize target through a graph-derived
`SystemRenderResourceTargetSet`. The pass still owns that set for its existing
lifetime, and the allocator receives the active scene format so LDR remains
BGRA8 and HDR remains HDR blendable. Null-backend tests cover odd framebuffer
dimensions and both formats. Patch 2723 moves the standalone `BloomPass.Execute`
path to the same seven-resource plan used by the SystemRenderer schedule. Its
Gaussian blur helper is now stateless and only draws into caller-provided
targets, so both Bloom entry points use graph-allocated extraction and blur
targets. Null-backend tests verify that standalone execution consults the plan,
keeps Bloom outputs unavailable after injected allocation failure, and produces
all three levels at their planned extents for odd source dimensions. Native
OpenGL resize and allocation-failure injection for the SSAO intermediate
remain open. Patch 2724 migrates the HDR and LDR MSAA resolve targets and the
SMAA HDR tone-map output into a framebuffer-sized allocation plan. Their
lifetimes are kept overlapping through an explicit retention node so the two
BGRA8 targets cannot alias while both are live. The remaining direct
`AntialiasTarget` scene targets included an owned depth attachment and needed a
coupled color/depth resource contract. Patch 2725 adds that scene contract:
HDR/LDR and SMAA scene colors now allocate through the target set with their
own D24 depth backing and no stencil. The active scene format is resolved by
the backend-neutral format override, while the SMAA edge/weight D24S8 backing
stays separate. Null-backend tests cover BGRA8, HDR, HDR without AA, LDR with
SSAO, and HDR SMAA construction. The multisample target itself continues to be
created through the backend's dedicated multisample API; native OpenGL
resize/resolve validation remains outstanding.

Patch 2726 adds a dedicated mode-selected multisample scene resource with an
explicit color-resolve-source contract. The allocation plan now resolves the
selected sample count and scene format before asking the active backend to
create its coupled color/depth target. `AntialiasTarget` retains that target
set as the owner, and memory reporting uses the backend estimate. Null-backend
tests cover 2x, 4x and 8x sample selection at odd framebuffer dimensions.
They do not validate GL storage formats, actual resolve pixels, resize
replacement, or native GPU retirement; those checks remain open.

Patch 2727 closes the resize/shutdown retirement boundary for renderer-owned
target sets. Before replacing or disposing a set, `RendererTargetResources`
asks `RenderContext` to submit pending releases and wait for GPU completion.
Only then does it synchronously destroy the old resources, so a replacement
allocation does not overlap it by design. If completion fails, the current set
remains installed and available for retry. Tests cover the idle-before-dispose
ordering, retry state preservation, and a non-closing GPU-retirement drain.
Native GL resize/resolve and hardware failure injection remain outstanding.

Patches 2728–2731 add an asset-free runtime probe that uses the production
`AntialiasTarget` on OpenGL 4.6/Mesa 25.2.8 with Intel Iris Xe. The live SDL
window resized through 160x120 and 95x71 and returned to 128x96. Four
successive 2x LDR and four 2x HDR targets at even and odd sizes passed
color/depth checks, default-framebuffer resolve, edge coverage, ACES tone-map
pixel readback, and an explicit GPU-completion drain before disposal. This
verifies resize and resolve behavior on one native driver path without NAP
assets. It does not test full `SystemRenderer` execution, hardware allocation
failure, or another driver. See
[`OpenGL MSAA resize and resolve smoke`](render-target-msaa-resize-smoke-20261031.md).

The SDL_GPU path remains diagnostic and the production game renderer remains
OpenGL. Null-backend allocation validation does not replace an OpenGL runtime
or NAP visual check.


Patch 2736 fixes the remaining separate soft-particle depth-target replacement
ordering in `SystemRenderer.Draw`. Before the change, a resize or transition to
SSAO constructed the new full-frame target before `RendererTargetResources.Set`
waited for GPU completion and disposed the old one. The manager's wait was
correct for safety but too late to prevent both allocations from overlapping.
The renderer now retires the standalone target before a size change, when soft
particles are disabled, or when an active SSAO target will replace it. An
unchanged-size standalone target is retained across unrelated AA/HDR changes.
Compilation is checked with the Release build; a full-SystemRenderer live
resize under constrained GPU memory remains unverified.


Patch 2737 adds a full Release-client NAP smoke with
`--render-soft-particles=on`. On Mesa 25.2.8 llvmpipe, the live window resized
from 1280×720 to 1024×640, then 800×600, and back to 1280×720. `xwininfo`
confirmed each size and captured frames show the FP7 scene at all three. The
log reached data/UI loading and the M01A intro without renderer errors,
exceptions, or soft-particle depth-target allocation warnings. This verifies
full-renderer resize stability on one software path, not target lifetime counts
or memory-constrained replacement. Details and retained captures:
[Soft-particle depth-target resize smoke](render-target-soft-particle-resize-runtime-20261031.md).

Patch 2832 makes SDL_GPU window-binding replacement transactional. The new
window is claimed and its swapchain parameters validated before the context
replaces and releases its prior binding. If creation fails, the prior binding
remains installed. This ordering also matches the existing SDL3 startup splash
path, which switches from the game window to a separate splash window and then
back. SDL's API requires claims on the window-creation thread; both windows are
created and switched on the SDL3 game thread. The bundled Vulkan backend keeps
a list of claims by window, so it permits the make-before-break transition.
Sources: [SDL_ClaimWindowForGPUDevice](https://wiki.libsdl.org/SDL3/SDL_ClaimWindowForGPUDevice)
and [SDL 3.2 Vulkan claim implementation](https://github.com/libsdl-org/SDL/blob/release-3.2.0/src/gpu/vulkan/SDL_gpu_vulkan.c#L8843-L8888).
This is source-level recovery evidence; native failure injection during a
live window switch has not been run.
