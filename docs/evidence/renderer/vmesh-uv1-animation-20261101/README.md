# UV1 MaterialAnim runtime evidence

This capture verifies a production SDL_GPU draw of a real NAP VMesh with its
second texture-coordinate set selected for supplemental surface maps. The test
used the active NAP snapshot at
`Data/NAP/.runtime-test-stage/bloom-framegraph-20261031/application`; the active
archive and manifest were verified with `nexus-pack verify-active` before each
launch. The packaged inputs came from `Data/NAP/`.

## Scene and controlled inputs

- CMP: `ships/rheinland/rh_gunship/rh_gunship.cmp`
- Material library: `ships/rheinland/rh_capships.mat`
- Part/material: `Root` / `R_dtl1Wtrm`
- Source vertex format: `FVFPosNormalTex2` (UV0 and UV1)
- NAP surface maps: normal `nm_ships_r_dtl1`; roughness and metallic are BC4
  maps. The smoke routes both normal and PBR surface maps to UV1 explicitly;
  the selected map profile otherwise uses UV0.
- Static capture uses the identity MaterialAnim uniform `(0, 0, 1, 1)`.
- Animated capture injects a nonidentity MaterialAnim uniform
  `(0.17, -0.11, -0.65, 1.35)`. This is a controlled shader diagnostic, not a
  claim that the original asset contains those animation keys.

The GPU backend was SDL3 SDL_GPU with Vulkan on X11. The solution build
completed with 39 projects and 0 errors (358 warnings); after the smoke stride
validation adjustment, the incremental client build completed with 22 projects
and 0 errors (31 warnings). Both captures read back the
production PBR draw after rendering the full real VMesh. Each reported 3/4
coverage probes differ from clear; the selected projection does not cover the
fourth probe. The PBR sample changes from `(79, 92, 71, 255)` with identity
animation to `(36, 48, 29, 255)` with the injected animation.

## Images and comparison

- [Identity animation](uv1-static.png)
- [Injected nonidentity animation](uv1-animated.png)
- [Absolute pixel difference](uv1-animation-difference.png)
- [Pixel metrics and capture hashes](metrics.json)
- [Identity run log](uv1-static.log)
- [Animated run log](uv1-animated.log)

The two 640×360 captures differ at 2,398 pixels (1.040799%); RGB RMSE is
5.34265/255 and the changed-pixel bounds are `(43, 25)`–`(167, 92)`. This
confirms that the real VMesh UV1 surface-map path responds to a nonidentity
MaterialAnim uniform in the production GPU draw.

## Scope

This verifies the VMesh UV1 GPU path and UV animation effect with authentic NAP
geometry and surface textures. It does not exercise a DFM/skinned draw, nor
reconstruct or validate the original asset's MaterialAnim keys. Those remain
open renderer acceptance work. The all-UV0 default in current surface-map
profiles also remains unchanged outside this diagnostic override.
