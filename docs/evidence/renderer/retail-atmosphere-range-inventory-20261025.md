# Retail / SDK / NAP atmosphere-range inventory — 2026-10-25

The Client separates the rendered atmosphere shell from the gameplay query:
the planet model's `AtmosphereMaterial` samples its atmosphere texture by view
angle, while `GameWorld.InAtmosphere` checks each system object's configured
`atmosphere_range` for gameplay and HUD decisions. This inventory compares
those configured ranges in the Retail, SDK, and selected NAP system INIs; it
does not infer the Retail shader's `Fade` formula.

The reproducible scan covers the direct `*.ini` files in immediate system
directories and records their SHA-256 hashes in
`Data/NAP/QA/atmosphere-frozen-20261025/atmosphere-range-compare-20261025/`.
Each source has 69 scanned files. Retail has 127 keyed `[Object]` records with
`atmosphere_range`; SDK and NAP each have 129 and match one another exactly.

Of 126 Retail records whose system/nickname keys match, two ranges differ:

| System / object | Retail | SDK / NAP |
|---|---:|---:|
| BW07 `Bw07_planet_Hiran` | 2,100 | 2,200 |
| ST03 `St03_planet_desert_600_1` | 700 | 800 |

The three SDK/NAP records without the same Retail key are IW01 `iw01_sun`, IW02
`iw02_sun`, and ST01 `st01_01`. Retail contains `st01_01_base` at 2,150, so the
ST01 item is a nickname mismatch with a matching range. The remaining Retail
only key is also in ST01: `st01_01_base` versus SDK/NAP `st01_01`; no other
range differences were found.

The Data repository's HD-Pack decision explicitly selects HD gameplay values.
Therefore the two range changes are documented and not reverted. This inventory
does not compare rendered pixels, material assignment, Retail runtime entry
events, or the `AtmosphereMaterial.Fade` shader effect. Those visual questions
remain open pending a matched Retail/Client capture.
