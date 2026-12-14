# NAP sun-probe occluder attempts — 2026-10-25/26

## Planet attempt: invalid isolation

Two generated NAP-only EW06 saves place the camera behind `Ew06_robot_planet`
and point it toward `Ew06_sun_1000_1`. Both camera-to-sun segments cross
`Zone_Ew06_artifacts`, linked to the asteroid field. Its ellipsoid is centered
at `(4388,0,15324)` with horizontal axes of 40,000 units; the closest segment
distances are about 11,307 and 16,738 units. The separate zone fade suppresses
the flare, so these captures do not isolate planet occlusion. The EW06 Sun2
off-axis control verifies the flare toggle.

## Controlled ship attempt: physical probe hit confirmed

Two isolated application clones use the same Release build, save, camera,
`lens-flare-zone-probe.ini`, NAP system and flare setting. The clear clone sets
both the broad EW06 radiation encounter and the narrow QA encounter density to
zero. The occluder clone disables the broad encounter and enables a 100-unit
`area_nomads` sphere near the Sun2 camera ray. Both package archives and active
manifests were verified before and after runtime captures. Package inputs are
under `Data/NAP/QA/sun-probe-occluder-20261026/`.

The capture summary now reports active sun probes, ray-hit counts, aggregate
target/current visibility and the first hit object outside the sun being
rendered. In the clear capture, EW06 Sun2 has 25 active probes and one ray hit:
probe 0 hits the star object `Ew06_sun_1000_1`; target visibility is `0.960`.
The 4 Nomad sample captures have hit counts `1, 2, 1, 1`. In sample 2, probe 0
hits the same star and probe 19 additionally hits
`spacepop_582029ea2e3646419e055361aaf6d681_2_1`. That ship is at
`(694.4964,44795.9219,-628.0746)`, about 14 units from the camera-to-sun center
ray at an along-ray distance of 999 units. Its additional hit lowers target and
current aggregate visibility to `0.920`. This confirms that the NAP Nomad
physics collider can occlude a per-star probe. Three other samples did not
intersect a ship, so the encounter is geometrically close but not deterministic.

The returned pixel change remains subtle. The Retail-matched visibility curve
feeds bead radius, and the measured `0.920` target yields only a `0.9936` radius
factor; the unobscured left-bead crop shows no pixel change above RGB magnitude
2 in this sample. A visually stronger hit and fade capture needs a fixture with
repeatable probe coverage. The baseline center hit on the target star also
remains part of the probe result; whether Retail intentionally counts it has
not been independently verified.

## Build and artifacts

`BuildEngine` completed successfully with the diagnostic change. The built
`LibreLancer.dll` was staged under the QA directory before use; its hash is
recorded in `built-release/LibreLancer.dll.sha256`. The verified package
variants, manifests, runtime logs, scripts, captures and SHA-256 inventory are
retained in
[`Data/NAP/QA/sun-probe-occluder-20261026`](../../../../Data/NAP/QA/sun-probe-occluder-20261026/README.md).

## Probe-coverage tuning follow-up

Two NAP-only encounter variants did not make the ship hit reproducible. Moving
the 25-unit test sphere to `(703,44796,-649)` produced an external ship hit in
2/4 captures. A second variant kept a 100-unit sphere at that center and raised
`density` and `max_battle_size` to 16; it produced a hit in 1/4 captures, still
with four visible Nomads per run. These observations point to random formation
placement as the remaining fixture limitation; increasing those encounter
settings did not improve coverage. The variant packages, verified active
manifests, logs, captures and replay script are retained under
[`Data/NAP/QA/sun-probe-occluder-20261026`](../../../../Data/NAP/QA/sun-probe-occluder-20261026/README.md).

The controlled variants' left-bead crop `(500,300)–(690,430)` confirms the visual
fixture is still confounded. The tight-zone runs have zero changed pixels above
RGB magnitude 2 (maximum 1–2). Dense-zone runs have `0, 453, 514, 0` pixels above
2 (maxima `1, 13, 20, 1`), but one changed crop has no external probe hit.
Randomized scene content can therefore change this crop independently of the
ray-hit result; these pixel deltas are not accepted as flare-fade evidence.


## Deterministic static Solar collider

A NAP-only `[Object]` using `planet_crater_800` replaces the randomized
encounter in a separate clone. Its fixed sphere is positioned about 30,000 units
along the EW06 Sun2 sightline. Four independent runtime captures all report
25 active probes, 13 ray hits on `QA_Ew06_static_probe_occluder`, zero zone fade,
and target/current visibility `0.480`; the clear capture reports one star
self-hit and `0.960`. This verifies stable partial physical probe occlusion with
no NPCs. The Retail-matched radius equation yields factor `0.7296` at 0.48.

The flare crop changes substantially versus the clear image, but the large
central difference includes the test moon's opaque rendered disk. The left-bead
region also changes (2,208 pixels above RGB magnitude 2, maximum 20), though
that crop difference is not isolated from other renderer contributions. The
fixture now proves the geometry and gives repeatable hit telemetry; a Retail
reference image or controlled flare-only comparison is still needed to claim
visual parity. Full inputs, captures and package verification are recorded in
[`Data/NAP/QA/sun-probe-occluder-20261026`](../../../../Data/NAP/QA/sun-probe-occluder-20261026/README.md).
