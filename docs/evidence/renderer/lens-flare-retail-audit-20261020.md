# Retail-Lens-Flare: Daten- und Parser-Audit (2026-10-20)

## Retail-Daten

Die NAP-eigene `World/solar/StarArch.ini` enthält 38 `[Star]`-Profile. Alle 38
verweisen auf ein Lens-Flare-Profil. Die sieben Flare-Profile enthalten
zusammen 61 `bead`-Einträge. Sie verwenden `hexagon` oder `lenscircle2`; die
konfigurierten Radiusgrenzen liegen zwischen 10 und 150. Das dazugehörige
`Material/fx/sun.txm` ist im NAP vorhanden. Diese Bestandsaufnahme belegt die
Asset-Abdeckung der Testdaten, nicht die visuelle Gleichheit mit dem Retail-Spiel.

## Retail-Parser

Die unveränderte Referenz `/home/masterbee/Dokumente/FL/EXE/Freelancer.exe`
(SHA-256 `ea4cb797acb1a31a7841f67200fb022a056af4df7b2f7216f8ae6424cb6d1fe9`)
wurde read-only mit REA und Ghidra 12.1.4 untersucht. Der String `lens_flare`
liegt bei `0x5db608`; seine Referenzen zeigen auf `0x50f41a` und `0x511248`.
Der umgebende Parser beginnt bei `0x50f3a0`. Der dekompilierte Pfad liest
`nickname`, `shape`, `min_radius`, `max_radius` und wiederholte Bead-Werte mit
sechs Floats. Der Retail-Renderer `FUN_0050f850` nutzt die sechs Bead-Werte in dieser Reihenfolge:
Position entlang des Sun-to-screen-center-Strahls, Radiusmultiplikator, Rot, Grün,
Blau und Alpha-Multiplikator. Der projizierte Sonnenradius wird zwischen
`min_radius` und `max_radius` begrenzt. Die Bead-Position folgt
`sun + 3 * position * (screenCenter - sun)`. Der Radius wird mit
`1 - (1 - visibility)^2` skaliert; Alpha wird in einem Bereich um die
Bildschirmmitte abgeblendet, dessen Radius 10% der Viewport-Breite beträgt. Diese
Zuordnung stammt aus der Dekompilierung des ausgelieferten Binaries. Der genaue
Visibility-Eingang sowie der Blend-Modus sind noch nicht vollständig geklärt.

## Client-Laufzeitlücke

Der Client mappt das Profil und die benannten Bead-Felder jetzt in das Sun-Modell,
projiziert Beads in bildschirmorientierte Positionen auf Tiefe der Sonne, liest
die konfigurierten Atlas-Shapes und zeichnet additive Quads. Der unabhängige
`render_sun_lens_flare`-Schalter kontrolliert diesen Pfad;
`render_sun_lens_glow` steuert weiterhin den separaten Lens-Glow.

**Offene visuelle Abnahme:** eine feste NAP-Szene bei identischer Kamera, Auflösung
und Exposure gegen Retail-Bildreferenzen vergleichen. Atlas-Orientierung,
Alpha-Blending, Center-Fade und Visibility-Übergänge prüfen. Dieses Audit bestätigt
die Retail-Felder und den Client-Daten-/Draw-Pfad, aber keine Pixel-Parität.

## Retail radius and color-alpha split (2026-10-24)

Retail function FUN_0050f850 computes bead radius as the clamped projected sun
radius times 1 - (1 - visibility)^2, a separate caller-supplied scalar, and
the bead radius multiplier. Its vertex color alpha is only the screen-center
fade times the bead alpha; it does not include either radius factor (REA/Ghidra
Evidence ev_805e33a78a1866b560a5d2552580208389c2da2d963ab0bfc600e3c9af0bce34).
This revealed a C# mismatch: lensGlowAlpha was also multiplying bead alpha,
while the renderer omitted the independent radius scalar. The C# path now keeps
the two factors separate and maps the radius scalar to the existing
SunBurnthroughScale. That mapping is an implementation inference based on the
client's existing sun-size burnthrough path; the Retail callsite obtains the
scalar from its caller stack at 0x5125ad/0x5125b1 (Evidence
ev_6f3fbbf33dbbdc95ff71d7c3f5483b2c360290a104fc9054474ce49a28e259c0,
ev_f5102fd0a6fdda89b4460104b25767a416448d05db0392423d7882cc23227b21),
but the caller function is not recovered, so the original scalar's semantic
identity remains unconfirmed. Retail data exposes `sun_burnthrough_scaler`, and
the C# renderer already uses it for sun geometry, which makes the mapping
plausible but does not prove this particular Retail stack argument's provenance.

## Retail sample-driven flare visibility (2026-10-24)

Retail lens flare rendering reads current visibility from object offset `+0x64`
(Evidence `ev_805e33a78a1866b560a5d2552580208389c2da2d963ab0bfc600e3c9af0bce34`).
The object's constructor initializes that value to 1 and initializes the fade
target at `+0x38` to 0, while setting the fade-in and fade-out durations at
`+0x20` and `+0x24` (Evidence
`ev_e6261020fe01e762cd3b78116a357447b8b821d98d5cf614e73aeb91f4308d04`). Its
vtable points to update method `0x511690`, which advances `+0x64` toward `+0x38`
using those durations (xref Evidence
`ev_895696b138dea6ab970e384550de97f2766428a12bd97d4a50ac37af8c8dc1ba`; static
binary disassembly). The target is written as `1 - FUN_0050f2a0(...)` at
`0x511de5` (Evidence `ev_2dc4e07cdecf5720632937520f245cc736fa3716efb4a2f01a4f36b1ff664b4d`).
`FUN_0050f2a0` blends the base input with the average of 12 or 24 probe samples,
depending on sample count (Evidence
`ev_c38a9d2bb3aa0d820171a37d1b57c78500f5d29459352ccf054a3d7537c261f7`). This
is a sampled visibility signal with a time-eased transition, not the C#
frustum-only `lensGlowAlpha` fade.

Further local Ghidra analysis of `Freelancer.exe` resolves the sample layout:
`FUN_0050f2a0` reads its base value at `+0x10` and 12 sample values at `+0x28`
with a 0x18-byte stride when the selector at `+0x2b0` is 1 or 2. At selector
3 or higher, it also averages 12 more values starting at `+0x148`. The update
function `FUN_00511ca0` advances these stored sample values through
`FUN_00512460` and calls the larger `FUN_0050da20` rendering path while updating
visibility. This confirms that Retail samples an accumulated render-side
signal; replacing it with a single physics ray would not reproduce this path.
The producer/readback contract inside `FUN_0050da20`, and the semantic rule
that selects 12 versus 24 samples, remain open.

This paragraph describes the Client state before patch 2593. The Client now
casts its own center and radial physics probes, keeps a separate visibility
history for each active sample, and feeds their current mean through the
separate `intensity_fade_in/out` stage. The optional central lens-glow sprite
still has its own frustum fade. This is a Client-side approximation: the Retail
probe producer/readback contract, candidate qualification, and mapping from
rendered samples to stored slots remain unresolved, so physical-occlusion
parity is not established. See
[`sun-lens-flare-per-probe-history-20261025.md`](sun-lens-flare-per-probe-history-20261025.md).

## Retail screen-center alpha curve (2026-10-25)

The Retail flare function derives the viewport center from its viewport bounds,
then measures the squared distance from each flare position to that center. It
uses `(viewport width * 0.1)^2` as the threshold: inside that radius, alpha is
`distanceSquared / thresholdSquared`; outside it alpha is 1. The calculation is
visible in the Retail instructions around `0x50f990-0x50f9dd` within
`FUN_0050f850` and agrees with its decompilation (Evidence
`ev_805e33a78a1866b560a5d2552580208389c2da2d963ab0bfc600e3c9af0bce34`).

`SunLensFlareMath.GetScreenCenterFade` implements the same quadratic radial
ramp and the same 10%-of-viewport-width threshold in screen pixels. The Retail
center-fade curve is therefore statically matched. Runtime pixel parity for
viewport offsets, atlas orientation, and blending still needs a controlled
Retail-versus-Client capture; sampled partial visibility remains a separate
known gap.

## Retail scene-query radius suppression (2026-10-25)

The `SunEffect` constructor initializes `+0x34` to 0 and initializes the two
transition durations at `+0x28` and `+0x2c` to 2 seconds. Retail star profiles
can override these values using `zone_occlusion_fade_in` and
`zone_occlusion_fade_out`; the loader writes fade-in to the increasing-target
duration (`+0x2c`) and fade-out to the decreasing-target duration (`+0x28`).
Render update
`0x5124f0` multiplies its flare-radius scalar by `1 - [SunEffect+0x34]` before
passing it to `FUN_0050f850`. Update `0x511ca0` moves `+0x34` toward the binary
target returned by `0x511b90`, using `+0x60 / +0x2c` when increasing and
`+0x60 / +0x28` when decreasing. The target helper first checks a manager
override through vtable slot `+0x134`; if that does not activate, it scans
candidates from two registries and calls virtual hit checks at slot `+0x4c`.
The first successful check returns 1; otherwise the target is 0 (REA/Ghidra
Evidence `ev_52b2762d4b4c828baf755a659cd811866baaa1f474fa129bc41a6a8209971a41`).
The second registry is now identified from its insertion path. Retail
`FUN_0051ff50`, called from the system/asteroid parser, allocates a
`CAsteroidField`, inserts it into the list returned by `FUN_005201d0`, and stores
an `IZone*` at field offset `+0x1c`. `FUN_00511b90` invokes that zone's vtable
slot `+0x4c` with the two vectors and output point. This resolves the second
candidate class as asteroid-field zones. The first registry is populated in the `[Nebula]` parser path. Retail's
Nebula finalizer at `0x504e60` calls the imported
`Universe::get_zone(uint, char const*)` and stores its `const IZone*` result at
`Nebula+0x20`. If lookup fails it emits `Nebula linked to missing Zone`; on
success it immediately calls that object's vtable slot `+0x18` to inspect the
zone shape. The asteroid-field path separately calls `get_non_const_zone` and
stores `IZone*` at `CAsteroidField+0x1c`. The constructed
Nebula object uses vtable `0x5dacbc`; its `+0x4c` method, `FUN_00504880`, returns
that same `this+0x20` pointer. `FUN_00511b90` invokes zone slot `+0x4c` on it
with camera/sun endpoints and a hit output. This confirms the first registry
also supplies an `IZone*` to the Retail scene query.

The Retail `DATA/UNIVERSE/SYSTEMS` inventory has 60 Nebula references whose
zone definitions all resolve: 53 are ellipsoids and 7 are spheres; none use
box, cylinder, or ring shapes. PE import/export-table parsing confirms that
`Freelancer.exe` imports both `Universe::get_zone` overloads and
`get_non_const_zone` by exact decorated name from `Common.dll`; the matching
Common.dll exports resolve to an ID lookup and a system-plus-nickname lookup.
The Nebula finalizer uses the latter and stores the returned `const IZone*`.
This confirms the first registry's zone-pointer provenance independently of
name-only export-table ordering.

The first candidate class is now confirmed as Nebula objects. In the Retail
system parser `FUN_00553740`, the `[Nebula]` path constructs a Nebula using
`FUN_00509b00` and inserts it in the list rooted at `DAT_006798c4` after its
zone finalizer runs. The getter `FUN_005553a0` returns `&DAT_006798c4`, which is
the list read by `FUN_00511b90`. The Nebula vtable `0x5dacbc` has
`FUN_00504880` at `+0x4c`; that method returns `Nebula+0x20`, the linked zone
pointer. This was recovered in a read-only Ghidra 12.1.4 analysis of the
shipped Retail executable. It confirms the Client's Nebula-zone candidate
family for this scene query; the second family is the asteroid-field zone.

A separate static inventory of the Retail system INIs found 210 asteroid-field
zone references: 120 ellipsoids and 90 spheres, with no boxes. The shape-name
parser in `Common.dll` at `0x06336250` returns the integer paired with each name
in the table at `0x063ecb80`: sphere=1, ellipsoid=2, box=3, cylinder=4 and
ring=5. This directly identifies the asteroid parser's accepted IDs 1 and 2
as sphere and ellipsoid. The table bytes were read from the shipped
`Common.dll` (SHA-256
`e6c08a7cfdfc5cf8c5d00047cc0b5e361bcaf31cdd91fe89f384d5920dd8c483`); Ghidra
12.1.4 decompilation of the parser shows it returns the second table word.
C# `ShapeKind` uses zero-based values, so native IDs must not be treated as
managed enum ordinals. The current segment query supports both observed Retail
shapes plus box. The Client uses the same zone size semantics as
`Zone.ContainsPoint` (ellipsoid axes are radii; sphere radius is `Size.X`) and
the same inverse rotation transform.

At the time of this audit entry, the dynamic `IZone` vtable slot `+0x4c`
implementation and geometric semantics were unresolved. The subsequent
`Retail IZone scene-query geometry` finding below resolves its sphere and
ellipsoid behavior. Direct pixel parity remains unverified. This second,
smoothed scene-query signal affects flare radius, separately from
sample-driven visibility at `+0x64`.

C# `SunRenderer` checks the exact camera-to-sun-center segment against loaded
Nebula zones and asteroid-field zones, in the same registry order as Retail.
It no longer shortens the segment by the sun radius and no longer folds a
physics ray into this two-second radius fade. `Zone.IntersectsSegment` handles
the Retail field shapes (sphere and ellipsoid) plus boxes, including rotated
ellipsoids. Physical-object occlusion belongs to the separate probe-driven
visibility path; its producer/readback contract remains unresolved, so the
Client does not claim parity for it. Direct Retail/Client pixel parity remains
open.
The `sun_burnthrough_scaler` argument provenance also remains unconfirmed.

## Scene-query update function boundary and arguments (2026-10-25)

A second read-only Ghidra 12.1.4 headless analysis of the same Retail executable
(SHA-256 `ea4cb797acb1a31a7841f67200fb022a056af4df7b2f7216f8ae6424cb6d1fe9`)
confirmed the function boundary and update arithmetic. `0x511ca0` is a distinct
function entry; its body continues through `0x51244a`, and it calls
`FUN_00511b90` at `0x511cfd`. The helper result is compared with object field
`+0x34`. When the target is higher, the stored value advances by elapsed time
divided by `+0x2c`; when lower, it decreases by elapsed time divided by `+0x28`.
Each branch clamps at the target. This confirms linear transitions in both
directions, using the respective profile duration when present and the
two-second constructor default otherwise. The prior REA query at `0x511ca0`
reported no
function because the function had not yet been established at that entry; the
address-level disassembly now resolves that boundary.

The helper receives two three-float vectors: one is returned by the passed
object's vtable method at `+0x0c`, and the other by the object stored at
`this+4` through its first vtable method. The first registry is returned by
`FUN_005553a0`; each entry's object is queried through vtable `+0x4c`, then a
second virtual method at `+0x4c` receives both vectors and an output buffer. The
second registry is returned by `FUN_005201d0`; each entry is a
`CAsteroidField`, whose `+0x1c` field is populated with an `IZone*` by
`FUN_0051ff50`. The Retail parser validates the zone shape as IDs 1 or 2 and
warns for other shapes. The static Retail system-data scan found 210
asteroid-field references (120 ellipsoids, 90 spheres, no boxes), so the accepted
Retail shapes are sphere and ellipsoid in shipped content. Both candidate
families are now identified: Nebula zones and asteroid-field zones. The
`IZone` slot `+0x4c` implementation and its sphere/ellipsoid geometry are
recovered below. Ghidra evidence is from a read-only headless analysis of the shipped
Retail image; the post-analysis export recovered `CAsteroidField` and `IZone`
types in `FUN_0051ff50`, including the parser source path `CliAsteroid.cpp`.

The export used a temporary Ghidra project and a local post-analysis script;
the Retail executable was not modified. Default auto-analysis completed
successfully. Ghidra could not locate the referenced PDB, so recovered names and
types remain incomplete. This corroborates the REA snapshot's helper
pseudocode while adding the exact update-function boundary and arithmetic.

## Retail `IZone` scene-query geometry (2026-10-25)

Local read-only Ghidra 12.1.4 analysis of the shipped `Common.dll` (SHA-256
`e6c08a7cfdfc5cf8c5d00047cc0b5e361bcaf31cdd91fe89f384d5920dd8c483`) resolved
the dynamic `IZone` vtable slot `+0x4c` to `0x0633a9c0`. This method dispatches
on the parsed native shape ID: sphere (1) uses `FUN_06334a40`; ellipsoid (2)
normalizes coordinates by its three radii, calls the same sphere helper, then
transforms the hit point back. This confirms the actual Retail path used by the
sun scene query for shipped asteroid and nebula zones.

`FUN_06334a40` solves the line/sphere quadratic and accepts a positive-root
interval when the near root is at or before the segment end and the far root
is at or after its start. When the start is inside, it reports the exit root,
even if the entire segment remains inside and that output lies past the end.
Its tangent-only branch uses `0 <= t < 1`, so tangency exactly at the endpoint
is excluded; the two-root branch includes endpoint intersections. The boolean
overlap and hit-point selection are now matched in the C# sphere routine used
both directly for spheres and on normalized coordinates for ellipsoids. The
sun renderer currently consumes only the boolean result; matching the output
point keeps the zone API aligned as well. This evidence is local Ghidra output,
separate from the REA call-path observations above. It does not establish
pixel-level Retail/Client parity or behavior for any candidate geometry outside
the static Retail sphere/ellipsoid inventory.

## Retail RGBA byte conversion (2026-10-24)

Retail helper FUN_00421bd0 converts all four incoming color channels with ftol
and saturates each result to the byte interval 0-255 before packing it
(Evidence ev_8116f872ba2db59b71a930b4ccf4f3c0969d3641542e4ed2249f6308b3316521).
The adjacent vertex helper stores the packed color alongside position and UV
(Evidence ev_f31e85a3740ea7118c4f42266f1a11d07e8b5712765120c3b7edd6290ab1974c).
C# previously kept arbitrary float channel values in VertexBillboardColor2.
The lens-flare path now clamps and quantizes each channel to the nearest
8-bit normalized value before upload. The exact atlas coordinates are also
stored unchanged by Retail's UV setter helper FUN_00421ca0 (Evidence
ev_3c51f7f0717f8cbfde773d4dba94288fc3b5f789aac0b6e32606f009c2143b8e), in
line with C# passing TextureShape.Dimensions directly.


## Exact Retail scene-query endpoints and family order (2026-10-25)

The decompiled `FUN_00511b90` obtains camera position and sun position as two
three-float vectors and passes those values unchanged to each candidate zone's
virtual hit check at slot `+0x4c`. It scans the Nebula registry before the
asteroid-field registry. This distinguishes the two-second radius suppression
from physical visibility sampling: the zone query ends at the sun center and
contains no sun-radius subtraction or physics-world ray. The C#
`IsSunZoneOccluded` now uses those exact endpoints and registry order. Its
`lensFlareZoneFade` names describe the limited signal; Retail probe visibility
at `+0x64` remains a separate, unresolved input. Evidence: read-only Ghidra
12.1.4 analysis of retail `Freelancer.exe` SHA-256
`ea4cb797acb1a31a7841f67200fb022a056af4df7b2f7216f8ae6424cb6d1fe9`, with
function disassembly/decompilation recorded in the local analysis exports.


## Retail probe update branch and callback boundary (2026-10-25)

Further inspection of local Ghidra output for `FUN_00511ca0` shows that the
probe path is conditional on a camera visibility result. If visibility is false,
Retail returns early once the probe-driven visibility target at `+0x38` is
already at its lower clamp; otherwise it updates 24 probe records using
`FUN_00512460` and rates derived from elapsed time divided by the system's two
fade durations. In the visible branch it computes screen-space sun bounds,
checks existing probe extents, and reaches `FUN_0050da20` when the update work
requires it. Within `FUN_0050da20`, the observed call at `0x50da59` dispatches
through vtable slot `+0x14`; the concrete interface and returned sample data
are unresolved. This confirms the update-side reset/interpolation and callback
boundary, but it does not establish which 12/24 samples are selected or how
rendered visibility measurements map back to stored sample slots. Evidence is
local Ghidra 12.1.4 decompilation/disassembly of the read-only retail binary,
not a dynamic REA capture.

## Retail profile fade fields feed probe history (2026-10-25)

The Retail star-profile loader maps `glow_fade_in_seconds` and
`glow_fade_out_seconds` to the star object's `+0x2e8` and `+0x2ec` fields.
The constructor initializes both to 0.25 seconds. `FUN_00511ca0` separately
uses both values while updating the stored sample arrays, and then calls
`FUN_0050da20`; that routine also reads the values, although the precise
relationship between its local update and the caller's sample-history loop is
not fully resolved. This is separate from the star object's visibility easing
at `+0x64`, whose durations come from the `intensity_fade_*` profile fields at
`+0x20` and `+0x24`.

After patch 2593, Client `GlowFadeInSeconds` and `GlowFadeOutSeconds` advance
the individual probe histories in `SunRenderer` and also fade the optional
central lens-glow sprite. The mean of active probe histories then feeds the
separate Client `LensFlareVisibilityFadeInSeconds` /
`LensFlareVisibilityFadeOutSeconds` stage. Thus the two stages use different
profile values, as in the observed Retail call path. The exact Retail
per-probe producer/readback formula and its runtime visual effect remain open
pending a controlled capture; the Client ray/probe mapping is an approximation
and does not prove equivalent sample semantics. The relevant Retail
sample/update layout is documented in
[`retail-sun-probe-visibility-20261025.md`](retail-sun-probe-visibility-20261025.md).

## NAP probe-occluder attempt (2026-10-25)

A generated EW06 planet-alignment pair did not isolate physical sun-probe
occlusion. Both camera-to-Sun2 paths cross `Zone_Ew06_artifacts`; its separate
zone fade suppresses the flare in both views. The known off-axis baseline still
responds to the flare toggle, but the planet was not confirmed as a physics ray
hit. The result is recorded as a failed isolation attempt, not probe evidence.
See [the NAP probe-occluder report](sun-probe-occluder-nap-20261025.md).

## Retail/NAP lens-glow profile input cross-check (2026-10-25)

A section-aware comparison of the retained Retail `DATA/SOLAR/stararch.ini`
and the selected `Data/NAP/World/solar/StarArch.ini` finds 38 star profiles in
both files. The `LensGlow` parser and renderer resolve the selected profile by
nickname and use its shape, radius scale, inner/outer colors, and fade times.
The five `LensGlow` profiles present in Retail are retained in NAP with the
same numeric fields; the numeric formatting differs only. NAP adds
`blue_lens_glow` and `no_lens_glow` profiles.

Two visible star-profile changes explain apparent Retail/NAP differences:

- `red_giant_sun` uses Retail's `default_lens_glow` (`LensGlowSpike`, radius
  scale 2) but NAP's `no_lens_glow` (radius scale 0), so the selected HD
  content suppresses this sprite.
- Retail `bw05_sun2` references `sm_red_lens_glow`, which has no matching
  `[LensGlow]` definition anywhere in the retained Retail installation's
  `StarArch.ini`. NAP instead references its defined `red_lens_glow` profile
  (radius scale 2, warm red/orange colors, 0.25-second fade times).

These references match the source change recorded by Data commit `c13b48d`
(`Adopt HD solar INIs (nebula, rings, root arch files); add TODO-solar.md`):
that import changes `red_giant_sun` to `no_lens_glow` and maps `bw05_sun2` to
`red_lens_glow`, while also adding profiles for previously absent star fields.
The Data repository's documented baseline says HD values win. These are
intentional input-content differences under that decision, not a Client parser
or draw-path mismatch. No Renderer-side override is justified; a strict Retail
visual preset would need to revisit the Data choice explicitly.

The comparison sources are Retail
`Data/NAP/QA/retail-atmosphere-reference-20261025/retail-install/DATA/SOLAR/stararch.ini`
and NAP `Data/NAP/World/solar/StarArch.ini`; the import rationale is recorded
in `Data/SDK/changelog.md` and `Data/TODO-hd-pack.md`. Direct Retail image
parity for these two sun profiles remains unmeasured.


## Retail/NAP-Sonnen-Spines: Profilgrenzen noch nicht ausgewertet (2026-10-25)

Der Retail- und der NAP-`StarArch.ini`-Abgleich ergibt 15 gemeinsame
`[Spines]`-Profile. Ihre Spine-Werte sind numerisch gleich; Abweichungen sind
nur unterschiedliche Dezimalformatierung. NAP ergänzt das Profil `no_spines`.
13 der 15 gemeinsamen Profile enthalten `min_radius` und `max_radius`
(unter anderem `white12_spines` 15–110, `blue2_spines` 25–80 und
`blue6_spines` 30–110); `blue4_spines` und `red4_spines` haben keine Grenzen.

Der INI-Parser liest diese Grenzen in `Schema/Solar/Spines`, aber `InitStars`
übernimmt in das Laufzeitmodell nur `shape`, `radius_scale` und die Spine-Liste.
`SunRenderer.CreateVertices` skaliert Länge und Breite direkt mit Sonnenradius
und `spines_scale`; weder `min_radius` noch `max_radius` beeinflussen die
Vertex-Erzeugung oder den Draw-Pfad. Damit ist die Parser-/Laufzeitlücke im
Client belegt.

Die vorhandenen Retail-Exports in diesem Audit belegen die Grenzen für
`[LensFlare]`, aber nicht deren Auswertung im Spines-Renderer. Deshalb ist noch
offen, ob die Spine-Grenzen in Retail die projizierte Darstellung, einen
LOD-/Sichtbarkeitsschritt oder etwas anderes steuern. Die Profileingaben allein
reichen nicht, um die fehlende Client-Verwendung als sichtbare Retail-Abweichung
zu klassifizieren. Vor einer Renderer-Änderung muss der Retail-Spines-Aufrufpfad
oder ein kontrollierter Retail/NAP-Bildvergleich diese Semantik bestätigen.

## EW06 Sun2: sichtbarer Client-Spines-Pfad (2026-10-25)

`Ew06.ini` bindet `ew06_sun2` ein; dessen Retail-/NAP-Profil ist
`orange2_spines`. Ein kontrollierter NAP-only A/B verwendete denselben pausierten
1280×720-Frame aus 100.000 Einheiten Entfernung. Im On-Bild ist eine
horizontale blaue Spine-Linie durch die Sonnenscheibe sichtbar; sie fehlt im
Off-Bild mit dem NAP-Profil `no_spines`. Das Off-Overlay enthält ausschließlich
eine semantische Zeilenänderung in einer aus `Data/NAP/` stammenden
`StarArch.ini`. Die Aufnahmen und Manifestprüfungen liegen im
[EW06-Spines-A/B](/home/masterbee/Dokumente/GitHub/Lancer-Nexus/Data/NAP/QA/spines-ab-ew06-20261025/README.md).

Dieser Lauf belegt die sichtbare Client-Spines-Geometrie in dieser Szene. Er
belegt weder Retail-Pixelparität noch die Retail-Bedeutung von
`min_radius`/`max_radius`. Die Client-Laufzeit übernimmt diese beiden Felder
weiterhin nicht; der Retail-Spines-Aufrufpfad ist in den verfügbaren lokalen
Exports nicht enthalten. Eine Retail-Aufnahme oder ein bestehender, bereits
analysierter Retail-Rendererexport bleibt für diese Semantik erforderlich.


## Client runtime follow-up (2026-10-25)

The initial Client flare path loaded the Retail bead records but drew no beads:
`GameResourceManager.TryGetShape("lenscircle2")` failed for every one. The
`StarArch.ini` parser retained `tex_shape` names, and `fx/sun.txm` was loaded,
but `GameDataManager` had not registered StarArch texture shapes. The Client
now registers these names with full-texture UV bounds unless `EffectShapes`
already supplied that name. A NAP-only Release A/B around EW06 Sun2 confirms
that the on capture contains visible flare beads and the off capture removes
them. This closes the Client runtime wiring gap, but does not establish Retail
visual parity. The reproducible capture and exact limits are in the
[EW06 lens-flare runtime report](lens-flare-runtime-toggle-20261025.md).
