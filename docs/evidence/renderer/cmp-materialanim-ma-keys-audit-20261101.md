# Retail CMP `MaterialAnim` / `MAKeys` inventory

## Input and method

The read-only reference input was the local retail installation at
`/home/masterbee/Dokumente/FL/DATA`. A temporary .NET scanner used the existing
LibreLancer UTF node parser (`UtfFile.parseFile`) to inspect every recursive
`*.cmp` file and the children of root `MaterialAnim` nodes. It did not modify
or copy retail assets into the repository.

The scan found 511 CMP files; all 511 parsed. There were 77 named animation
tracks and 14 `MAKeys` leaves. Across all 77 tracks, `MACount` is positive and
`MADeltas` contains exactly `MACount * 5` floats; all 14 `MAKeys` arrays contain
exactly `(MACount - 1) * 4` floats. This confirms that `MAKeys` occurs in
original assets and validates its tuple counts; it does not establish how the
retail executable interpolates or loops the values.

## Tracks with `MAKeys`

| Retail relative path | Track | `MACount` | `MAKeys` floats |
|---|---|---:|---:|
| `BASES/GENERIC/ocean_lime.cmp` | `ocean_a_256` | 2 | 4 |
| `BASES/GENERIC/ocean_navy.cmp` | `ocean_a_256` | 91 | 360 |
| `BASES/GENERIC/ocean_blue.cmp` | `ocean_a_256` | 2 | 4 |
| `BASES/GENERIC/ocean_green.cmp` | `ocean_a_256` | 2 | 4 |
| `BASES/KUSARI/ku_kyushu_equip.cmp` | `watergreen021212153242` | 80 | 316 |
| `BASES/KUSARI/ku_02_honshu_cityscape.cmp` | `sign021204170522` | 2 | 4 |
| `BASES/KUSARI/ku_03_kyushu_cityscape.cmp` | `sign1.avi030107173323` | 64 | 252 |
| `BASES/KUSARI/ku_03_kyushu_cityscape.cmp` | `new_banners030107173323` | 2 | 4 |
| `BASES/RHEINLAND/rh_01_bizmark_cityscape.cmp` | `banner1021028164103` | 11 | 40 |
| `BASES/LIBERTY/li_04_forbes_cityscape.cmp` | `banner2manh` | 2 | 4 |
| `BASES/LIBERTY/li_04_forbes_cityscape.cmp` | `banner4_crop` | 11 | 40 |
| `BASES/LIBERTY/li_resort_waterscape.cmp` | `li_resort_fountain021121174646` | 340 | 1,356 |
| `BASES/BRETONIA/br_01_avalon_cityscape.cmp` | `banner2021022095954` | 2 | 4 |
| `BASES/BRETONIA/br_01_avalon_cityscape.cmp` | `monster021022095954` | 6 | 20 |

## Renderer TODO

`MaterialAnim` now retains the raw `MAKeys` float tuples. It still evaluates
each `MADeltas` duration independently and does not apply those keys. The next
implementation step is to establish the transition semantics and total-cycle
clock using representative tracks, then compare the rendered sequence with the
retail client. Do not infer runtime behavior from array lengths alone.
`DfmFile` has no `MaterialAnim` root parser; the confirmed tracks are in CMP files. A DFM displayed as a part of a CMP may still be
associated with that enclosing CMP's material animation collection.

## Binary search status

Read-only REA/Ghidra 12.1.4 searches of `Freelancer.exe` and `rendcomp.dll`
for `MaterialAnim`, `MAKeys`, and `MADeltas`, plus `MAKeys` searches of
`flmaterials.dll`, `common.dll`, and `engbase.dll`, returned no defined-string
matches. Ghidra's defined-string inventory is incomplete for packed or
undefined text, so this does not locate or rule out the code. Hashes, Evidence
IDs, and search limits are recorded in the local
`2026-11-01-materialanim-static-search.md` note under the reverse-engineering
workspace; that machine-local note is not part of this repository.

The inventory and string search are data-structure/static evidence only. They
are not a visual or timing parity result; locating the evaluator through code
references and checking its behavior in the retail runtime remain open.
