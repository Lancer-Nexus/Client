# Asteroid band: Retail static comparison (2026-10-30)

## Finding

The Retail client does more than parse `[Band]`'s `render_parts` and `fade`.
Ghidra shows both values being read during band geometry preparation. In the
current Client source, the band is drawn as a fixed 20-sided open cylinder.
`RenderParts` partitions its sides into contiguous draw ranges, clamped to 1–10;
all ranges are still drawn each frame. This approximates Retail part batching at
the fixed Client geometry resolution, but does not reproduce generated segment
counts or frame-level part dispatch. `Fade` remains unused, and the meaning of
each `fade` component is not yet established. Retail `[ExclusionBand]`
records are stored as separate zone-associated band objects and the field draw
dispatcher sends matching part ranges through the shared band draw routine.

## Retail evidence

- `Freelancer.exe` SHA-256:
  `ea4cb797acb1a31a7841f67200fb022a056af4df7b2f7216f8ae6424cb6d1fe9`
- `common.dll` SHA-256:
  `e6c08a7cfdfc5cf8c5d00047cc0b5e361bcaf31cdd91fe89f384d5920dd8c483`
- REA / Ghidra 12.1.4; retained analysis export and detailed notes are under
  `/home/masterbee/Dokumente/FL/reverse-engineering/librelancer/`.
- `Freelancer.exe` `FUN_0054c630` reads `render_parts`, converts it to an
  integer and clamps it to at least 1. It stores that value at object offset
  `+0x58`. The same parser reads four `fade` floats into offsets `+0x64` through
  `+0x70`.
- `FUN_0054c8b0` scales those four values by the band scale and uses `+0x58` to
  allocate and iterate a generated-part array. It clamps the part count to at
  most half the generated segment count. `FUN_0054cfb0` consumes the generated
  geometry and material/color inputs. Geometry preparation samples zone
  geometry through virtual calls, builds a ring from radial segments, and
  creates part ranges from `render_parts`. This establishes that both settings
  affect generated band data, but not the exact visual meaning of the four
  `fade` values.
- `FUN_00520850` handles `ExclusionBand` by allocating and initializing a
  separate band object, appending it to the field's band collection, parsing
  its band properties through `FUN_0054c630`, and resolving its `zone` entry
  through `Universe::get_zone`. The parser function's direct caller is
  `FUN_00520850` (Evidence `ev_3fe4f1b28c4d946a6fd2dd3cec41e2395f66b780c7be5dca36f1b64aaf1a331b`
  and `ev_e0d114a39945bcc59a45f82f5af8fa476fde84e4e47915fca060468917b171fd`).
  The primary `[Band]` branch calls geometry preparation `FUN_0054c8b0`
  directly (Evidence `ev_1a92e81295a322ab7b883f814396a59a4037b12a0e9988fd19a060cfb5ce99d6`);
  the `[ExclusionBand]` parse branch does not prepare geometry immediately.
  The later field draw dispatcher `FUN_00522850` selects primary band parts
  by the current part index, then iterates the stored exclusion-band vector.
  For each item it checks the item's start index at offset `+0x5c` and count at
  `+0x58`; a matching range calls the shared `FUN_0054d4e0` band draw
  routine. That routine prepares its geometry through `FUN_0054cfb0` if needed
  and submits the generated triangles (Evidence
  `ev_1ae3d5ce212e1cdb19ec0b41fafd0e0f41901c31443cac92edbfec86d2e17f91`,
  `ev_2a5e7890ba01929bfca6edeaa410a53abaace2d6484b59b5ba340d59d8058cfa`,
  and `ev_83f89e79ea12b478de172461e6bfe448266e963576bb7181d33856e4d0bd3aa1`).
- SDK example `Data/SDK/solar/asteroids/Br01CornwallRockAsteroidField.ini`
  sets `render_parts = 6` and `fade = 1, 1.35, 15, 17`. These are SDK values;
  the exact INI was not available in the local retail DATA installation.

The unmodified REA evidence bundle is
`/home/masterbee/Dokumente/FL/reverse-engineering/librelancer/exports/2026-10-30-asteroid-band-retail-rea.json`.
It includes Evidence IDs `ev_ac33a8cf7f90e81a19078322899cd7ebd045021ef89639b58432d6a783632521`,
`ev_5f254980d8e3371fc2da92979e5dbb25aff34f2059f38c1d3ecc80739e09dcae`,
`ev_a6a075a12583a1dbf4fa1a05562e2f9551a2d5cbbdbca5297bf1fd04ed9c0904`, and
`ev_2a372fc36ab9bef4ab5e902309a7c85c1caf47bb05c3dba1a76227f47ea6c9da`.
The focused follow-up bundle for exclusion-band parsing and geometry data
(eight Evidence records) is
`/home/masterbee/Dokumente/FL/reverse-engineering/librelancer/exports/2026-10-30-asteroid-band-exclusionband-followup.json`.
The draw-dispatch follow-up bundle (seven Evidence records) is
`/home/masterbee/Dokumente/FL/reverse-engineering/librelancer/exports/2026-10-30-retail-exclusion-band-draw-dispatch.json`.
The part and fade review (five Evidence records) is
`/home/masterbee/Dokumente/FL/reverse-engineering/librelancer/exports/2026-10-30-retail-band-part-fade-review.json`.

## Client source comparison

`AsteroidFieldRenderer` draws the band using a 20-sided `OpenCylinder` and
consumes `Height`, `OffsetDistance`, `Shape`, `ColorShift`, and `TextureAspect`.
`RenderParts` partitions the 20 cylinder sides into contiguous draw ranges
(clamped to 1–10); `Fade` remains unused.

## Client comparison and remaining work

`AsteroidFieldRenderer` supports a primary band and zoned exclusion bands on
spherical or ellipsoid zones. It draws each with a fixed 20-sided
`OpenCylinder` and consumes `Height`, `OffsetDistance`, `Shape`,
`ColorShift`, and `TextureAspect`. It uses `RenderParts` to partition the
20 sides into contiguous draw ranges, clamped to 1–10 ranges, and still draws
all ranges each frame. This mirrors Retail's part batching at the Client's
fixed geometry resolution; it does not reproduce the Retail-generated segment
count or frame-level part dispatch. `Fade` remains unused.

Determine the four `fade` values' visual effect and compare matched Retail and
Client captures before implementing the remaining geometry changes. No runtime
or visual parity claim is made by this static analysis.

## Retail fade consumer trace (2026-10-31)

A follow-up across the exported Retail functions closes the earlier data-flow
gap. `FUN_0054c630` parses the four `fade` values into band-object offsets
`+0x64`, `+0x68`, `+0x6c`, and `+0x70`. `FUN_0054c8b0` multiplies each by
the parsed band `height`, then halves the height for the generated ring's
vertical vertex coordinate. Thus the fade values are radial camera-distance
threshold multipliers of band height.

At update time, `FUN_0054d410` supplies the camera-position vector and calls
`FUN_0054c420` for each generated vertex with the four thresholds squared. The
consumer compares squared camera-to-vertex distance: alpha is zero below
`fade[0]`, rises linearly in squared distance through `fade[0]..fade[1]`, stays
full through `fade[1]..fade[2]`, falls linearly through `fade[2]..fade[3]`, and
is zero beyond `fade[3]`. It then applies a two-sided normal/view term: absolute
dot below `0.3` zeros alpha; `0.3..0.5` multiplies alpha linearly from zero to
one; `0.5` and above leaves it unchanged. The caller in `FUN_00522070` gets
the position vector from the view object before invoking the updater.

The Client previously ignored the parsed `AsteroidBand.Fade` values, used a
hard-coded `12000` distance fade, and scaled the cylinder's local half-height
`0.5` by `height/2`, making the resulting full height `height/2`. Patch 2696
passes `fade * height` to the band shader, applies the Retail distance and
normal/view curves per pixel, and scales the local half-height by `height` so
the full cylinder height matches Retail. The Client uses a 20-side cylinder
and evaluates fade per pixel; Retail evaluates it per generated vertex, so
geometry density and interpolation are still not identical. A matched Retail /
Client capture remains required for visual parity.

## Retail input profiles (2026-10-31)

A read-only inventory of the 158 top-level `*.ini` files in
`DATA/SOLAR/ASTEROIDS` found 74 `[Band]` and three `[ExclusionBand]` sections,
with 14 distinct four-float `fade` tuples. The inventory digest is
`c44bccd84b0a4cc094ef78fcd1780dfd220e8bafb2f4cd429754e417a3f8352a`, computed
by hashing each sorted filename, a NUL separator, and that file's SHA-256.

| Count | Retail `fade` tuple | Example section |
|---:|---|---|
| 35 | `1, 1.35, 15, 17` | `br01_cornwall_rock_asteroid_field.ini` `[Band]` |
| 16 | `0.8, 1.25, 15, 17` | `br04_ld14_rock_asteroid_field.ini` `[Band]` |
| 5 | `1, 1.35, 10, 11` | `li01_pittsburgh_debris_field_001.ini` `[Band]` |
| 5 | `1, 1.35, 10, 14` | `li03_cheyenne_rock_asteroid_field.ini` `[Band]` |
| 3 | `1.1, 1.45, 10, 11` | `br01_southampton_debris_field.ini` `[Band]` |
| 3 | `1, 1.5, 15, 18` | `bw02_minefield.ini` `[ExclusionBand]` |
| 2 | `0.8, 1, 10, 11` | `br02_newgate_minefield.ini` `[Band]` |
| 2 | `1.5, 2, 10, 14` | `ku01_chiba_rock_asteroid_field.ini` `[Band]` |
| 1 each | Six remaining tuples | `iw02_sitka`, `ku03_hayate`, `ku03_ohka`, `li03_alamosa`, `li03_copperton`, `rh05_west` |

The inventory gives representative Retail profiles for choosing scenes and
checking which components vary across profiles; it does not assign semantics to
tuple components. The two common profiles `1, 1.35, 15, 17` and
`0.8, 1.25, 15, 17` are useful matched-data candidates, but their zones,
shapes, textures and geometry also differ. They are not a controlled visual
A/B by themselves.

## Patch 2696 shader validation (2026-10-31)

`AsteroidBandFadeTests` passed 8/8 with `EnableClusterIntegration=true`; that
property is needed because the existing test suite references the optional
cluster-only `EventParticipantStatusRuntime`. The test covers band-height
scaling, inner/outer squared-distance ramps, grazing-angle thresholds, and the
48-byte `BandParameters` layout. The edited `AsteroidBand.txt` bundle compiled
with `LLShaderCompiler` and `bin/builddeps/bin/dxc` to a temporary output. No
Retail/Client runtime capture was made.
