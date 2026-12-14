# Planetary ring parity audit — 2026-10-26

## Retail and NAP configuration

Retail reference files are from the staged QA copy under
`Data/NAP/QA/retail-atmosphere-reference-20261025/retail-install`; no Retail
client runtime image was captured. The Retail EW05 system INI SHA-256 is
`2abf08effc77ea4f2c730785d11158517d04a77b0f11efd6652d88919e895dad`.
The matching NAP system INI SHA-256 is
`43b262d5191cdda886140c09dd63b31e50885222bca604f4ae59435ecbb326cf`.

Both sources define two gravity-buoy ring objects, rotated `20, 10, 0`,
linked to ring zones with sizes `18000, 7000, 500` and `15000, 5000, 500`.
The first ring uses `icering1`, the second `ring3`; both configure a
`ringdetail` layer tiled `25, 5`, opacity `0.7`, edge values `0.1/0.3`, 64
segments, and `transition_dist=100`. Both Clouds sections configure 40 puffs,
maximum distance 800, radius 80, the same purple color range, four weighted
`rock_wisp` shapes, drift 1, and near fade `175, 300`. The Retail and NAP INI
files are not byte-identical because of case, paths, and formatting, but the
ring data and values match.

The active NAP package manifest used for the Client capture has SHA-256
`a24c43f274622c2e2af8ca9d2065af918ab79b5b02b8ee858d3da6b6b2ef9be2`. Its
`system.nap` contains the EW05 system and both ring INIs; `material.nap`
contains `solar/rings/rings.txm`; `world.nap` contains the EW05 system. All
13 archive files passed `nexus-pack verify` before launch. This app package set
was copied under `Data/NAP/QA/planetary-ring-compare-20261026` from the
NAP-provenance QA set documented in
`Data/NAP/QA/soft-particles-renderer-20261026/README.md`; the current Release
Client binaries were copied from the build output.

## Client capture

The NAP-only Release client loaded EW05 in standalone mode with local
invulnerability and completed a 1280x720 OpenGL readback. The capture is
`Data/NAP/QA/planetary-ring-compare-20261026/captures/ew05-rings-6000.png`,
SHA-256
`0f7d440f3b18b1fb2fe55e6eb533053ec7bbcc6df9ca0482be66e8aa17fc4fa5`.
The runtime log records ship position `(0,0,-6000)` and a successful readback.
This position is 6000 units from ring center, outside the configured 800-unit
puff maximum distance. The camera is nearly edge-on across the ring plane, so
the render appears as a narrow horizontal line; this is not useful to compare
texture detail or puff appearance.


## Renderer implementation and limits

The current patch series includes patches 2634 and 2635. The implementation
parses the ring INI and atlas panels, creates a procedural annulus, draws
exterior/detail layers, distance fades, and configured puffs. `fade_range` is
interpreted as a sorted near/far camera-distance pair; absent that field,
`transition_dist` is treated as a fade from zero to the configured distance.
`puff_drift` is interpreted as tangential world units per second. These
semantics remain inferred because the Retail source only gives scalar values.

There is a transform question to resolve before calling this parity verified:
the game attaches `PlanetaryRingRenderer` as an extra renderer on each gravity
buoy and passes the linked `Zone`, while the renderer's `Point()` constructs
geometry from zone coordinates and rotation. `Ew05_gravity_buoy_*` and their
zones have the same authored center and rotation, but the ring renderer's
attachment transform and render ordering still need inspection in a useful
near-ring scene. The failed edge-on capture cannot validate either.

## Result

Static configuration parity is strong for the EW05 ring references, dimensions,
rotations, texture names, tile count and puff settings. Visual parity is
unverified: no Retail runtime frame was captured, and the Client screenshot
shows too little of the ring for comparison. A controlled near-ring Retail and
Client capture is still required for layer appearance, fade behavior, puff
placement/motion and transform alignment.
