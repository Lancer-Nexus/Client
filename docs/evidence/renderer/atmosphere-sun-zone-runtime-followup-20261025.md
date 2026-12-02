# IW02 sun-zone runtime follow-up — 2026-10-25

## Isolated NAP setup

The initial `iw02-no-population.nap` overlay described above this follow-up was
constructed incorrectly: it reduced multi-component `density_restriction`
entries to a bare `0`. Its runtime logs contain 210 parser errors, so those
captures are retained only for traceability and are not acceptance evidence.

The corrected setup is under
`Data/NAP/QA/atmosphere-frozen-20261025/sun-zone-damage/clean-overlay-20261025/`.
Its input was copied from the NAP-owned
`Data/NAP/World/universe/systems/iw02/Iw02.ini` (SHA-256
`136707dec8616a76c0b4554a731584440ac2ec7088481d612da66d89455c6e59`). Only
`density` entries in 58 encounter zones were set to zero; all
`density_restriction` entries and the sun damage zone remain unchanged. The
resulting archive passed `nexus-pack verify`, and the cloned application's
active manifest passed `verify-active` immediately before each run. Archive
SHA-256: `8dc09cc2af8da75adda318900cc1671aee9728bcfa0a979dc34bf5826991051a`.
The clean active manifest SHA-256 is
`42d961c5aa33e2c7e6d1bc5efb192f59f69eb9639238c6bca58345bc58e3fee4`.

## Runtime result

The corrected runtime runs used the same saves and `--invulnerable=off`. Both
logs have zero `density_restriction` parse errors and contain successful
1280x720 frame readbacks.

- At `(0, 0, -4000)`, inside the 5,000-unit IW02 sun zone,
  `clean-center.png` shows the death screen.
- At `(0, 0, -5200)`, outside the zone, `clean-outside.png` shows the live ship
  and HUD. The capture diagnostic reports the ship at that position with no
  nearby objects.
- A controlled overlay changed only the same sun zone's damage from 10,000
  to 100 per second. At `(0, 0, -4000)`, the ship remained alive through 44
  loaded simulation ticks and the first-frame capture. This confirms the lower
  configured rate avoids the immediate destruction seen at 10,000/s, but the
  current capture does not quantify hull loss.

The clean captures and logs are in the QA directory above; the 100/s archive,
manifest, capture and log are in its `low-damage-20261025/` child. The original
flawed overlay and its captures remain untouched for traceability. No Retail
EULA was accepted or Retail runtime launched.

## Source path

Source inspection confirms `ServerWorld.ApplyDamageZones` samples
`GameWorld.ZoneDamageAt` each server tick and calls `SHealthComponent.DamageZone`
with damage scaled by elapsed time. `DamageZone` bypasses shields and routes hull
damage through the normal destruction path. Sphere membership for damage zones
uses `Zone.ContainsPoint`, whose Client predicate includes the exact radius
boundary (`distance <= radius`). Planet atmosphere immersion instead uses the
strict predicate `distanceSquared < rangeSquared`, matching the recovered Retail
`CSolar::get_atmosphere_immersion` check. This documents the Client's two
boundary rules; it does not establish Retail's damage-zone boundary rule. The
clean inside/outside runtime pair confirms the damage path end to end for IW02's
sun zone. The earlier 100/s
first-frame capture came from a stale QA Client DLL and is not current-build
acceptance evidence; the current Release follow-up below supersedes it.

## Retail versus selected NAP/HD solar-zone data

A read-only inventory of the Retail `DATA/UNIVERSE/SYSTEMS` tree found 46
sun-named spherical damage zones, with damage values from 100 to 10,000 per
second and radii from 3,000 to 15,000. The selected `Data/NAP` system files
contain 48 such zones. The Client code consumes the configured per-second
damage each server tick; there is no hard-coded universal sun-distance damage
curve in this path.

| System | Retail radius / damage per second | NAP radius / damage per second |
|---|---:|---:|
| IW02 | 5,000 / 10,000 | 5,000 / 10,000 |
| IW01 | 6,000 / 100 | 6,000 / 10,000 |
| BR02 | 8,000 / 1,000 | 8,000 / 10,000 |
| LI02 | 12,000 / 10,000 | 11,000 / 10,000 |

NAP also contains `Zone_Ew01_sun2_death` (radius 3,000, damage 10,000/s) and
`Zone_Ew06_sun2_death` (radius 7,000, damage 10,000/s), which have no matching
Retail sun-named zones. Data repository documentation records the HD-pack
decision that imported HD logic values apply; these differences therefore
describe the selected HD/NAP content baseline, not a missing runtime feature.
The source INI files are maintained under `Data/SDK/`; NAP mirrors those files.

A complete top-level system-file inventory normalized system directory and zone nickname case-insensitively. All 46 Retail records map to NAP records; none is missing, and NAP adds only the two EW zones listed above. Of the 46 matches, 43 agree in `shape`, `size`, and `damage`; only IW01, BR02, and LI02 differ in `size` or `damage`. The inventory covered 40 systems in each tree and did not recurse into `BASES` subdirectories. This establishes a content comparison for those fields, not Retail simulation behavior.

## Provenance of the three selected HD differences

The current SDK and NAP values for IW01, BR02, and LI02 are not an accidental
NAP-only drift: both trees contain the same selected values. Data repository
commit `0f53d7d` (`Import HD pack INIs into SDK (phase 3)`) changed those SDK
records from their pre-import values to the HD values. A read of each record at
the commit's parent and at the commit confirms:

| System / field | Before HD import | Imported and current SDK/NAP |
|---|---:|---:|
| IW01 damage per second | 100 | 10,000 |
| BR02 damage per second | 1,000 | 10,000 |
| LI02 radius | 12,000 | 11,000 |

`Data/SDK/changelog.md` records the HD INI import and says HD values apply;
`Data/TODO-hd-pack.md` records the explicit decision that HD gameplay values
win. The source-level client path correctly consumes those configured values,
so restoring Retail numbers in Client code or silently changing only NAP would
contradict the selected data baseline. Any future change to these three records
requires revisiting the Data repository's HD-content decision, not a renderer
or damage-code parity fix.

The source path has a concrete distance-boundary contract: `ZoneDamageAt`
adds the configured damage rates for every zone containing the ship, and
`ApplyDamageZones` multiplies that sum by the server tick duration. Thus each
sphere applies a constant configured rate inside its boundary; this path has no
continuous distance-based falloff. Overlapping zone rates are additive in the
Client. The Retail data inventory proves matching zone shapes/rates for most
systems, but it does not prove Retail's overlap rule or exclude a separate
Retail falloff path.

The clean IW02 inside/outside pair proves the matching 10,000/s Retail/NAP
case. The current Release 100/s follow-up confirms gradual damage and eventual
destruction: the ship remains present with a visibly reduced red hull bar at
about five seconds after entering IW02, and the death screen is visible by ten
seconds. The server log records world shutdown about thirteen seconds after
entry. This is a wall-clock bracket; the run also dropped stale simulation
ticks. Numeric hull telemetry and the exact destruction tick remain unmeasured.
The earlier 44-tick 100/s result used a stale QA DLL and is excluded. A separate
current Release 1,000/s run shows the death screen in the first valid capture
after a black transition frame; the capture labels are wall-clock offsets from
the spawn-log match, not simulation ticks. This confirms eventual destruction
for that configuration but does not measure hull points or the destruction
tick. Current Release NAP-only runs also confirm destruction in the HD-specific
EW01 and EW06 sun2 zones; additional HD-zone runtime cases remain open. See the
current-build capture records under
`Data/NAP/QA/atmosphere-frozen-20261025/sun-zone-damage/`.
Retail file hashes:
IW02 `db4b8b77df87c167041211c906956cd19dd28b6814cf48a87a5cbeae979244ad`,
IW01 `9d8b95b209cc6379ecc9e804bcc768d699e5c47d349748340d08cf1901ae7410`,
BR02 `401796bce8d74cf5628dfd46d3cd38802661f98a4f409f7f6b57d8b757c42047`.
NAP file hashes: IW02 `136707dec8616a76c0b4554a731584440ac2ec7088481d612da66d89455c6e59`,
IW01 `2c293824ab88e183d6d5c765306d0bf752962a9d79f8211486a5573a508b8d4b`,
BR02 `e4c96e556f5b304bd100f291883dc4a8498a0e1a7eb0e69c15cb7c418931b871`.

## Additional EW01 HD sun-zone runtime

A current Release NAP-only run also checked `Zone_Ew01_sun2_death`, a
3,000-unit sphere with 10,000 damage/s and no Retail sun-zone counterpart. The
first save placed the ship at the zone center, which also lies inside the
`sun_2000` solar body; the first-space-frame capture found it outside the zone.
The cause of displacement was not isolated, so that run is excluded. The
corrected save starts 2,500 units from the solar center, within the damage
sphere but outside the solar body. The internal first-space-frame diagnostic
confirms the ship remains at
that position and identifies `Ew01_Sun2` at the expected center. The ship is
alive in the one-second capture and the death screen is visible at ten seconds
and remains visible at twenty seconds. This confirms the configured HD zone
damages and destroys the ship in the current Release build.

The startup dropped 29 stale client simulation ticks. Capture offsets are
wall-clock brackets after the spawn log, not simulation ticks; numeric hull
loss and the exact destruction tick remain unknown. Archive, save, manifest
checks, logs and captures are retained under
`Data/NAP/QA/atmosphere-frozen-20261025/sun-zone-damage/ew01-hd-zone-20261025/`.

The EW06 run checked `Zone_Ew06_sun2_death`, a 7,000-unit sphere with
10,000 damage/s and no matching Retail sun-named zone. The controlled save
started 2,500 units from the zone center, outside the `sun_2000` body. The
internal first-space-frame diagnostic confirms the ship remained at that
position and locates `Ew06_sun_1000_1` at the zone center. The first
wall-clock capture at about one second after the spawn-log match shows the
death screen; it remains visible at four, ten and twenty seconds. This
confirms destruction in the current Release build for this NAP/HD zone.

Startup dropped 23 stale client simulation ticks, so capture offsets do not
measure simulation time. Numeric hull loss and the exact destruction tick
remain unknown. The server logged `Shut down world Ew06 (Unknown)` shortly
after spawn; the log does not identify the cause. Archive, save, manifest
checks, log and captures are retained under
`Data/NAP/QA/atmosphere-frozen-20261025/sun-zone-damage/ew06-hd-zone-20261025/`.


## EW06 Sun2 controlled gradual-damage run

A second current Release NAP-only run used the same EW06 spawn and zone but
changed only `Zone_Ew06_sun2_death` from 10,000 to 100 damage/s in a one-entry
QA overlay. The ship remained at `(147500, 0, -130000)`, 2,500 units from the
Sun2 center, inside the 7,000-unit zone and outside the `sun_2000` body. At the
first-space-frame readback, `atmosphereBurn` was active and attached with one
emitter; the capture visibly shows its pale trailing plume. At the four-second
wall-clock capture the ship was alive with a visibly reduced red hull indicator
and the plume remained visible. By ten seconds the death screen was present.
This supports gradual damage and eventual destruction in the EW06 NAP scenario,
and shows the atmosphere burn effect active near Sun2. It does not establish
planet-atmosphere appearance or Retail parity.

The run dropped 22 stale simulation ticks, so these are wall-clock brackets,
not exact simulation timing. Hull telemetry and the destruction tick remain
unknown. The server later logged `Shut down world Ew06 (Unknown)` without
identifying a cause. QA inputs, manifest checks, hashes, logs and captures are
under
`Data/NAP/QA/atmosphere-frozen-20261025/sun-zone-damage/ew06-low-damage-20261025/`.


## EW06 atmosphere-to-damage boundary

A current Release NAP-only pair used the unmodified EW06 system file and
`--invulnerable=off`. The Sun2 object has `atmosphere_range=8000`; its spherical
damage zone has radius 7,000 and damage 10,000/s. At radius 7,200, the ship
remains alive in the one- and four-second captures while the internal
first-space-frame state reports the attached `atmosphereburn.ale` effect with
one emitter. At radius 6,900, the first valid capture around one second shows
the death screen. Both diagnostics retain their configured save positions and
confirm the atmosphere effect is active. This brackets an atmosphere-only
interval before the damage boundary and destruction after zone entry.

The outside and inside launches dropped 20 and 22 stale client simulation
ticks respectively; the times are wall-clock capture offsets, not simulation
ticks. The inside run logs
`Shut down world Ew06 (Unknown)` without a stated cause. The one-entry overlay,
saves, manifest verification, logs and screenshots are documented under
`Data/NAP/QA/atmosphere-frozen-20261025/sun-zone-damage/ew06-boundary-20261025/`.
This is current Release NAP evidence, not Retail parity.


## Atmosphere-entry voice boundary fix

Source review found that environmental voice playback followed the prioritized
warning enum (`SunCorona > Atmosphere > Radiation > Clear`). On EW06 Sun2,
leaving the 7,000-unit damage sphere while remaining inside the 8,000-unit
atmosphere changed the enum from `SunCorona` to `Atmosphere`, incorrectly
playing `EnteringAtmosphere` even though the ship had not crossed the atmosphere
boundary in that update.

`SpaceGameplay` now samples `world.InAtmosphere(position)` separately and only
plays `EnteringAtmosphere` when that boundary changes from outside to inside.
The warning priority and radiation/sun-corona lines remain state-based.
This is a source-level correction; runtime audio capture and direct Retail voice
parity remain unverified.

## Invulnerability scope for solar-zone QA

The Client's `SHealthComponent.DamageZone` passes hull damage through
`HandleHullDamage`. When `Invulnerable` is set, that shared handler clamps ship
health to a floor of 9% of maximum health; it does not disable the zone tick or
its damage processing. `DamageZone` then separately damages eligible mounted
equipment, skipping damage caps, weapons, missile launchers, mine droppers, and
children marked invincible. Therefore `--invulnerable=on` protects the ship from
solar-zone destruction but is not equivalent to disabling solar damage or
protecting all equipment. The documented sun-zone runtime cases use
`--invulnerable=off`; this behavior statement comes from current source
inspection and has not been separately runtime-tested.

## Reproducible BR06 overlap probe point (2026-10-25)

The Retail and NAP BR06 inputs place `Zone_Br06_sun1_death` at `(0, 0, 0)`
and `Zone_Br06_sun2_death` at `(-7780, 0, -7462)`. Each is a spherical
10,000-unit zone with 10,000 damage/s and `sort=99.5`. The exact midpoint
`(-3890, 0, -3731)` is 5,390.0335 units from either center, so it lies well
inside both spheres and avoids testing a boundary. The two centers are
10,780.0670 units apart, for a geometric overlap depth of 9,219.9330 units.

At that point, current Client source predicts 20,000 damage/s because
`GameWorld.ZoneDamageAt` adds the rates of both containing zones. A
single-zone Retail rule would instead apply 10,000 damage/s. Equal `sort`
values remove a simple sort-order difference as a useful discriminator, but
the INI data does not say whether Retail sums, selects one zone, or uses some
other rule. The retained static search of the `common.dll` program found no
named zone/damage procedure; that negative search is limited by missing
original symbols and does not cover the runtime consumer in `Freelancer.exe`.

This midpoint is the suitable controlled Retail probe if a Retail runtime
session becomes available: retain an identical ship/loadout, record hull at
fixed simulation intervals, and compare the first seconds after entry. A
single death-screen capture is insufficient because both rates can destroy a
ship before the first frame. No Retail runtime behavior is inferred here, and
the Client's additive rule remains unchanged pending direct evidence.

## Client atmosphere-burn effect lifecycle cross-check

Source inspection confirms the current Client lifecycle around
`world.InAtmosphere(position)`: the first in-range update resolves
`atmosphere_burn`, loads its configured sound, creates one `AttachedEffect`,
and adds it as a child of the player. Subsequent in-range updates reuse that
child. `AttachedEffect.OnUpdate` follows the player transform and calls
`PlayIfInactive(true)` for its sound; its render update advances the particle
renderer. On leaving the atmosphere, `SpaceGameplay` removes the child,
`AttachedEffect.OnRemoved` stops its sound, and the Client clears the active
reference. The runtime evidence above confirms the attached ALE/emitter exists
in the tested EW06 atmosphere-only interval.

Retail's `Freelancer.exe` dispatch trace confirms a lookup for
`atmosphere_burn` from the ship atmosphere context and the corresponding
`atmosphereburn` visual / `atmospheric_buffeting` sound data. It does not
recover the exact effect start/stop boundary or establish that Retail uses the
same `atmosphere_range` predicate. This check found no Client duplicate-attach
or missing sound-stop path; exact Retail lifecycle parity remains open.

## Exact EW06 atmosphere-edge attachment probe (2026-10-25)

A current Release NAP-only pair sampled Sun2 at radii 8,001 and 7,999 around
its 8,000-unit atmosphere range. Both points are outside the independent
7,000-unit damage sphere. The capture diagnostics report no `atmosphere_burn`
attachment at 8,001 and an active attached `atmosphereburn.ale` with one
emitter at 7,999. The outside image has no burn plume; the inside image shows
the plume. Both ships remain alive through the four-second capture. This
runtime check confirms the Client applies its strict atmosphere containment
predicate to the local-player effect at the boundary and agrees with the Retail
`CSolar::get_atmosphere_immersion` predicate recovered from `common.dll`.
It is not a Retail visual/audio capture and does not resolve the planet-shell
Fade shader or NPC effect dispatch. Exact logs, captures, saves, package
verification, hashes, and the NAP-only reproduction script are in
[`ew06-atmosphere-exact-boundary-20261025`](../../../../Data/NAP/QA/atmosphere-frozen-20261025/sun-zone-damage/ew06-atmosphere-exact-boundary-20261025/README.md).

## Retail multi-zone query API disassembly (2026-10-25)

A read-only disassembly of Retail `server.dll`'s exported
`System::InZones` vector overload shows it obtains a per-system candidate list,
passes candidates through a zone predicate, and appends qualifying zone IDs to
the caller's output array. Retail therefore exposes an API for returning
multiple zones at one position; the separate `CSimple::update_zones` path
traced in `common.dll` selects one zone context for drag, but that does not
establish a single-zone damage rule. The `InZones` wrapper itself does not read
`ZONE.Damage` or compare `sort`, and its callers' damage behavior remains
unrecovered. The exact export addresses and retained disassembly are in the
[damage-zone overlap QA bundle](../../../../Data/NAP/QA/atmosphere-frozen-20261025/damage-zone-overlap-20261025/README.md).
The Retail binary hash remains
`9f4c1ebdcdb4784cbe21e4dd419592e669653bde63835ada41bf9dec947abbd8`; the
retained disassembly SHA-256 is
`2c3d6370bbb2ffc1dd45af255a988505266a6a5e6f699d0962d2898c0582396d`.

## EW06 Sun2 exact damage-zone boundary capture (2026-10-25)

A fresh-save comparison at radial distance 7,001 versus exactly 7,000 from
EW06 Sun2 was captured in the current Client Release with
`--invulnerable=on`. System data defines an 8,000-unit atmosphere and a
7,000-unit sphere damage zone. The outside HUD capture retains a full red
segment; at exactly 7,000 the red segment is reduced to a small remainder after
one second. This is consistent with the Client's inclusive sphere predicate
(`Distance <= Size.X`) and tick-applied zone damage. Invulnerability kept the
player alive for the capture; source inspection confirms it still permits
`DamageZone` while clamping hull damage at 9%. Both points are inside the
atmosphere, isolating only the damage-zone boundary. This confirms Client
behavior, not Retail parity; the Retail damage boundary remains unverified.
Reproduction inputs, screenshots, logs, and manifest checks are retained in
[`sun-zone-exact-boundary-20261025`](../../../../Data/NAP/QA/atmosphere-frozen-20261025/sun-zone-damage/sun-zone-exact-boundary-20261025/README.md).
