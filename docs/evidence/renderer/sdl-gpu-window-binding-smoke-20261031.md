# SDL_GPU window-binding smoke (2026-10-31)

Patch 2738 extracts SDL3 window claiming, SDR/vsync swapchain setup, swapchain
format lookup, and frame-image acquisition into `SDL3GpuWindowBinding`. The
SDL_GPU diagnostic draw uses this binding. A successful acquire returns the
actual pixel extent; a successful SDL acquire with no image or zero extent is
reported as a non-drawable frame so minimized windows can be skipped. The
binding releases the window claim before device destruction, including when
swapchain setup fails. Patch 2738 also adds `SDL3GpuCommandBuffer` to own the
frame command buffer until submission or cancellation. The hidden-window early
return now exercises cancellation through that owner; submitted frames
disarm it after acquiring the completion fence. The diagnostic path now uses
`SDL3GpuDeviceOwner` for device creation and final idle-wait/destruction.
`SDL3GpuUploadBatch` now records all probe uploads into one SDL_GPU copy pass
and submits that pass once. This includes vertex and index buffers, the
synthetic diffuse and BC5 fixtures, optional real DDS texture mip levels, and
the depth-rejection fixture. The batch owns its command buffer and cancels it
if recording exits before submission.
Patch 2740 adds `SDL3GpuWorkQueue`, which places a fence after previously
submitted queue work and runs deferred release callbacks only after that fence
signals. The smoke exercises it by waiting for the retirement callback before
releasing its GPU resources; this also covers the hidden-window early-return
cleanup path. Patch 2741 adds `SDL3GpuOwnedResource`; the probe wraps its
normal-map sampler and retires it through the queue before releasing the
remaining resources. Patch 2742 adds the typed `SDL3GpuTexture` wrapper for the
synthetic BC5 normal, RGBA8 diffuse and depth-rejection textures; the alpha
cutout fixture uses it when that optional probe is enabled. The wrapper records
format, usage, dimensions, layers and mip count and retires the native handle
through the same queue.
Patch 2743 adds `SDL3GpuBuffer`, retaining SDL_GPU usage flags and byte size
with deferred ownership. The synthetic vertex and index buffers use it in the
default smoke; the optional skinned DFM path also wraps its vertex and storage
buffers. Transfer buffers remain staging allocations and are released after
the queue is idle.
Patch 2744 extends `SDL3GpuTexture` ownership to parsed compressed DDS textures
and their full mip chains. The new `--sdl-gpu-dds-upload-smoke` command builds a
synthetic two-level DXT1 file in memory and sends both mips through one upload
batch; this verifies parsing, BC1 format mapping, texture metadata, sampling
and deferred release without requiring a Retail/NAP installation.
Patch 2745 extracts uniform pushes into `SDL3GpuUniformPush`. It validates each
slot against the active shader's reflected uniform count and enforces SDL_GPU's
four-slot stage limit plus a nonempty four-byte-sized payload. The regular PBR
variant binds 3 vertex/3 fragment slots, the shadow variant 3/4, and the
DEPTH_ONLY alpha caster 3/1. Its test exposed and fixed an out-of-range fragment
slot 2 push on that one-slot shader. Callers remain responsible for packing
uniform members with std140 alignment.

The Release client built successfully (`lancer.csproj`, 22 projects, zero
errors and 31 warnings). The synthetic `--sdl-gpu-smoke` completed on the SDL_GPU Vulkan
driver: it acquired the 640×360 swapchain, drew the embedded production PBR
variant, and passed the HDR/LDR color-space readback. It also completed the
depth-tested indexed draw and shadow readback. Its copy batch contained five
uploads. The DDS fixture smoke passed with seven texture/buffer uploads,
including both DXT1 mip levels, and PBR/HDR-LDR readback at sRGB `(202, 151, 0)`.
A separate alpha-shadow run passed its transparent/opaque atlas and depth
checks through the reflected uniform-slot adapter. A second invocation hid the
window before acquisition; SDL_GPU returned no drawable swapchain image and
the smoke skipped rendering and exited successfully. This validates the
non-drawable-window branch, but does not reproduce an operating-system minimize
event. These are backend contract smokes, not a NAP asset run, full renderer
execution, or hardware-vendor compatibility result.
The current checkout no longer contains the prior NAP runtime package, so the
real Retail DDS mip-chain upload was not rerun after this ownership refactor;
the older NAP DDS result is not treated as verification of the new helper.

The default process library path did not expose SDL3 on this host. The verified
run used the installed Steam Runtime SDL3 explicitly:

```sh
LD_LIBRARY_PATH=/home/masterbee/.steam/debian-installation/steamrt64 \
  dotnet src/lancer/bin/Release/net10.0/lancer.dll --sdl-gpu-smoke
```

The non-drawable-window run used the same command with
`--sdl-gpu-nondrawable-window-smoke`.

Artifacts and identities:

- Release `LibreLancer.Base.dll` SHA-256: `90d374f7fbb0574f1a1de09fd23a6f482f26632e733cea96ac50f14a7a725e19`
- Release `lancer.dll` SHA-256: `4a63a1c3f9f2c302e9cbd3036b9782111fba19976c1c34bf32f34ea6475e355b`
- SDL3 library SHA-256: `34bf2a62cb60030c184d842f0e87a49e9f1f17e680da234822a7cfbd10dac6b5`
- Drawable smoke output SHA-256: not captured as a file in this run
- Non-drawable smoke output SHA-256: not captured as a file in this run

The remaining P5/P6 work is a production SDL_GPU `IRenderContext`, including
resource uploads, render-pass command recording, target allocation, readback,
and presentation integrated with the live client window.

Patch 2774 makes the device identity explicit on upload batches and retirement
queues. `SDL3GpuOwnedResource` rejects a resource paired with another device's
queue, and `SDL3GpuBuffer.CreateUploaded` requires its device, upload batch and
retirement queue to match before creating native objects. The Release build and
the SteamRT4 Vulkan `--sdl-gpu-smoke` completed after this validation was added;
vertex/index/storage uploads, PBR draws and readback passed. This validates the
matching-device path; a deliberately mismatched native-device case was not run.
