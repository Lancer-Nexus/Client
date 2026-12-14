# Ku06 co-base Root alpha on RTX 5060 (2026-10-23)

This follow-up targets the large `Root` surface of `co_base_rock_large01.cmp`,
not the small `metal_deck_g.tga` doors. `solar_mat_co_base.mat` maps the Root
mesh headers to `detailmap_ast_rock02` (8 headers); the CMP material scan is
retained in `Data/NAP/QA/renderer-transparent-ku06-20261023/co-base-cmp-tree.txt`.

## Controlled runtime

Both runs used the same Release client, 1280×720 OpenGL window, RTX 5060 Laptop
GPU (`GL 4.3.0 NVIDIA 580.196.07`), Ku06 system, renderer options, and exact
`runtime.nap` SHA-256 `7758597410cdbf5ab31f48a83fef4d814d7c99932464840925d9367225c2ffff`.
The QA `newplayer.fl` starts at `(63, 0, -500)` with rotation `(0, 180, 0)`;
`Player: Spawning at 8` is present in both logs. The captures were taken about
30 seconds after `Game: Entering system Ku06`.

The retail run used 13 active NAP packages. The diagnostic run added one
verified overlay entry for `solar/solar_mat_co_base.mat`; it sets
`material library/detailmap_ast_rock02/Dc` to magenta and adds `Oc=0.6`.
The active provider read back exactly `Dc=(1,0,1), Oc=0.6`. Both active
manifests passed `nexus-pack verify-active`; the one-entry overlay passed
`nexus-pack verify`. Package inputs, including the edited MAT and QA start save,
are under `Data/NAP/` only. The active manifest hashes and archive hashes are
listed in `Data/NAP/QA/renderer-transparent-ku06-20261023/rock02-rtx5060-ab-analysis.txt`.

## Result

The retail capture shows the large textured Root surface across the frame. With
the diagnostic `Oc=0.6` overlay, that same surface remains visible with the
magenta-tinted scene behind it showing through. This confirms that the live
OpenGL material path applies MAT `Oc` blending for this large co-base material
on the RTX 5060; it also identifies the prior inconclusive hardware comparison
as a poor material-region choice, since `metal_deck_g.tga` covers only small
door geometry.

For the fixed body ROI `(x=300..1023, y=100..499)`, retail versus the `Oc=0.6`
diagnostic changed 288,952 of 289,600 pixels (99.78%) above a three-channel
threshold, with mean absolute RGB delta `(15.729, 15.314, 14.417)`. Two
same-state diagnostic captures differed at that threshold in 29,675 pixels
(10.25%), with mean absolute RGB delta `(0.313, 0.008, 2.035)`. The high
repeat pixel count is mostly low-amplitude scene variation; the channel means
and the conspicuous material-region change remain far below the retail-to-
overlay delta. The wide-scene metrics and image hashes are in the adjacent QA
analysis file.

The [side-by-side capture](../../../../../Data/NAP/QA/renderer-transparent-ku06-20261023/co-base-rock02-rtx5060-ab.png)
and [4× amplified difference](../../../../../Data/NAP/QA/renderer-transparent-ku06-20261023/co-base-rock02-rtx5060-diff-x4.png)
are generated from the raw frames retained under the QA stage. This verifies
MAT opacity for this material and GPU path; it does not establish general
transparent draw ordering or every material class.
