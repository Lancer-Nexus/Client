# Render-resource depth targets: NAP runtime smoke (2026-10-31)

## Setup and provenance

The Release client was built from the Client worktree and copied into the
existing staged application at
`Data/NAP/.runtime-test-stage/bloom-framegraph-20261031/application`. The active
NAP package snapshot and all 14 archives were already inside that
`Data/NAP/`-owned staging directory. No loose Freelancer installation or files
outside `Data/NAP/` were used as package inputs. The app's
`packages/active.json` was verified before each launch; every archive was
verified again after the runs. Verification output and the active manifest are
preserved in
[`Data/NAP/QA/renderer-resource-target-runtime-20261031/`](../../../../Data/NAP/QA/renderer-resource-target-runtime-20261031/).

Both launches used the existing `tradelane-ring146.fl` save from the NAP QA
snapshot, standalone invulnerability, `--pause-after-space-load`, and
`--capture-space-frame`. They ran under Xephyr on Mesa llvmpipe (OpenGL 4.5,
software rendering), not a hardware GPU. The game reached Li01 and read back a
1280×720 frame. One run enabled SSAO; the second disabled SSAO while keeping
soft particles enabled. In both, the shadow diagnostic reported the
`System_LIGHT` pass with 245 depth draws and 7 alpha-test draws. Neither log
reports a sampleable-depth allocation fallback.

This confirms the graph-allocated depth targets can be exercised in a complete
standalone scene startup on the Null-tested code's OpenGL backend. The captures
are smoke evidence only: llvmpipe is not hardware validation, NPC populations
were not fixed, and these frames do not establish visual parity, soft-particle
fade quality, shadow quality, or performance.

## Runtime artifacts

- SSAO enabled, shadows and soft particles enabled: [`shadow-softparticle-ssao-xephyr-20261031.png`](../../../../Data/NAP/QA/renderer-resource-target-runtime-20261031/shadow-softparticle-ssao-xephyr-20261031.png)
- SSAO disabled, shadows and soft particles enabled: [`softparticle-depth-xephyr-20261031.png`](../../../../Data/NAP/QA/renderer-resource-target-runtime-20261031/softparticle-depth-xephyr-20261031.png)
- Runtime logs, active manifest and archive verification are beside the images.

SHA-256:

- `lancer.dll`: `9e6edac50a971b969e76c8fe439be653d9b653ce4d17ec3b170a01e416aef80d`
- Active manifest: `4dfc295434c60f3129bb88e8607c7e339131e7ca7b27ecb443fa22819829f17c`
- SSAO/shadows image: `b896db84d30dbdab3a40e9533fffaa88df719b93a190537dd40efd5a92e50601`
- Soft-particle depth image: `1ce0e680d641ff0866644a81ff5e8fc41ce51937fd89f44b277aa0b0221b88ae`
- SSAO/shadows log: `c9cc33eb7093273490d1ba0a8a53bafcf8a9a80f08778f98fe3760a88f7d3762`
- Soft-particle depth log: `476ee448726399c8cca32789c52932b59726692ce5c4f060763c04f083d0c146`
