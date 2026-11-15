# Legacy environment-map ModelViewer A/B (2026-10-23)

## Runtime

LancerEdit Release `40f4d13-git (20261023)` loaded the LI Elite CMP from
`Data/NAP/Models/ships/liberty/li_elite/li_elite.cmp`. The editor ran against
the isolated application root
`Data/NAP/QA/legacy-envmaps-rtx5060-20261023/modelviewer-legacy-ab/` on an
NVIDIA GeForce RTX 5060 Laptop GPU, driver 580.196.07, OpenGL 4.3.0.

The root contains the Release editor, the `EXE` files and 13 NAP archives.
The active snapshot was verified before launch; the verification output is
[`prelaunch-verification.log`](../../../../../Data/NAP/QA/legacy-envmaps-rtx5060-20261023/modelviewer-legacy-ab/prelaunch-verification.log).
The active manifest SHA-256 is
`3ab8e3b80092665679e8838e56c78c7113894ee4cddc11d77db1244fa1788d61`.
The manifest and archive inputs were under `Data/NAP/`; isolated XDG
configuration, data, cache and state directories were also under the QA root.

## Same-session comparison

The same ModelViewer tab, LI Elite, camera, Lit mode, ambient color and
`envcube_sun` preview cube were used throughout. The selected cube loaded as a
`TextureCube`; the PBR environment-reflections checkbox remained off. Only
Legacy environment maps was changed, in the order ON, OFF, ON repeat.

| Capture | SHA-256 |
|---|---|
| [ON](../../../../../Data/NAP/QA/legacy-envmaps-rtx5060-20261023/modelviewer-legacy-ab/on-reference.png) | `d4b16e5d6fa7756a7dc75bdc6cf93e1673719c90534844b0173de48d082b7857` |
| [OFF](../../../../../Data/NAP/QA/legacy-envmaps-rtx5060-20261023/modelviewer-legacy-ab/off.png) | `042f3836f5d4e8ca2df04f8dbdbbae51bba89aed915494bd9350bc8c7bc95701` |
| [ON repeat](../../../../../Data/NAP/QA/legacy-envmaps-rtx5060-20261023/modelviewer-legacy-ab/on-repeat.png) | `ab5cccd9ba78074cbf72ca895690748c646b8dd2f13d88fde5fea5d2069ebe69` |

The `(330,205)-(760,420)` model crop contains 92,450 pixels. ON→OFF changed
32,908 pixels (35.5955%); RGB RMSE was 12.165722 and RGB MAE was 5.915273.
The repeated ON crop was pixel-identical. The background control crop
`(690,100)-(790,185)` and viewport control crop `(300,440)-(790,530)` were
pixel-identical across captures. This confirms that the ModelViewer toggle
reaches the legacy environment-map render path in this fixed preview.

![ModelViewer with envcube_sun and legacy environment maps enabled](../../../../../Data/NAP/QA/legacy-envmaps-rtx5060-20261023/modelviewer-legacy-ab/on-reference.png)

The result establishes live feature response, not retail reflection
calibration, correct cube orientation for every material, gameplay quality or
performance. The editor reported its SDL2 fallback while using the NVIDIA
OpenGL 4.3 renderer; this is not an SDL3 runtime result.
