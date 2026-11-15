# Retail atmosphere immersion dispatch — 2026-10-25

## Binary evidence

The inspected `common.dll` is `/home/masterbee/Dokumente/FL/EXE/common.dll`,
SHA-256 `e6c08a7cfdfc5cf8c5d00047cc0b5e361bcaf31cdd91fe89f384d5920dd8c483`.
The paired `Freelancer.exe` is SHA-256
`ea4cb797acb1a31a7841f67200fb022a056af4df7b2f7216f8ae6424cb6d1fe9`.
REA used Ghidra 12.1.4; the original files were read-only.

Retail `CSolar::get_atmosphere_immersion` at `common.dll:0x062b7d80`
(Evidence `ev_6c7175b85b8676f84c0822f420821bc1e98a0b35947002e12faa7d500651a0f4`)
returns exactly `1.0` when `atmosphere_range > 0` and squared distance from the
solar center is strictly less than `atmosphere_range²`; otherwise it returns
`0.0`. This is binary containment, not a continuous visual fade.

Retail `CShip::update` at `common.dll:0x062b11d0` (Evidence
`ev_6a8dedb0c48581542f5c0e19bd3ba6074ea9ac4c291d9d907d3b570eafd081c2`)
first calls `CSimple::update_zones`. Later it clears the ship's atmosphere
context pointer at object offset `+0x218`. If a collision/system query yields
solar candidates, it validates candidate flags, calls
`CSolar::get_atmosphere_immersion` with the ship position, and stores the first
immersing solar object at `+0x218`. This candidate loop is conditional on the
ship's collision state.

`CSimple::update_zones` at `common.dll:0x062b6090` (Evidence
`ev_4020b3ff0a60b700c17465863815763bc548dcc9cb71d015dc92c92689b2a16a`)
separately queries one position-dependent `IZone` through a system-manager
virtual call and stores its returned weight. In the inspected `CShip::update`
path that zone context scales drag. The available decompilation does not show
this path applying damage-zone damage.

## Client comparison and correction

The Client's `GameWorld.InAtmosphere` uses the same sphere center and
`AtmosphereRange`, but previously treated `BoundingSphere.Contains(...) ==
Intersects` as inside. `BoundingSphere.Contains(Vector3)` returns `Intersects`
when distance equals radius, while Retail's strict squared-distance comparison
excludes that boundary. Patch 2587 changes the Client to use the same strict
`distance² < radius²` predicate.

The Client damage path is separate: `GameWorld.ZoneDamageAt` currently sums
damage values from every zone containing the sampled position, and
`ServerWorld.ApplyDamageZones` applies that sum to ships each server tick. The
Retail evidence above does not establish how its simulation applies
`ZONE.Damage`, how overlapping damaging zones are prioritized, or whether
`CShip::update`'s atmosphere-context pointer affects damage. A fresh Ghidra
procedure-name search for `zone.*damage|damage.*zone|damage.*solar` in
`common.dll` returned no matches (Evidence
`ev_d27d040e55a5585e2c0ebb2bb9b8e72f91142cf8006cdbe378e1b9778ef0d54`); this is
only a limit of recovered names, not proof the behavior is absent. A Retail
runtime observation or a recovered damage consumer is still required before
changing the Client's overlapping-zone damage rule.

A fresh Retail EXE RTTI-string search found only the defined string
`.?AUIZoneImmersion@Universe@@` among the queried zone-class pattern (Evidence
`ev_ac945ade6f3b8e220ea2b78cd49c659383f078d6ef55fd5c1553a5b614a1b428`). This
also does not identify a concrete zone-damage implementation.

## Static overlapping-damage-sphere inventory — 2026-10-25

A read-only data audit scanned 69 top-level system INI files in both the
Retail and NAP trees. It found 147 positive-damage spherical zones in Retail
and 150 in NAP, with 14 intersecting sphere pairs in each. The full pair list
and source-file SHA-256 digests are preserved in
`Data/NAP/QA/atmosphere-frozen-20261025/damage-zone-overlap-20261025/`.

The same solar intersections occur in both data sets:

| System and zones | Retail and NAP geometry | Damage values |
|---|---|---:|
| BR06 `sun1_death` / `sun2_death` | Radius 10,000 each; center distance 10,780.067; overlap depth 9,219.933 | 10,000/s each |
| BW06 `sun1_death` / `sun2_death` | Radius 6,000 each; center distance 11,994.717; overlap depth 5.283 | 10,000/s each |
| BW06 `sun2_death` / `sun3_death` | Radius 6,000 each; center distance 11,844.445; overlap depth 155.555 | 10,000/s each |

This static geometry uses `size` as the sphere radius and checks whether center
distance is less than the sum of radii. Client `GameWorld.ZoneDamageAt` sums
all containing zone damage, so in the BR06 intersection its source-level result
is 20,000 damage/s. This proves that the Client encounters a consequential
overlap in the matching Retail/NAP content; it does not prove Retail sums those
values or uses the same boundary/priority rule. The 14-pair count also includes
other damaging spheres, including weak radiation/exclusion zones; ellipsoids
and other shapes are outside this audit.

REA's GNU objdump symbol-table inventory for Retail `server.dll`
(SHA-256 `9f4c1ebdcdb4784cbe21e4dd419592e669653bde63835ada41bf9dec947abbd8`)
reported `no symbols` (Evidence
`ev_b6514fe80b0fcab4ec539fd441012554c144c8681c531daefc605658913fbb02`).
That bounded result does not establish the behavior is absent. Retail
zone-damage accumulation or selection remains unresolved pending a recovered
consumer or controlled Retail observation.

## Retail single-player import boundary — 2026-10-26

The inspected Retail `Freelancer.exe` (SHA-256
`ea4cb797acb1a31a7841f67200fb022a056af4df7b2f7216f8ae6424cb6d1fe9`) has
static imports for `Common.dll`, `DALib.dll`, `Movie.dll`, `DACOM.dll`, and
Windows system libraries. It does not list `server.dll` in its PE import
table. This narrows the earlier `server.dll` export audit: its multi-zone
`System::InZones` API is not directly imported by the Retail single-player
executable, so that API alone cannot establish single-player damage behavior.

The executable does import selected zone and solar helpers from `Common.dll`,
including `Universe::get_zone`, `CSolar::init`, and `CSolar::ReadObj`. These
imports establish access to zone and solar data, but they do not reveal the
runtime consumer of `ZONE.Damage` or its rule for overlapping zones. The
bounded import listing is preserved in
`Data/NAP/QA/atmosphere-frozen-20261025/damage-zone-overlap-20261025/retail-freelancer-imports.txt`.
Retail overlap behavior therefore remains unresolved; the Client's additive
rule is left unchanged pending a controlled Retail runtime observation or a
recovered single-player damage consumer.
