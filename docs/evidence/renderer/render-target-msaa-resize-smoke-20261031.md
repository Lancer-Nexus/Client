# OpenGL MSAA resize and resolve smoke (2026-10-31)

This asset-free diagnostic exercises the production `AntialiasTarget` and
OpenGL multisample target on the active display. It does not start a game
session or package/load NAP data.

## Run

```sh
dotnet build src/lancer/lancer.csproj -c Release --no-restore \
  -p:EnableClusterIntegration=true -v:q
dotnet src/lancer/bin/Release/net10.0/lancer.dll \
  --gl-render-target-resize-smoke
```

The runtime reported OpenGL 4.6 Core Profile, Mesa 25.2.8, and Intel Iris Xe
(RPL-P). SDL3 was unavailable, so this run used the SDL2 window backend. The
driver reported a maximum of MSAA 8x; the probe selected 2x.

## Checks and result

The first draw is a warm-up frame. `GLRenderContext` refreshes the drawable
height during `SwapWindow`, which the probe needs before reading back screen
viewport output. The probe then used SDL to resize the live window from
128x96 to 160x120, then 95x71, and back to 128x96. Each drawable size was
observed in the game loop before the MSAA checks began. It then created and
released four consecutive 2x LDR
`AntialiasTarget` instances at 128x96, 95x63, 65x47, and 128x96. For each
target it checked color/depth presence, absence of stencil, cleared the
multisample target, resolved it to the default framebuffer, and read back
pixels around an opaque white rectangle edge crossing a pixel center at a
half-pixel coordinate. Each size returned dark=0, coverage=128, and bright=255.
This exercises actual MSAA edge coverage and resolve averaging rather than
only a uniform clear.

After the LDR sequence, four 2x HDR targets at the same sizes checked RGBA16F
multisample storage, color resolve, and the production ACES tone-map pass. The
sRGB clear value 0.5 was read back from the linear HDR scene as 0.2140; the
backbuffer returned grayscale 154 at three positions after tone mapping at
every size. The test first cleared the backbuffer magenta, so the readback
confirms that tone mapping replaced it. GPU work was drained before disposing
each target. All checks passed and the process exited with code 0.

This exercises actual SDL window resize, allocation, framebuffer completeness,
LDR edge coverage, LDR and HDR color resolve, HDR tone mapping, readback, target
replacement, and GPU completion on one Mesa/Intel driver. It does not inject
hardware allocation failure, exercise the full `SystemRenderer` frame graph,
or establish behavior on other drivers.

The related graph scheduling and renderer-target lifecycle regressions also
passed: 48 tests across `SystemRenderPassGraphTests`,
`RendererTargetResourcesTests`, and `RenderResourceScopeTests` using
`EnableClusterIntegration=true`. Those tests verify graph dependencies,
fallback plumbing, replacement ordering, and cleanup behavior; they are not a
full `SystemRenderer` scene run.

The separate `RendererColorSpaceTests` suite passed all 10 tests with the same
cluster-enabled Release test configuration. This confirms the CPU transfer
helpers and color-space contracts; it does not settle the remaining
real-material and retail-scene color comparisons in the renderer roadmap.
