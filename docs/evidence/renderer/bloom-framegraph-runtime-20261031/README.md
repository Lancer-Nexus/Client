# Bloom frame-graph OpenGL runtime smoke (2026-10-31)

These runs verify that the Bloom frame targets from Client patch 2708 allocate
and execute in real game frames. The Li01 scene has few bright Bloom sources;
these runs do not measure visual Bloom quality or performance.

## Intel Iris Xe

- Client build: Release, source overlay `cf544ca-git` (2026-10-31), including
  Client patches 2707, 2708, 2710 and 2711.
- GPU: Mesa Intel Iris Xe Graphics (RPL-P), OpenGL 4.6, Mesa 25.2.8.
- Display and scene: 1280×720 desktop display, Li01 loaded from
  `Data/NAP/QA/tradelane-retail-textures-20261029/tradelane-ring146.fl`.
- Options: `--render-hdr=on --render-bloom=on
  --render-bloom-resolution-scale=0.5`.
- Capture state reports `hdrActive=True` and `bloomActive=True`; OpenGL completed
  a 1280×720 readback.
- No Bloom target-unavailable, Gaussian blur, Bloom-rendering, fatal, or
  exception messages appear in the run log. The log contains unrelated
  simulation overload and missing escort-loadout warnings.

Capture:

![Li01 Bloom frame-graph runtime capture on Intel Iris Xe](../../../../../Data/NAP/.runtime-test-stage/bloom-framegraph-20261031/application/captures/bloom-framegraph-intel-20261031.png)

Capture SHA256: `85299be52f1758a4ebeb199e7f8ec9e19193d7cb9bd90d6fb4240c93d981959c`.

[Full Intel runtime log](../../../../../Data/NAP/.runtime-test-stage/bloom-framegraph-20261031/logs/bloom-framegraph-intel-iris-xe-20261031.log.txt), SHA256 `a2a3bbb536dc54993e1e9456b3dec4860dc34a64f34fc9579cd7085d11d0f455`.

## NVIDIA RTX 5060

A second launch used NVIDIA PRIME offload after a fresh active-manifest check.
The driver initialized as OpenGL 4.3, identified the NVIDIA GeForce RTX 5060
Laptop GPU and enabled GPU fences. The game data finished loading, but the
process remained at high CPU use without reaching UI initialization or the
requested frame capture. It was stopped after 68 seconds. This is a failed
startup attempt and provides no Bloom execution result.

[RTX startup log](../../../../../Data/NAP/.runtime-test-stage/bloom-framegraph-20261031/logs/bloom-framegraph-rtx5060-startup-20261031.log.txt), SHA256 `dc5f064e1f722b66f93a086ebcc94b582a7aa9718a50449e283f2ffc48302eaa`.

## NAP provenance

The application and package directory were staged under
`Data/NAP/.runtime-test-stage/bloom-framegraph-20261031/`. The package directory
uses hardlinks to verified package inputs from the earlier
`Data/NAP/.runtime-test-stage/soft-particles-live-20261023/application/packages`
stage. The application root has no loose `DATA` or `data` directory. Before
each hardware launch, `Nexus.Packaging.Cli verify-active` passed for the active
13-package manifest:

- Manifest SHA256: `a24c43f274622c2e2af8ca9d2065af918ab79b5b02b8ee858d3da6b6b2ef9be2`
- Save input: `Data/NAP/QA/tradelane-retail-textures-20261029/tradelane-ring146.fl`

The earlier Xephyr/llvmpipe run is retained at
[`bloom-framegraph-xephyr-save-0.5.png`](../../../../../Data/NAP/.runtime-test-stage/bloom-framegraph-20261031/application/captures/bloom-framegraph-xephyr-save-0.5.png)
(SHA256 `90048ea4e395ccb20ddcca3efe4e7eb6f72960dce120f6df192a468478778fd9`).

The Intel run confirms target allocation and frame execution on a native GPU.
It is not a visual-quality or performance verdict. The RTX startup failure,
controlled allocation-failure behavior, measured memory savings, subresource
ranges, and resource synchronization/retirement still need follow-up.
