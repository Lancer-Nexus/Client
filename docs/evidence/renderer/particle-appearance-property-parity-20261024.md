# Retail particle appearance properties and C# parity boundary (2026-10-24)

## Retail artifact

REA/Ghidra 12.1.4 inspected `/home/masterbee/Dokumente/FL/EXE/alchemy.dll`,
SHA-256 `9afdfdd54f3550fe499646e81cbd02519fa9cd9003e22a009c4b0a7eed042e79`.
The defined-string inventory includes `RectApp_ViewingAngleFade`,
`ParticleApp_UseDynamicRotation`, `ParticleApp_SmoothRotation`,
`ParticleApp_LifeName`, and `ParticleApp_DeathName` (Evidence
`ev_a854841f207928b1a531500d27e72575eb907b00cf9470d0a8465a915023cc78`).
The `LifeName` property registration falls back through a generic property
registration call in `FUN_06231cf0` (Evidence
`ev_1e6ea7eaa85db151c669cc6dfed0ce4aee24e708a80969214b45745eefc5ab39`).

This establishes that Retail ALE exposes these appearance controls. It does
not establish their update/render equations: the string references lead into
property registration, and the inspected material/render binaries do not
contain a recovered implementation for these controls. In particular, the
Retail `ViewingAngleFade` curve remains unverified.

## C# implementation inspected

`FxRectAppearance` reads and serializes `RectApp_ViewingAngleFade`; when enabled,
its draw path multiplies particle alpha by `FxBasicAppearance.GetViewingAngleFade`.
That helper returns the clamped cross-product magnitude of normalized particle
and view directions, equivalent to `abs(sin(angle))`. `FxParticleAppearance`
also reads the dynamic-rotation and smooth-rotation flags. These paths show the
controls are represented in C#, but do not prove complete Retail runtime parity.

## Follow-up

Compare a controlled Retail and C# ALE scene with `ViewingAngleFade` toggled and
camera angle swept across edge-on, oblique, and face-on views. Until then, keep
the C# curve classified as an implementation approximation rather than a
confirmed Retail formula. The REA snapshot is
`/home/masterbee/Dokumente/FL/reverse-engineering/librelancer/snapshots/alchemy-particle-appearance-properties-20261024.gpr`.

## Runtime rotation flag follow-up (2026-10-24)

`FUN_0622ef10` registers the Retail `FxParticleAppearance` class and its
vtable (Evidence
`ev_d18f197206bff4bee24dca0ccfc490617c523c40cb0a27c149fd1bcf7b84018e`). The
vtable bytes are retained as Evidence
`ev_f86c787c7048e2b1f5b2a0280aad0c546e42cf002c361c8877c31355c9363bc6`; the
observed functions include the class's reference-count release routine, but
Ghidra does not recover the dynamic/smooth-rotation behavior from this table.
An xref query for `ParticleApp_UseDynamicRotation` returned no static
references (Evidence
`ev_cffc2117095561c5a2fb90cdf4e74d387560ec6c46f0319d759e0512d21c24c8`). That
limited result does not prove the property is unused: the ALE property system
may dispatch through generic tables or computed references.

In the C# tree, `UseDynamicRotation` and `SmoothRotation` are read in
`FxParticleAppearance` and serialized, but no runtime code reads either flag.
This is a concrete candidate parity gap. Their intended effect on child-effect
orientation and smoothing is still unknown, so implementing behavior from the
names alone would be speculative. Recover the Retail setter/update path or
compare a controlled ALE child-effect scene before changing runtime behavior.

## Flag storage and remaining consumer gap (2026-10-24)

Byte searches for the ALE property IDs found the Retail getter and setter
methods. `FUN_06231930` reads bit 0 for `UseDynamicRotation` and bit 1 for
`SmoothRotation` from the 32-bit value at `this + 0xA0` (Evidence
`ev_6c7e9d08841a1c12a957c4b23fb2f77f213ef2fb90c5375e4737b5c912776f7e`).
`FUN_06231980` sets or clears those same bits (Evidence
`ev_fe3aa1ea31fc0b30ff48bae8ecd6eb6344fc430cda59fcac1c3fe1ca6cab15e4`).
The property ID and name table is retained as Evidence
`ev_4640d68a0db3299877c43ecc2fb69d43d554f1a63698fc941866a08ebc0d4574`;
the byte searches for both IDs are Evidence
`ev_326c0c4c33e30018980c4f59639a9e5ea065b828b8e525fca217dece982e7fdd` and
`ev_2a345f68a1227753de7e2e8fec8c9daf953d22750451498770160a5730b0dde9`.

Searches for direct 32-bit reads from offset `+0xA0` found the property getter
and other routines. The examined non-accessor matches are in constructors or
destructors whose bodies initialize, copy, and release object storage
(Evidence `ev_20404e06b2501bb14dc8146e76220e88b1995fe9278b425a762cd2bd7e417509`;
for example `FUN_06231360`, `FUN_06234ec0`, and `FUN_0623a700`).
This bounded signature search is not a complete data-flow proof: it does not
cover alternate instruction encodings, indirect access, or all possible
object aliases. Therefore no renderer/update consumer has yet been identified.
The no-runtime-reader statement above applies to the inspected C# tree; the
Retail consumer question remains open. The current REA snapshot is
`/home/masterbee/Dokumente/FL/reverse-engineering/librelancer/snapshots/alchemy-particle-rotation-consumers-20261024.gpr`.

## Retail property dispatch slots (2026-10-24)

The function-pointer value for `FUN_06231930` occurs at `0x624e74c`, and the
value for `FUN_06231980` occurs at `0x624e750` (byte-search Evidence
`ev_60834def12258ce548d7638f51d4e12c78aef471250b8f23d8651a45e75ea46c` and
`ev_a19bcc084be10a106e8237fa916a7a4bff5a3d547d978d45ba86314b6d05649a`).
Xrefs from the getter and setter identify those data slots, and the paired
code stubs at `0x62316b5` and `0x62316c5` jump to the corresponding methods
(Evidence `ev_909e6851eb24195fc4bce62fa12c0c880457cb43ea99bf526ebd125cc457fb3c`,
`ev_7ac829c5f800a273f7237db263162b0f76e6969b5f740b5c76e84e054c7e7d84`,
`ev_820f274f37b0d159c5e141e3951dc0322e3f4986cb2642ff5a9a6df0caf96d4b`, and
`ev_f47a2ecaf9573fe1b4d1a5ed81657daf93216be0593855b57f6c866414f71585`). This confirms property-dispatch exposure,
