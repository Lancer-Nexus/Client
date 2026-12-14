# Shield hit effects parity — 2026-10-24

## Retail data

Retail `DATA/EQUIPMENT/st_equip.ini` (SHA-256
`fa1fd6212402c86b6828e4e3a93695c6a1a00ace332db538437eba9bd3a714d6`)
contains shield definitions with `shield_hit_effects` entries at 0, 100 and
500, mapping faction variants such as `gf_li_shield01/02/03`. Retail
`DATA/FX/SHIELDS/shields_ale.ini` (SHA-256
`131a9d3977b368af044251d377b912fdf6a1416cb0843b103d747dbf2385bd1b`)
registers the variants against faction Alchemy resources and effect CRCs. The
NAP snapshot includes corresponding FX definitions in
`Data/NAP/Effects/fx/shields/ShieldsAle.ini` (SHA-256
`1aede419f9a0123a1164c5240c39a2a9fbd4d62564496ac012aa55d2046fdae5`).
These assets prove that the data and effects exist, but do not establish the
runtime meaning of the numeric thresholds. A controlled Retail hit sequence is
still needed to confirm which effect is selected and when.

## Retail binary observations

REA/Ghidra 12.1.4 inspected the x86 Retail `server.dll` (SHA-256
`9f4c1ebdcdb4784cbe21e4dd419592e669653bde63835ada41bf9dec947abbd8`). It
contains the string “Implement me! Linked shield damage!” at VA `0x6e535e0`.
An incoming reference at `0x6ddadb2` pushes that string from a code block that
Ghidra did not assign to a function. The observed instructions compare a value
to `0x100` before reaching the log call. A fresh instruction-level check confirms
that address `0x6ddadb2` decodes as `PUSH 0x6e535e0` and has a DATA reference to
the string object; Ghidra resolves the source as not in a function. This is
evidence of an unfinished linked shield-damage path, but the missing function
boundary prevents a complete behavioral reconstruction. Evidence:
`ev_6809c4cdec8ec501607501ffe77f99ca6b47effd91b693975b649637fedeefd1`,
`ev_b9f464731ab84560c60f528b40266fd8f0589e93014a535c31e871225cea959c`,
`ev_432ddf79557029367ba8d2bea699167a112a49394aebf96f48db1dab1cbf02b4`,
`ev_f8115da6dbf557eee33b3150c06d5862955761ae5d69b95383c59f75324fe30d`,
`ev_6898eca7db1df322e144304d0e68bd547cbd6c3de43b84cc581d663113730391e`.

Literal/procedure traces for shield-hit terms in Retail `Freelancer.exe`,
`server.dll`, `common.dll`, `equipresources.dll`, `rendcomp.dll`, `shading.dll`,
`gundll.dll` and `engbase.dll` did not locate a named
`shield_hit_effects` consumer. In fresh Ghidra 12.1.4 searches, `equipresources.dll`
(SHA-256 `a99f28e11fb39def1551432177ee56c0bc6ec2d222423fc2067dd1f053a490f9`)
had no exact string matches for `shield_hit_effects` or `gf_li_shield01`; the
broad `shield` search returned equipment display names. `gundll.dll` (SHA-256
`1e441bc27cf7779d893dc59d2cf52b39c28dee17172f0ae08edd183e481b2410`) had no
matches for `shield_hit_effects`, `gf_li_shield01`, `shield impact`, `shield
bubble` or `shield damage`. Evidence IDs for these bounded inventories are
`ev_c58a7cc2f30a227565020b8bb197e1afc6804bef19885a9c33423629e6cbc685`,
`ev_e241ee1b90d53c7431e2b803ac2f428156aed6b3634f09966699fbf25f202557`,
`ev_70d194885bee087efb835f6c2c67bb959e2c0e0fd1e152bf3de33905e6808720`,
`ev_0eb267b18231dd31a3af8456228fc2408f883d3dd82c963c1ddfa010a5a5d2a0`,
`ev_8c4642ee049f6f488525450e9c04e1dd68ebc148a77b369268a405e0fad4f969`,
`ev_43bccca3ae7907355aef61caefd6ae9d5ffa2624f0622bf022215bd26bf85d5d`,
`ev_30e62e6ba1de2b006057d7165d49fff70a5ff1f1f1360308af287d184936c861` and
`ev_e951c2ca1aabc06e99d7970ecd7b0b4898c2a2e022485924253e6e4d1afce247`.
These bounded searches do not prove that the behavior is absent; parsed data
may be accessed indirectly.

## C# network and runtime path

`ShieldGenerator` parses `ShieldHitEffects`. In the C# client, the server
validates fire requests and reconstructs projectiles in `ServerWorld.FireProjectiles`;
it broadcasts `ProjectileSpawn` data to clients. The firing client skips the
server echo of its own projectiles, while other clients reconstruct them through
`IClientPlayer.SpawnProjectiles`. Every client then raycasts its local projectile
copy in `ProjectileManager.Update`. On the authoritative server, the same local
collision path calls `ServerWorld.ProjectileHit`, which applies shield/hull
changes through `SHealthComponent.Damage`.

Shield energy is included in periodic `ObjectUpdate` packets and applied by
`CGameSession.Space.UpdateObject`. Thus projectile impacts are locally predicted
on clients, and the shield value used by a local effect may lag the server's
collision result by a network update. The current code has no dedicated
shield-hit event carrying the authoritative absorbed-hit result. An effect
triggered solely from the locally predicted collision and cached shield value
can therefore be missing or false near shield depletion. Area damage has a
separate server path and is not represented by projectile contact points.

No runtime consumer should be described as Retail-equivalent until the numeric
threshold rule is established and the prediction behavior is compared against
Retail. A robust multiplayer implementation likely needs an authoritative hit
signal (or a validated prediction/reconciliation rule) for the shield effect.
A NAP runtime image comparison remains pending; no automated tests were run.
