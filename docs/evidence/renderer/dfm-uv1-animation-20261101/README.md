# Skinned DFM UV1 MaterialAnim runtime evidence

This verifies UV1 surface-map sampling and a nonidentity `MaterialAnim` in a
real skinned DFM material draw through the production SDL_GPU `PBR_Skinned`
shader. Both runs used the active package snapshot at
`Data/NAP/.runtime-test-stage/dfm-uv1-materialanim-20261101/application`.
`nexus-pack verify-active` succeeded immediately before each launch.

## NAP inputs and material selection

The archive was built from four files staged under `Data/NAP/` only. Their
source paths and SHA-256 hashes are recorded in [NAP provenance](nap-provenance.json);
the verified active manifest and package digest are in [active-manifest.json](active-manifest.json).

- DFM: `Models/characters/bodies/ku_kym_body_gen.dfm`
- Surface catalog: `fx/SurfaceMaps.ini`
- Map library: `fx/normalmaps_ships.txm`
- QA workspace map: three `kukym*.tga` materials mapped to the available
  `nm_li_elite_hull`, `rt_li_elite_hull`, and `mt_li_elite_hull` maps with both
  normal and PBR UV channels set to 1.
- Selected LOD0 material: `ku_kym_body_3` / `kukym3.tga`; 1,842 face-group
  corners and 28 bone matrices (1,792 bytes). The asset has UV1 and UV1 corner
  indices in all six LODs.

The LI hull maps are a diagnostic assignment, not original Kusari character
maps. They make the real NAP DFM UV1 and normal/BC4 sampling path observable.
The smoke draws the selected face group; it does not capture every material
group in the body.

## Runs and result

The client was built with .NET 10 Debug: 22 projects, 0 errors, 31 warnings.
The GPU backend was SDL3 SDL_GPU/Vulkan on X11. Each command exited 0 and
reported 4/4 geometry coverage probes. Each run loaded the NAP BC5 normal and
BC4 roughness/metallic maps and submitted the real skinned DFM geometry and
bone buffer to the production PBR draw.

- [Identity `MaterialAnim`](uv1-static.png)
- [Injected nonidentity `MaterialAnim`](uv1-animated.png)
- [Absolute pixel difference](uv1-animation-difference.png)
- [Pixel metrics and image hashes](metrics.json)
- [Identity run log](uv1-static.log)
- [Animated run log](uv1-animated.log)

The static pass uses `(0, 0, 1, 1)`; the animated pass injects
`(0.17, -0.11, -0.65, 1.35)`. The 640×360 frames differ at 15,530 pixels
(6.740451%); RGB RMSE is 14.446893/255. The center sample changes from
`(37, 43, 58, 255)` to `(22, 24, 20, 255)`.

## Scope and remaining work

This is a real selected DFM face-group draw with UV1 tangents, UV1 PBR selectors,
skinning, authentic NAP geometry/textures, and an injected animation uniform.
The DFM smoke previously captured only its synthetic CPU-reference triangle;
this change now renders and captures the actual DFM material draw separately
from that control triangle.

The injected vector is a controlled diagnostic and does not prove which
`MaterialAnim` keys the original character assets contain or their runtime
clock/timing. The temporary borrowed hull maps are not a character-quality
assessment. Original animation data and representative in-game DFM material
acceptance remain open.
