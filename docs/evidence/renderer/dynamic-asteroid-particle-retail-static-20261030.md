# Retail static trace: dynamic asteroid particle effects

Date: 2026-10-30. This note records static evidence only. It does not claim
that the particle effect was observed during gameplay.

## Artifact and evidence

- Retail `Freelancer.exe`, SHA-256
  `ea4cb797acb1a31a7841f67200fb022a056af4df7b2f7216f8ae6424cb6d1fe9`.
- REA / Ghidra 12.1.4; analysis Evidence bundle (22 records):
  `/home/masterbee/Dokumente/FL/reverse-engineering/librelancer/exports/2026-10-30-dynamic-asteroid-particle-audit.json`.
- Parser dossier: `FUN_00408cd0`, address `0x00408cd0`, Evidence
  `ev_91c861c89771ecbf628567f046ba64fd9aed15f241f11d9aa3bc25e8a980ff94`.
- Copy/assignment dossier: `FUN_00408d20`, Evidence
  `ev_b286c2e58526f1456202159cc005df5fcfeb565ade39868ea52756b4ab441fbc`.
- Parser-table reference: Evidence
  `ev_31d1234700c1a3daee022207a5d1903c40be86758ce5bd4ff339ba5f79c3624f`.

## Observed static path

`FUN_00408cd0` first delegates to `FUN_00406dc0`. When that parser does not
consume the current value, it checks the literal `particle_effect`, reads its
string, calls the imported `COMMON.DLL::CreateID`, writes the resulting 32-bit
ID to `this + 0x54`, and sets the byte at `this + 0x58` to `1`. The function is
78 bytes long (`0x00408cd0`–`0x00408d1d`) and contains the direct string
reference at `0x00408ce5`.

`FUN_00408d20` performs an RTTI cast from `Archetype::ICliObj` to
`Archetype::CliDynamicAsteroid`. It copies the fields at offsets `+0x54` and
`+0x58` from that object into the destination. This establishes that the parsed
ID and its flag survive this type's copy/assignment path.

The parser has no direct code caller in Ghidra's resolved call graph; its
function address is referenced from data at `0x005c7a80`. This is consistent
with callback/table dispatch, but this evidence does not resolve the dispatch
site or prove that every relevant INI entry reaches it.

## Limits and remaining work

- These observations establish parsing and copying, not an invocation of the
  named particle effect. The exact destruction/damage call path and visible
  timing remain unresolved.
- The `explosion_impulse` literal was not found in the prior bounded search of
  installed EXE/DLL string inventories. String-inventory absence is not proof
  that the key is unused; the field's consumer and numerical semantics remain
  unknown.
- A controlled Retail run must damage or destroy a dynamic asteroid and an
  asteroid mine, capture the particle/effect behavior, and compare the same
  authored data in the Client before runtime parity can be claimed.
