# SMAA quality modes on SDL3 OpenGL and Vulkan — 2026-11-01

## Fixture

- Debug client, SDL3, X11; generated UI/textured-quadrant scene, no NAP archive or Freelancer data.
- Matched LDR, with minimize skipped so each mode exercises initial render and resize independently of the open window-manager lifecycle issue.
- `LANCER_RENDER_CONTEXT_AA=low|medium|high|ultra` selects the SMAA preset.

## Result matrix

| Backend | Low | Medium | High | Ultra |
|---|---:|---:|---:|---:|
| OpenGL — Mesa 25.2.8, Intel Iris Xe Graphics (RPL-P) | Pass | Pass | Pass | Pass |
| SDL_GPU/Vulkan — default ICD, adapter not reported | Pass on retry | Pass | Pass | Pass on retry |
| SDL_GPU/Vulkan — NVIDIA ICD forced; RTX 5060 host | Pass | Pass | Pass on retry | Pass |

Each successful run exited 0 and passed the 96×64 and 128×80 readbacks, including the green center, four exact texture quadrants, and rich-text glyph probes. The matched-LDR Vulkan runs also reported all three SMAA subpasses completing. The first Vulkan Low and Ultra attempts timed out at the X11 resize wait while still at 96×64; one retry of each passed both sizes. This is intermittent window/resize behavior, not an AA pixel failure.

The NVIDIA-ICD runs set `VK_ICD_FILENAMES=/usr/share/vulkan/icd.d/nvidia_icd.json`, `__NV_PRIME_RENDER_OFFLOAD=1`, and `__VK_LAYER_NV_optimus=NVIDIA_only`; `nvidia-smi` identified the host GPU as GeForce RTX 5060 Laptop GPU, driver 580.196.07. The application log itself reports only `vulkan`, so the device association is based on the forced ICD environment rather than an SDL adapter string. High first timed out at 96×64, then passed both dimensions on retry.

These runs prove preset selection, pass execution and target/readback correctness. They do not measure edge-quality differences between presets or compare real Freelancer scenes. Minimize/restore remains untested here. Compact default-ICD and NVIDIA-ICD logs are stored beside this report.

## Synthetic edge parity follow-up

A follow-up low-preset smoke reads the SMAA scene input after `EndFrame` and hashes the canonicalized rectangle around the synthetic diagonal. OpenGL and Vulkan produce identical edge-region hashes at both tested sizes, while their final edge-band blend counts differ substantially:

| Size | Edge-region hash, both backends | OpenGL blended pixels | Vulkan blended pixels |
|---|---:|---:|---:|
| 96×64 | `16A2B369` | 46 | 2 |
| 128×80 | `A9C9BAE1` | 46 | 4 |

Both SMAA inputs contain zero intermediate-color pixels in the tested edge band. This isolates the observed difference to processing after scene input. A full-frame hash differs because it also includes areas outside the edge probe and is not used for this comparison. The probe uses synthetic geometry and does not establish which backend matches Retail quality.

The pass now assigns linear, clamp-to-edge samplers to all three SMAA slots, following the bundled SMAA integration guidance. This reduced the Vulkan count slightly but did not resolve the backend gap. Edge-detection and blend-weight intermediate targets still need separate readback to locate the first divergent pass. One repeated Vulkan run passed the initial frame but timed out while waiting for X11 resize; a previous run on the same build completed both sizes.

## Backend orientation correction

The edge-detection and blend-weight vertex shaders did not use the backend-dependent UV orientation already used by neighborhood blending. Applying the same orientation uniform to all three passes corrected the large Low-preset coverage difference.

After the correction, all four presets passed the matched-LDR scene and resize readbacks on OpenGL and Vulkan at 96×64 and 128×80. Each backend reports 46 mixed pixels in the synthetic diagonal band for every preset and size. The canonical source-edge hashes remain equal (`16A2B369` and `A9C9BAE1`).

Final edge-region hashes are still backend-dependent, so the images are not byte-identical. In the Low and Ultra row summaries, most per-row green-channel sums match; the remaining differences are small and concentrated around edge endpoints, at up to 25 intensity points in the sampled row band. This synthetic probe establishes close edge coverage, not Retail-scene quality or visual acceptance. Resize timing remains intermittent; retries completed successfully. The smoke skips minimize/restore.

## Reproduction

```sh
LANCER_RENDER_CONTEXT_MATCHED_LDR=1 \
LANCER_RENDER_CONTEXT_AA=ultra \
LANCER_SDL_GPU_CONTEXT_SKIP_MINIMIZE=1 \
SDL_VIDEODRIVER=x11 src/lancer/bin/Debug/net10.0/lancer --sdl-gpu-context-smoke
```

## Fresh current-build rerun — 2026-11-01

The Debug client was rebuilt from the active overlay (22 projects, 0 errors,
0 warnings). A new matched-LDR Low-preset run passed on Mesa OpenGL and on the
forced NVIDIA ICD/Vulkan path. Both completed edge detection, blend-weight
calculation, neighborhood blending and readback at 96×64 and 128×80. The
synthetic diagonal band contained 46 mixed pixels on each backend at both
sizes. Canonical input-edge hashes matched across backends (`16A2B369` at
96×64, `A9C9BAE1` at 128×80). Final output edge-region hashes remained
backend-dependent: OpenGL `9B2833A5` / `51F28A10`; Vulkan `E620194F` /
`8E98A86D`. The detailed filtered logs are [OpenGL](gl-current-build-low.log)
and [NVIDIA Vulkan](nvidia-current-build-low.log).

The OpenGL run also completed its minimize/readback phase. Vulkan minimize and
restore were skipped for this rerun; the Retail scene acceptance is still open.
No NAP archive was used by these synthetic context probes.
