# Atmosphere burn effect dispatch (2026-10-25)

Retail `Freelancer.exe` contains an atmosphere-context path that looks up
`atmosphere_burn` on the ship. The selected NAP assets include its attached
`atmosphereburn` particle effect and `atmospheric_buffeting` sound. The
read-only Retail trace and asset checks are recorded in
[`Data/NAP/QA/atmosphere-frozen-20261025/retail-atmosphere-burn-20261025/README.md`](../../../../Data/NAP/QA/atmosphere-frozen-20261025/retail-atmosphere-burn-20261025/README.md).
The effect-preparation sequence precedes the later explicit local-player check
for solar-flag/audio handling. That narrows the player-only evidence but does
not establish NPC caller coverage or the attached effect's target.

`SpaceGameplay` now adds the existing `AttachedEffect` to the player when the
ship enters the system atmosphere range and removes it on exit/unload. This
uses the normal attached particle and linked-sound path. The Client Release
build completed successfully (0 errors; warnings remain).

The initial paused captures read back black internal PNGs. A simultaneous X11
desktop capture showed that the rendered game frame itself was valid. The
capture option had frozen render time immediately after the space transition;
the NAP effect has zero initial particles, emits at one particle per second,
and keeps them for up to two seconds. That pause prevented its visual output.

I corrected the QA app so its apphost and `lancer.dll` are local copies rather
than symlinks into the old build, and pointed its config at the verified
`Data/NAP/QA/atmosphere-frozen-20261025/application` data snapshot. Both app and
data active manifests passed verification before launch. The patched runtime
capture log reports `active=True`, `attached=True`, the resolved
`atmosphereburn.ale` path and one emitter. After eight seconds of live
simulation, an X11 capture shows a yellow/orange particle plume behind the
ship near Atka. The validated comparison reuses one isolated XDG profile for
both builds, preserving the same planet and ship view. The previous build
shows ordinary smoke and smaller white particles but no orange plume. Captures
and a repeatable A/B procedure are recorded in
[`Data/NAP/QA/atmosphere-frozen-20261025/retail-atmosphere-burn-20261025/README.md`](../../../../Data/NAP/QA/atmosphere-frozen-20261025/retail-atmosphere-burn-20261025/README.md).

The current supported Release build was then launched from its Linux apphost
with the same verified data snapshot and save. The apphost loads
`lib/lancer.dll`, so `AppContext.BaseDirectory` is `application-current-release/lib/`;
the NAP snapshot must be available at `lib/packages/active.json`. After staging
the archives there and verifying that active manifest, the fresh build reached
`Client: Spawning in Iw02` and produced the same visible plume. Its capture and
hash are recorded in the QA README. This confirms the maintained patch in the
current Release build; it is not a new matched baseline A/B run.

Retail's exact state/solar flag gating, `burn_color` use, and
`AtmosphereMaterial` fade behavior remain unresolved. The Client dispatch
follows the confirmed atmosphere-range entry/exit boundary and now has a live
render A/B against the prior Client build. Direct Retail visual/audio
comparison is still needed before claiming full parity.

A separate Retail `server.dll` inspection found exported `System::InZones` and
`Zone::InZone` membership queries plus `Zone::GetProperties` (Retail server.dll
SHA-256 `9f4c1ebdcdb4784cbe21e4dd419592e669653bde63835ada41bf9dec947abbd8`).
The `InZones` wrapper enumerates matching zone IDs; the `GetProperties` wrapper
reads zone property flags. These API surfaces do not show how the simulation
consumes a zone's damage value, so Retail overlap accumulation or priority
remains unresolved. This is a bounded API observation, not evidence that
Retail lacks environmental damage.

## Static dispatch-table follow-up (2026-10-25)

A read-only pointer scan of the same Retail executable finds the candidate code
entry at `0x00545050` once, as a 32-bit word at `.rdata` VA `0x005dfee0`.
Nearby `.rdata` words form a contiguous set of code pointers. This is consistent
with a virtual-method/table entry, but the table owner and the runtime objects
that use it remain unidentified. The function body contains the previously
documented atmosphere-effect preparation before the local-player check. This
does not prove NPC ships execute the method or that the effect is attached to
each ship. The reproducible probe and raw output are in
[`retail-atmosphere-burn-20261025`](../../../../Data/NAP/QA/atmosphere-frozen-20261025/retail-atmosphere-burn-20261025/README.md).

## Client scope versus Retail ship-update scope

The Client implementation in `SpaceGameplay.UpdateAtmosphereBurn` samples only
`player.Transform.Position` and attaches/removes `atmosphere_burn` on that
local player object. The implementation therefore does not dispatch this
atmosphere effect for nearby NPC ships.

The Retail call-site trace finds effect preparation in a ship-update routine
before its explicit comparison against the local-player pointer. The companion
`common.dll` `CShip::update` path assigns an atmosphere context to ships that
pass its conditional solar-candidate query. Together these observations make
NPC atmosphere effects a concrete Retail parity question, but they do not
prove NPCs reach the Retail call site or that the prepared effect is attached to
each candidate ship. The Retail virtual-table owner/caller coverage and effect
target are unresolved; no NPC behavior change is justified from this static
trace alone.

A direct Retail runtime check of an NPC crossing a planet atmosphere remains
open while the isolated Retail profile is at its EULA dialog. The Client side
scope is established directly from source; the Retail side is a bounded static
inference, not a confirmed runtime mismatch.

## Retail system atmosphere color-key trace (2026-10-25)

A read-only x86 pointer scan of the same `Freelancer.exe` (SHA-256 above)
finds direct references to the `.rdata` strings `ambient_color` (VA
`0x005dc7b8`) and `burn_color` (VA `0x005e0508`). In the surrounding INI
reader at `0x00520cbb`, Retail reads the three indexed `ambient_color`
components, multiplies them by the global float at `0x005c7f68`, and writes a
12-byte vector beginning at object offset `+0xc0`. At `0x00548688`, it reads
three `burn_color` components, applies the same multiplier and writes a vector
at `+0x1f4` (components at `+0x1f4`, `+0x1f8`, `+0x1fc`). The functions' object
classes and these fields' downstream consumers are not identified by this
bounded trace; it does not establish that either color affects the atmosphere
shell or burn particle effect.

The Client parses both keys in `Data.Schema.Universe.SystemObject` and copies
them into `GameData.World.SystemObject`, but current `LibreLancer` runtime
source has no reads of `BurnColor` or the system object's `AmbientColor`. This
is a concrete source-level feature gap candidate, not yet a verified visual
mismatch: Retail field consumption and the intended relation to atmosphere
rendering remain unresolved. Do not tint the shell or burn effect from these
values until a Retail consumer or controlled runtime comparison confirms their
meaning.
