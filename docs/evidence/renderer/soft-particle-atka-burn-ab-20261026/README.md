# Soft-particle A/B: Atka atmosphere burn (2026-10-26)

## Setup

Two Release runs used the same NAP-only application, active manifest, save,
1280×720 resolution, and camera. The renderer override was
`--render-soft-particles=off` or `on`; both runs used
`--pause-after-space-load` and deterministic `--capture-space-frame` capture.
The loaded save places the player 2050 units from Atka, inside its 2100-unit
atmosphere-burn range. Logs report the effect attached with one emitter. The
scene froze after 120 fixed render updates. HDR, bloom, and SSAO were active.

The build was `40f4d13-git (20261025)` on OpenGL 4.6 / Mesa 25.2.8 / Intel
Iris Xe. The isolated application and all 13 NAP archives are under
`Data/NAP/QA/soft-particles-renderer-20261026/`; the NAP-owned provenance and
package verification are recorded in that directory's README. `verify-active`
and each archive's `verify` command passed before and after the captures.

## Result

The plume near the ship changes between OFF and ON. In the plume crop
(`x=470..1030`, `y=420..670`), mean absolute RGB change is `(0.586, 0.521,
0.364)` and 3,845 of 140,000 pixels differ by more than 3 in at least one
channel. The planet limb and HUD control crops change much less. This supports
that the runtime toggle affects the atmosphere-burn particle scene.

## Depth-fade distance response

A follow-up sweep held the save, camera, soft-particle toggle, and capture path
fixed while varying `--render-soft-particle-distance` across its minimum,
default, and maximum values (0.05, 2, and 20). The three runs report the same
ship position and camera, with `atmosphereburn.ale` attached and one emitter.
HDR and bloom were active; SSAO and AA were off. Each read back a 1280×720
frame after 120 fixed particle-render updates.

In the plume crop, the 0.05-vs-20 comparison has mean absolute RGB change
`(1.075, 1.157, 0.913)`; 4,955 of 140,000 pixels differ by more than 3 in at
least one channel. The planet-limb and HUD control crops change much less. The
[three-way plume capture](../../../../../Data/NAP/QA/soft-particles-renderer-20261026/captures/depth-distance-sweep/plume-distance-ab.png)
shows the strongest response where smoke overlaps the ship. This confirms
that the distance setting reaches the visual path, but does not calibrate an
exact fade curve because world population and render clock vary slightly.

These are visual smoke comparisons, not depth-fade calibration. World
population details and particle populations differ between captures despite
the fixed render-update option. Other transparent materials, letterbox
viewports, fade-curve calibration, and GPU cost remain untested.

## Beam and blur scope audit

ALE motion blur is already implemented for marked particles as local
velocity-aligned stretching. It is separate from camera-wide motion blur, which
is not implemented. Soft-particle depth fade is another separate feature: the
scene depth is bound by `ParticleMaterial` and `ParticleBeamMaterial`, so it
covers particle quads and ALE `FLBeamAppearance` strips.

Procedural weapon beams use a different renderer path. Retail
`li_gun01_mark01` resolves through `li_gun01_mark01_ammo` and
`li_laser_01_proj` to the `li_laser_01_beam` `BeamSpear`. `ProjectileRenderer`
submits it through `BeamsBuffer` and `ProjectileMaterial`. Patch 2613 gives
that material a dedicated vertex shader with view depth, binds the shared scene
depth texture, and reuses the particle fragment shader's soft-depth fade for
both `BeamSpear` and `BeamBolt`.

A live NAP launch of the patched Release application reached Atka with soft
particles enabled. A targeted capture shows the two `li_gun01_mark01` beams
reaching the planet limb. ON at the default distance 2 and OFF look nearly
identical at the saturated intersection. ON at distance 20 appears darker along
the approach, but NPC and particle populations change between launches, so this
is not controlled evidence that depth fade caused the difference. The captures
and package verification are recorded in
[`Data/NAP/QA/soft-particle-projectile-depth-20261025/`](../../../../../Data/NAP/QA/soft-particle-projectile-depth-20261025/).
Beam rendering is visually confirmed; controlled fade acceptance remains open.

## Captures and runtime logs

- [OFF image](../../../../../Data/NAP/QA/soft-particles-renderer-20261026/captures/atka-burn-deterministic-off.png)
- [ON image](../../../../../Data/NAP/QA/soft-particles-renderer-20261026/captures/atka-burn-deterministic-on.png)
- [Plume A/B](../../../../../Data/NAP/QA/soft-particles-renderer-20261026/captures/atka-burn-deterministic-plume-ab-small.png)
- [OFF log](../../../../../Data/NAP/QA/soft-particles-renderer-20261026/captures/atka-burn-deterministic-off.log)
- [ON log](../../../../../Data/NAP/QA/soft-particles-renderer-20261026/captures/atka-burn-deterministic-on.log)
- [Depth-distance runner](../../../../../Data/NAP/QA/soft-particles-renderer-20261026/run-depth-distance-sweep.sh)
- [Distance-sweep QA details](../../../../../Data/NAP/QA/soft-particles-renderer-20261026/README.md#depth-fade-distance-sweep)
