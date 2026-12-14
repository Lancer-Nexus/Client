# Production PBR HDR/LDR linear-output fixture (2026-10-23)

## Fixture

The existing SDL_GPU production PBR smoke now draws the same synthetic FVF3
fixture to the SDR swapchain and an RGBA16F scene target. The HDR GPU readback
is compared with the piecewise sRGB decode of the SDR output bytes, with a
0.02 tolerance per RGB channel and a 0.01 alpha tolerance. This directly checks
the production PBR shader's linear HDR output against its LDR display encoding.

The fixture uses generated triangle geometry and a generated diffuse texture. It
does not cover legacy material shaders, transparent effects, retail colors,
real in-game scenes, or OpenGL output.

## Build and execution

`BuildEngine` compiled the updated smoke. The Release app was copied under
`Data/NAP/QA/renderer-hdr-ldr-pixel-20261023/` and launched on Xephyr with
Mesa/Vulkan and the host Steam SDL3 runtime. The first attempt used an SDL3
library from the Steam Linux Runtime 4 platform directory and aborted during
startup (`stack smashing detected`, exit 134). Using the host-provided
`~/.steam/debian-installation/steamrt64/libSDL3.so` succeeded. Vulkan warned
that Xephyr has no DRI3 presentation support, but the smoke completed its GPU
readbacks with exit code 0.

The production PBR pixel was LDR sRGB `(200, 150, 0)` and HDR linear
`(0.5796, 0.3057, 0.0000)`. The sRGB-decoded LDR channels agree with the HDR
readback within 0.02 per channel; alpha is within 0.01. The full run output is
retained at
`Data/NAP/QA/renderer-hdr-ldr-pixel-20261023/application/pbr-hdr-ldr-smoke-hostsdl.log`
(SHA-256 `2d5aa8104f4b754b89a60b69e217497e3747096a9c7214af77cbc4de76054452`).

This validates the synthetic production PBR shader and target encodings. It
does not cover legacy material shaders, transparent effects, retail colors,
real in-game scenes, or OpenGL output. The earlier 2026-10-23 PBR fixtures
remain separately recorded for their SDR, alpha, spotlight, and shadow checks.

The command output is retained at
`Data/NAP/QA/renderer-hdr-ldr-pixel-20261023/application/pbr-hdr-ldr-smoke.log`.
