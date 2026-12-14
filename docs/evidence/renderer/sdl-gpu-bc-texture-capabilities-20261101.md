# SDL_GPU compressed texture capabilities and upload (2026-11-01)

## Device capability query

The SDL3 `IRenderContext` now queries sampled BC1/BC2/BC3 and BC4/BC5 format
support from the selected SDL_GPU device. The context smoke on this host
reported:

```text
Live SDLGpuVulkan IRenderContext renderer: vulkan; sampled S3TC=True, sampled RGTC=True.
```

The query asks for 2D sampled-texture support. S3TC/RGTC are reported only if
every format in the corresponding family is available. Other devices may
return false and continue through the existing CPU expansion path used by
surface-texture memory planning.

## Upload and draw path

The following Vulkan diagnostic completed with exit code 0 using the bundled
SDL3 runtime:

```sh
src/lancer/bin/Release/net10.0/lancer --sdl-gpu-dds-upload-smoke
```

The smoke uploads BC5 normal data and a two-mip synthetic DXT1 DDS through the
SDL_GPU texture path, batches seven resources, executes production Freelancer
PBR variants, completes HDR/LDR pixel readback, and drains deferred resource
retirement. It reports `SDL_GPU driver: vulkan` and exits after the retirement
fence completes. The capability context smoke also passed at 96x64 and after
resize at 128x80, including its HDR/Bloom/SSAO pixel probes; its minimize phase
was skipped because this display did not deliver the requested minimized
window state.

The host's Vulkan adapter is not identified in these logs. The DXT1 file is
synthetic, not a retail MAT or NAP asset, and the smoke does not isolate its
visual contribution from the other PBR inputs. This verifies device reporting,
compressed upload acceptance, production shader execution, readback and
resource retirement, not retail texture parity or SDL_GPU quality on other
adapters.
