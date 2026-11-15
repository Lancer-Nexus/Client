# Retail sun probe visibility reconstruction (2026-10-25)

The local Ghidra analysis of the shipped Retail `Freelancer.exe` shows three
separate stages. `FUN_0050d930` creates twelve circular probe positions and a
second interpolated set. `FUN_0050da20` selects a probe density from screen
detail, updates probe history, and calls `FUN_0050c750` for visibility checks.
`FUN_0050f2a0` reduces the base visibility and twelve or twenty-four sample
values to the scalar consumed by the flare draw path. `FUN_00511690` eases the
result toward its target using the star's `intensity_fade_in/out` durations.

The Client now parses the intensity durations as optional floats and maps them
to `Sun`. Missing values use the Retail constructor defaults of one second;
explicit zero values snap immediately, as Retail's parser replaces zero with a
small positive epsilon. During flare preparation, the Client batches a center ray and twelve perimeter
rays over the projected solar disc, excludes the local player's body, and
averages the unblocked samples. Horizontal and vertical NDC offsets use their
respective viewport dimensions, keeping the sample ring circular at non-square
resolutions. The Client now reproduces the documented five-tier limits,
primary-ring strides, center-only minimum tier, and higher-tier interpolated
inner-ring density.

This is a bounded reconstruction, not a claim of exact probe parity. Constructor
`FUN_0050d300` sets the detail thresholds to 8, 15, 25, 40, and 60, with a
probe-detail multiplier of 2, minimum tier 0, and maximum tier 5. Update
`FUN_0050da20` uses these thresholds to select a center-only sample at tier 0;
outer-ring strides of 4, 2, or 1 at tiers 1–5; and an inner ring above tier 2.
The inner ring interpolates halfway from center to the outer ring in
`FUN_0050d930`, with stride 2 at tier 3–4 and 1 at tier 5. Including the
center, those rules yield 1, 4, 7, 13, 19, and 25 positions at tiers 0–5.
Client reproduces those sample coordinates and counts and selects tiers using
the same thresholds.
The native minimum-50 clamp applies to a separate bounds margin after tier
selection, not to the tier measure. Client uses four times the projected sun
radius as a proxy for the unresolved camera field; that relationship is an
explicit approximation.
The call at `0x511ca0` passes the camera object as the second argument to
`FUN_0050da20`; that function reads camera field `+0x88` as its tier input.
`FUN_00511ca0` also writes a separate `SunEffect+0x88` from camera virtual
callbacks, so those two fields must not be conflated. The 3DMathEngine callback
receives camera projection data and the positions and collision radii of
candidate occluders in `FUN_0050c750`, but the camera field's exact meaning and
its relationship to the projected sun radius remain unresolved.
REA CLI directly analyzed `FUN_0050c750` as Evidence
`ev_3e95a89fc828a053d9c95c5e1077191baa3881a8ee137997047b00e83643ca11` from
the same Retail SHA-256. Its decompilation confirms that the callback receives
each hit object's center at `+0x2c`, its collision radius at `+0x38`, and a
camera-derived value from virtual slot `+0x40`; afterward Retail reads camera
slots `+0x2c` and `+0x20` and compares the radius-scaled result with the
candidate projection output. This supports the use of a camera-derived scale
in the occlusion path, but it does not establish that camera field `+0x88`
equals the Sun's pixel radius.
Retail also updates per-probe temporal history and filters collision
candidates, which the Client does not yet reproduce. A controlled Retail /
Client capture and runtime timing comparison remain open. Static evidence is the
local Ghidra 12.1.4 analysis of the read-only Retail executable: functions
`0x50d300`, `0x50d930`, `0x50da20`, `0x50c750`, `0x50f2a0`, `0x511690`, and
`0x511ca0`; detailed
exports are under `/home/masterbee/Dokumente/FL/reverse-engineering/librelancer/exports/2026-10-25-sun-probe-callback/`.
REA CLI independently analyzed `FUN_0050da20` from the same Retail image with
Ghidra 12.1.4 (Evidence `ev_4fe71659e9dd5f656ee8f8fe760932159da4651673099445b4815e36115769a`,
SHA-256 `ea4cb797acb1a31a7841f67200fb022a056af4df7b2f7216f8ae6424cb6d1fe9`).
The dossier confirms the tier comparisons precede the separate minimum-50
bounds margin and that tier 3 selects stride 2 for both rings.
REA's fresh auto-analysis did not create a function entry at `0x511ca0`, though
address-level instruction inspection decoded its `SUB ESP,0x30` entry and the
vtable data reference. The static local Ghidra export remains the basis for
that function's full body; this difference is recorded rather than treating
the manually created local function as a REA function dossier.

## Per-probe temporal visibility follow-up

A re-read of the full `FUN_0050da20` export shows that Retail stores a separate
visibility value for the center and each of the twelve perimeter probes. For
each probe, the routine derives a visible/occluded target from
`FUN_0050c750`, then moves that probe's stored value toward the target with
separate increase and decrease increments before clamping it to `[0,1]`. The
routine also updates the interpolated inner ring from the stored outer-ring
values. This is per-probe temporal filtering, not only a smoothed final flare
scalar.

The Client currently raycasts the selected probes, averages the unblocked
results in `GetProbeVisibility`, then eases that single aggregate in
`SunRenderer.Update` using the star's configured visibility fade durations.
Consequently, two scenes with the same instantaneous visible-ray count can
still produce different Retail output if different probes have different
visibility histories; the current Client cannot represent that state. The
caller trace resolves more of the data flow. `FUN_00511ca0` passes its elapsed
time field (`this+0x60`) to `FUN_0050da20` and separately divides elapsed time
by the Retail profile fields at `+0x2e8` and `+0x2ec` while updating the stored
sample arrays. The loader maps those offsets to `glow_fade_in_seconds` and
`glow_fade_out_seconds`, respectively; the constructor initializes both to
`0.25`. Thus both profile values participate in Retail's sample-history update
path. The exact direction and conditions associated with each value are not
fully resolved from the current pseudocode.

Within `FUN_0050da20`, the quotient using `+0x2ec` is applied to a stored probe
value in an increasing-target branch. A separate decrement uses a camera-derived
value read from `camera+0x88`, multiplied by the object's `+0x2ac` (multiplier
`2.0`) and clamped to a minimum of `50`. The quotient using `+0x2e8` is assigned
to a temporary that is overwritten before any use visible in this routine's
recovered pseudocode; this does not make the field unused in the caller's
separate update loops. The camera field's meaning and units, and the exact
relationship among the two update paths, remain unresolved. Do not infer the
profile fields' intent from their names alone or replace the observed state with
a single symmetric aggregate fade.

This is a source-level parity gap with a bounded candidate implementation
shape: retain visibility per ring sample, update each sample toward its
raycast-derived target using Retail's recovered inputs, and derive the flare
output from the filtered sample state. A direct Retail/Client visibility sweep
remains the validation gate; the Retail runtime has not been launched because
its EULA is still awaiting local confirmation.

## Retail hit-candidate qualification versus Client ray hits

The `FUN_0050c750` export also narrows the collision-filtering difference.
Retail obtains a bounded hit list (six entries in the traced call), skips
entries associated with previously processed hit IDs, and excludes the local
player plus a separately resolved object. For remaining candidates it passes
the object's collision center (`object+0x2c`) and radius (`object+0x38`) through
camera projection callbacks, then compares a radius-scaled camera result with
the candidate projection result before reporting the probe occluded. Retail
therefore does not equate every raw ray collision with a blocking result.

The Client calls `PhysicsWorld.BatchedRaycast` and increments the visible count
only when `RayQuery.Hit` is false. Its query passes `allowDynAsteroids=false`,
so the physics layer excludes dynamic asteroids and non-colliders while still
allowing `DynamicBody` and `StaticBody` hits; the renderer separately ignores
the local player's body. It does not apply the Retail hit-candidate/projected-
radius qualification to an allowed returned hit. A small or otherwise
non-qualifying ship, station, or static collider can therefore block a Client
probe even when the Retail callback would reject that candidate.

There is also a query-shape difference. Retail calls `PhySys::FindRayCollisions`
with capacity six, then iterates the returned candidates until one passes its
filters. Client's `BatchedRaycastQuery.HitHandler.OnRayHit` shortens the ray's
maximum distance to each hit and retains only the nearest allowed collider. If
that nearest collider fails a Retail-style projected-radius test, Client has no
next candidate to evaluate. A direct radius test on the current `RayQuery` hit
would therefore risk turning a ray visible even when a farther candidate should
block it.

The exact comparison threshold, projection callback units, and all Retail
hit-list exclusions are not yet mapped to Client physics types, so this is a
confirmed structural difference, not yet proof of a particular in-game false
occlusion. A parity fix needs a multi-candidate ray-query result, usable
collision bounds for Client colliders, and a matched scene with small and large
candidate occluders before changing the hit acceptance rule.

### Follow-up: recovered projection cutoff constants (2026-10-25)

A read-only check of the existing `FUN_0050c750` instruction export against
the same shipped `Freelancer.exe` resolves three constants used by the
candidate projection check. The binary bytes at `0x005db53c` decode to `0.65`
and are multiplied by the camera field at `+0x88` to form the comparison
threshold. The bytes at `0x005db538` decode to `-0.1`; the projected depth
component is clamped to at most this value before the radius projection. The
bytes at `0x005c7500` decode to `-1.0` and are used as the numerator in the
depth-scaled radius calculation.

This narrows the previously unknown threshold to `0.65 * camera[+0x88]`, but
does not identify that camera field's meaning or unit, the projection callback
units, or the complete comparison in Client terms. The Client `ICamera`
interface exposes view/projection matrices and position, with no corresponding
detail field. The constants therefore do not yet justify a candidate filter;
multi-hit ray results and mapped camera/projection units remain prerequisites.
The check used `objdump -s` on the unchanged Retail executable and the existing
Ghidra instruction window; no new Ghidra analysis was performed.

### Follow-up: shared camera probe-detail input (2026-10-25)

The existing `FUN_0050da20` instruction export shows that the same
`camera+0x88` value is compared with the Retail probe-detail thresholds 8, 15,
25, 40, and 60 before selecting the probe tier. `FUN_0050c750` reuses that
value for its `0.65 * camera[+0x88]` candidate cutoff. It is therefore a
shared camera-provided probe-detail input in both density selection and hit
qualification, rather than a value established as the projected sun's pixel
radius.

Its source, unit, and relation to the Client's projected sun radius remain
unresolved. The Client currently approximates probe-tier selection using four
times the projected sun radius; that proxy cannot yet be reused as the Retail
candidate cutoff without proving equivalent scale and units. The existing
camera-offset references and instruction exports support this role; no new
binary analysis was performed.
