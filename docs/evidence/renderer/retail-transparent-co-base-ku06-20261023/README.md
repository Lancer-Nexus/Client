# Live retail co-base material capture (2026-10-23)

## Asset-to-scene trace

`Data/NAP/World/universe/systems/ku06/Ku06.ini` places solar object
`Ku06_01` at `(63, 0, 460)` with archetype `co_base_rock_large01`.
`Data/NAP/World/solar/SolarArch.ini` maps that archetype to
`solar/dockable/co_base_rock_large01.cmp` and
`solar/solar_mat_co_base.mat`. The MAT contains the `metal_deck_g` material
with `Oc = 0.6` and an embedded DXT1 diffuse texture, one of the five stock
materials identified by the [Retail MAT opacity scan](../material-opacity-asset-scan-20261020.md).

A QA-only `newplayer.fl` was derived from `Data/NAP/RuntimePackage/EXE/newplayer.fl`
and changed to start in Ku06 at `(63, 0, -2200)`, facing the station. Its
`StoryInfo` section was removed so the intro does not redirect the start. The
resulting runtime archive and all QA artifacts are under
`Data/NAP/QA/renderer-transparent-ku06-20261023/`; no data was taken from a
loose Freelancer installation or outside `Data/NAP/`.

## Runtime result

The Release client loaded the verified active 13-package snapshot and spawned in
Ku06. The internal 1280×720 OpenGL readback places the large co-base model in
the center of the frame. The renderer reported Mesa 4.5 Core Profile with
llvmpipe on the isolated Xephyr display. The [captured frame](../../../../../Data/NAP/QA/renderer-transparent-ku06-20261023/application/captures/ku06-transparent-mat-yaw180.png)
and [runtime log](../../../../../Data/NAP/QA/renderer-transparent-ku06-20261023/application/ku06-transparent-yaw180.log)
are retained under the QA stage.

The NAP snapshot's manifest and all 13 archives passed `nexus-pack
verify-active` and `nexus-pack verify` before launch. The source application
snapshot and generated `Runtime` package inputs are under `Data/NAP/`.

## Controlled opacity A/B

The opaque reference uses a separate NAP overlay package with the same
`solar_mat_co_base.mat`; the only data change sets
`material library/metal_deck_g.tga/Oc` from `0.59999996` to `1.0`. The retail
material and package snapshot remain unchanged. The overlay declares an
explicit override of the `material` package, and the active package snapshot
passes validation.

Both captures use the same Release build (`40f4d13-git`), Ku06 start save,
camera, 1280×720 resolution, renderer options and Mesa llvmpipe OpenGL path.
Each internal capture waits for 120 loaded, non-cutscene space frames. A second
retail-opacity run estimates run-to-run image noise.

| Region and comparison | Mean absolute RGB delta | Pixels with max channel delta > 3 |
|---|---:|---:|
| Station ROI, retail run vs retail repeat | 0.120 / 0.120 / 0.111 | 533 / 146,250 (0.36%) |
| Material core, retail run vs retail repeat | 0.175 / 0.173 / 0.161 | 498 / 96,000 (0.52%) |
| Station ROI, retail vs opaque reference | 0.645 / 0.625 / 1.817 | 26,861 / 146,250 (18.37%) |
| Material core, retail vs opaque reference | 0.946 / 0.916 / 2.647 | 26,821 / 96,000 (27.94%) |

The station ROI is `(x=445..819, y=160..549)` and the material core is
`(x=500..799, y=180..499)`. The side-by-side view and four-times amplified
pixel difference are retained as [comparison](../../../../../Data/NAP/QA/renderer-transparent-ku06-20261023/co-base-alpha-opaque-comparison.png)
and [difference image](../../../../../Data/NAP/QA/renderer-transparent-ku06-20261023/co-base-alpha-opaque-diff-x4.png).
The raw screenshots, run logs, package verification logs, region calculations
and SHA-256 inventory are under
`Data/NAP/QA/renderer-transparent-ku06-20261023/`.

On Mesa llvmpipe, the materially larger A/B pixel change than the retail
repeat confirms a visible MAT-opacity effect in that software-rendered scene.

A follow-up used the NVIDIA GeForce RTX 5060 Laptop GPU with the same scene,
resolution, build, active package data and renderer options. It captured a
retail repeat and the verified opaque overlay. In the material core, retail vs
repeat changed 897/96,000 pixels (0.93%) above the three-channel threshold;
retail vs opaque changed 574/96,000 pixels (0.60%). Mean absolute RGB deltas
were 0.694/0.683/1.199 for the repeat and 0.478/0.468/0.858 for the opaque
comparison. The hardware A/B is therefore below observed repeat noise and is
inconclusive. The active material provider was separately checked to return
`Oc=0.59999996` for the retail package and `Oc=1` for the overlay. Logs,
captures and package verification artifacts are retained under
`Data/NAP/QA/renderer-transparent-ku06-20261023/`.

Neither result establishes general transparent draw ordering for other assets
and effects; NVIDIA hardware opacity behavior still needs a diagnostic capture
that confirms the target draw/material is the one being measured.
