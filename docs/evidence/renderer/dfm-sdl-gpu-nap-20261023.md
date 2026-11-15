# SDL_GPU skinned DFM NAP probe (2026-10-23)

## Scope

Release client executed the production Freelancer PBR variants on SDL_GPU/Vulkan
using the `--sdl-gpu-dfm-nap-smoke` diagnostic. The model and supplemental
material maps were read through the active NAP provider. No loose Freelancer
`DATA` directory was mounted.

## Provenance and runtime

- Active snapshot: `Data/NAP/.runtime-test-stage/dfm-gpu-nap-20261019/application`
- Package: `dfm-qa-20261019`, UUID
  `d8961bcd-51bc-24c5-8660-a64988bdbca5`, 7 entries, 37,128,596 bytes
- Archive SHA-256:
  `e8533a08b1f45e77e7d3400b6ca815badb40105b2fa88db90dfd27735fb7c32`
- `nexus-pack verify-active` and `nexus-pack verify` passed before each run.
- QA inputs are listed in
  `Data/NAP/.runtime-test-stage/dfm-gpu-nap-20261019/provenance.json`; every
  input path is under `Data/NAP/`.
- SDL3 3.4.18 was built in `/tmp` from the official release tarball, SHA-256
  `9c75cf16330322c217dedd2e0609f1124f1b54b8633e763467b4684d0f4334a3`.
  No system package or repository source was changed for this runtime.
- GPU: NVIDIA GeForce RTX 5060 Laptop GPU, driver 580.196.07; SDL_GPU selected
  Vulkan. Resolution: 640x360.
- Client: Release, .NET 10.0.13.

## Results

Both ON and OFF runs loaded the same 618-corner skinned DFM, 28 bones, and
production PBR shader variants; both reported 3/4 real-DFM coverage probes
different from clear and presented the resulting frame.

With supplemental Surface maps ON, the run uploaded the NAP BC5 normal and
BC4 roughness/metallic mip chains. PBR triangle readbacks were
`(43,65,96,255)`, `(36,50,79,255)`, and `(43,62,89,255)`. The production PBR
sample was `(51,65,96,255)`.

With Surface maps OFF, those supplemental mip chains were not uploaded. PBR
triangle readbacks were `(34,53,79,255)`, `(28,40,64,255)`, and
`(34,50,73,255)`. The production PBR sample was `(40,53,79,255)`.

Both modes reported center sample `(23,118,174,255)`. The visible-shadow and
shadowed-PBR samples were black in both runs; those shadow readbacks do not
demonstrate a visible shadow.

## Limits

The pixel difference confirms that supplemental Surface textures reach the
production PBR shader and affect a skinned DFM draw on the RTX 5060. This
diagnostic uses a ship-hull Surface map on a character DFM and is not a
representative visual-quality comparison. It does not validate the in-game
scene graph, sun lens flare, atmosphere, transparency, or overall renderer
quality. Those visual acceptance items remain open in the
[renderer roadmap](../../renderer-roadmap.md).
