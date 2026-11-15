# SDL_GPU HDR copy probe (2026-11-01)

The live Steam Runtime SDL3 Vulkan smoke still fails when the production copy
shader samples the RGBA16F scene target. The readable copy target's center is
`(23,118,174,255)`; the fixture-source control passes at `(192,172,0,255)`.
The HDR scene center is `(1.600,1.199,1.774,1.000)`, which should produce a
substantially brighter ACES-mapped result. A temporary raw-sample shader
diagnostic returned `(20,82,158,255)`, matching the HDR target's clear color
`(0.08,0.32,0.62)` instead of its rendered center. The production shader was
restored after this diagnostic. The clear-versus-geometry A/B showed that
sampling a bright RGBA16F clear worked while the geometry case failed. The
cause was a mismatched vertex input location: the copy vertex shader read UV at
location 2, but the FVF layout puts `Texture1` at location 3. Correcting the
location restored the expected center pixel. See
[HDR target clear/draw A/B](sdl-gpu-hdr-copy-ab-20261101.md).

The investigation also found overlapping CPU readback ranges: the 8-byte
RGBA16F sample occupied offsets 40–47 while the RGBA8 fixture probe started at
44. The fixture probe now starts at offset 48, and the corrected HDR value above
was captured after that fix. The independent UV-location correction fixes the
copy result; together the two changes make the HDR readback accurate and sample
the rendered center.

Commands:

```sh
LD_LIBRARY_PATH=/home/masterbee/.steam/debian-installation/steamrt64 \
  dotnet src/lancer/bin/Release/net10.0/lancer.dll --sdl-gpu-smoke
LANCER_SDL_GPU_COPY_TEXTURE_CONTROL=1 \
  LD_LIBRARY_PATH=/home/masterbee/.steam/debian-installation/steamrt64 \
  dotnet src/lancer/bin/Release/net10.0/lancer.dll --sdl-gpu-smoke
```

The default command now passes with the expected HDR center. The fixture
control also passes. Both runs use synthetic data without NAP assets.
