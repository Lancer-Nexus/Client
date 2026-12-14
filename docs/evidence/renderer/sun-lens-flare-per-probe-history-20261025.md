# Sun lens flare per-probe visibility history — 2026-10-25

## Retail evidence

The existing Retail `Freelancer.exe` exports show separate visibility state for
13 primary probes and 12 secondary probes in `FUN_0050d300` and
`FUN_00511ca0`. The constructor initializes those sample values to `1.0` and
sets the two glow-fade fields at offsets `+0x2e8` and `+0x2ec` to `0.25`.
The Retail loader maps those fields to `glow_fade_in_seconds` and
`glow_fade_out_seconds`. The caller advances sample values using elapsed time
divided by those respective profile fields, separately from the final
`intensity_fade_in/out` scalar stage.

The sample arrays use a different profile path from the final scalar fade. The
previous Client path queried the currently selected probes and averaged their
immediate hit results, then applied only the star's intensity fade to that
aggregate. It could not retain distinct visibility histories for individual
probes.

## Client reconstruction

`SunRenderer` now retains 25 visibility values, matching the Retail's maximum
sample count: center, 12 primary-ring samples, and 12 secondary-ring samples.
Each ray result becomes that sample's visibility target. On the next renderer
update, the sample moves toward its target using the parsed
`glow_fade_in_seconds` or `glow_fade_out_seconds`; absent values use the Retail
constructor default of 0.25 seconds. The current tier's active sample histories
are averaged after each history update and feed the existing star
`intensity_fade_in/out` stage, preserving the separate aggregate smoothing
stage. If no probe query runs for a frame, the samples target visible so stale
occlusion state does not persist while the sun is offscreen or the query is
unavailable. LensGlow fade values are copied even when that profile has no
visible sprite radius, because the probe history also uses them.

## Limits

This reconstructs the per-sample temporal state shape and its observed profile
inputs. The Client still approximates Retail's camera detail field with a
projected-sun-radius proxy and treats every allowed nearest ray hit as an
occluder; Retail qualifies multiple collision candidates using projected
object bounds. The Client also raycasts selected secondary-ring positions
directly; the exact Retail relationship between secondary-ring history and
primary samples is not fully established. No Retail runtime comparison was
performed because the isolated Retail profile remains at its EULA dialog.
These remaining differences prevent a claim of full lens-flare parity.

Static evidence is the existing local Ghidra export of `FUN_0050d300`,
`FUN_0050da20`, and `FUN_00511ca0` for the unchanged shipped Retail executable,
under `/home/masterbee/Dokumente/FL/reverse-engineering/librelancer/exports/2026-10-25-sun-probe-callback/`.
No new binary analysis was performed for this change.

## NAP Release smoke

The updated Release `lancer.dll`, `LibreLancer.dll`, and `LibreLancer.Data.dll`
were run against the verified NAP EW06 Sun2 save with the flare setting on and
off. Both launches reached the space scene and completed 1280×720 readback;
the cropped on/off comparison retained 8,127 pixels above RGB magnitude 2 and
1,019 above magnitude 12. The capture has no nearby occluders, so it confirms
build/data integration and the draw toggle but does not exercise per-probe
occlusion transitions. Package manifests, hashes, and limits are recorded in
[`NAP per-probe history smoke`](../../../../Data/NAP/QA/lens-flare-per-probe-history-20261025/README.md).


## Retail collision candidate qualification (2026-10-26)

The local Retail Ghidra export for `FUN_0050c750` records a call to
`PhySys::FindRayCollisions` with a capacity of six `RayHit` records. Its
consumer iterates the returned candidates, skips a candidate when a matching
entry in its collision-pair list is marked, and excludes up to two contextual
objects selected by the routine. The object field at `+0x4c` is the
`CObject::Class` enum, not a generic flag word: the Common.dll constructor
`CObject::CObject(Class)` stores its argument at that offset. The predicates
`(class & 0x303) == 0x303` and `(class & 1) == 1` are not candidate filters:
they validate up to two contextual objects that the candidate loop later skips.
The `CObject::Alloc(Class)` export maps `0x303` to `CSolar` and `0x503` to
`CShip`. `0x303 & 0x303` is `0x303`, while `0x503 & 0x303` is `0x103`; the
Ship value does not satisfy the Solar-context mask, but it does satisfy the
low-bit predicate (`0x503 & 1 == 1`) used for the second context when
`FUN_0054bc80()` is true. The exact identities and conditions are visible in
the Retail control flow; the Client has not mapped that mode guard to a camera
state. After excluding marked collision-pair entries and those contextual
objects, Retail obtains object-specific values through virtual calls and
applies a projected size/distance expression before accepting a candidate.
The exact semantics of those virtual values are not resolved by this export. The constants at
`0x005c7500` and `0x005db538` are `-1.0` and `-0.1` respectively, verified
from the unchanged PE `.rdata` bytes; their complete semantic interpretation
within the virtual-value expression remains open. These observations describe
the Retail control flow, not a complete physics specification.

The Client path calls `BatchedRaycast` with dynamic asteroids disabled and
ignores the local player's body. It now also treats a hit on this exact
`SunRenderer` as visible, while retaining the raw hit in capture diagnostics.
This ports the inferred Retail exclusion of the current Solar object, supported
by the `0x303` Solar context value and the observed contextual-object skip. It
does not reproduce the Retail candidate list, pair exclusions, guarded
contextual Ship exclusion, or projected-size test. The deterministic NAP fixture captures
predate this code change and must be rerun to confirm the new effective probe
visibility.
The deterministic NAP Solar-sphere fixture validates a static collider against
the Client path but does not exercise those candidate rules. A code-level port
needs the Retail class-mask and virtual-value meanings mapped to Client object and
physics data; the current evidence does not establish that mapping.

Evidence: unchanged `Freelancer.exe` (SHA-256
`ea4cb797acb1a31a7841f67200fb022a056af4df7b2f7216f8ae6424cb6d1fe9`),
Ghidra export `function-0050c750.md`, instructions `0x0050c750–0x0050c939`;
source under `/home/masterbee/Dokumente/FL/reverse-engineering/librelancer/exports/2026-10-25-sun-probe-callback/`.


The numeric operands were checked directly in the PE32 image: image base
`0x00400000`, `.rdata` file offset `0x001c7500` contains bytes `00 00 80 bf`
(float `-1.0`), and file offset `0x001db538` contains `cd cc cc bd`
(float `-0.1`). The executable hash is recorded above.


The field-offset identification comes from the existing Ghidra export
`common-CObject-constructor.md` for `/home/masterbee/Dokumente/FL/EXE/common.dll`
(SHA-256 `e6c08a7cfdfc5cf8c5d00047cc0b5e361bcaf31cdd91fe89f384d5920dd8c483`).
The `CObject::Alloc(Class)` export at `common-CObject-Alloc.md` confirms the
`0x303` Solar and `0x503` Ship constructor mappings. Combined with the Retail
instructions, these show that the `0x303` mask identifies the Solar context,
while the low-bit check accepts the known Ship context. They do not enumerate
all class values or map `FUN_0054bc80()` to a Client camera mode.


## Patch 2604 self-Solar hit runtime confirmation (2026-10-26)

The full Release `./build.sh` completed successfully. The deterministic clear
EW06 Sun2 NAP capture now retains the raw ray hit on `Ew06_sun_1000_1` in
`lastRayHits=1`, while the effective probe target and smoothed visibility are
both `1.000`; no external hit is present. The same scene with the flare disabled
read back a 1280x720 frame and reported visibility `1.000`. In the static Solar
collider fixture, the external `QA_Ew06_static_probe_occluder` still intersects
13 of 25 probes and visibility remains `0.480`, with zone fade `0.000`. This
confirms the exact current-Sun self-hit exception and preservation of an
external Solar occluder. It does not establish the remaining Retail candidate,
pair-exclusion, contextual-Ship, or projected-size rules.

The enabled clear frame SHA-256 is
`386283b7880cbf849128e0528c61e752e098de15ee18a0b09883d786189d0f88`; the
disabled clear frame is
`e9acf026467e50b400db6a40a64e9e67b31fa7748be8aea59492fc51312b4dbe`; and the
static Solar frame is
`8309bbc8f31907c962af9773b5bea10f49e594a701bd2ecf570f018a3a0b6ea3`. All are
1280x720 and are stored with logs in
[`sun-probe-occluder-20261026`](../../../../Data/NAP/QA/sun-probe-occluder-20261026/README.md). The NAP archives and active manifests were verified before and
after the runs; package inputs remain under `Data/NAP/QA`.


## Multi-hit candidate filter implementation boundary (2026-10-26)

The Retail probe routine calls `PhySys::FindRayCollisions` with capacity six,
then iterates the returned hit records. It can reject one hit using the
collider's pair list before considering later candidates. The current Client
`PhysicsWorld.BatchedRaycast` instead uses one `IRayHitHandler` result per ray:
`OnRayHit` shortens `maximumT` at each accepted hit and stores only the nearest
`PhysicsObject`; `BatchedRaycastQuery` then returns that single object. Its
current eligibility filter only excludes the querying body and collision kinds
above `StaticBody`. `PhysicsObject` exposes no Retail-equivalent collision-pair
list or pair marker.

This means the existing Client query cannot safely port Retail's candidate
loop by filtering its one returned hit: rejecting that result cannot reveal the
next candidate. A faithful port needs a multi-hit ray query that preserves the
nearest six candidates in distance order, plus a separately mapped Client
representation for the Retail pair exclusions and contextual-object rules. The
current `SunRenderer` self-Solar exception remains independently verified by
the clear and static-Solar NAP captures; this finding does not invalidate that
limited fix. The single static Solar fixture does not exercise multiple
overlapping candidate colliders.


## Guarded Ship context and Retail view marker (2026-10-26)

The second contextual reference in `FUN_0050c750` is read only when
`FUN_0054bc80()` returns true. The getter checks whether
`FUN_0040f130()`'s active pointer equals marker address `0x00678ba4`. A
separate Retail path compares `DAT_00679738` with that same marker and selects
the `third_person` mode string. This makes third-person view a plausible
interpretation of the sun-query guard, but the two paths read different pointer
globals and the available static evidence does not prove they represent the
same state.

LibreLancer's `ChaseCamera` is its external third-person camera and
`TurretViewCamera` is a separate mode, but the Retail marker has not been
traced directly to either Client camera type. `SunRenderer` currently ignores
the local player's physics body for every camera. Do not make that exclusion
conditional on `ChaseCamera` until the Retail state relation is established;
validate the two camera modes against the original or trace the state pointer
writer/call path further.


## Third-person marker offset cross-check (2026-10-26)

`FUN_00549e70` selects the `third_person` camera at `param_1 + 0x1b0`. The
marker returned by `FUN_0054bc30()` is `0x00678ba4`; subtracting the member
offset yields a candidate state-object base of `0x006789f4`. If the state
object passed to `FUN_00549e70` is based there, the marker is exactly its
third-person camera member, and the `FUN_0054bc80()` sun-query guard maps to
that mode. The current exports do not establish the runtime base address of
`param_1`, so this remains a testable address-layout hypothesis. The separate
`DAT_00679738` comparison to the same marker corroborates the mode association
but is not itself proof that `DAT_006164dc` has the same role.

Next static check: trace the `FUN_00549e70` state-object argument back to its
constructor or allocation and determine whether its base is `0x006789f4`; a
controlled Retail camera-mode replay would independently validate the guard.
Until one of those checks confirms the relation, the Client exclusion remains
unconditional for the local player body and is not tied to `ChaseCamera`.
