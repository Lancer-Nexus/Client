# Atka approach captures — NAP-only Client run (2026-10-24)

## Setup and provenance

The run used the Client snapshot
Data/NAP/QA/renderer-alpha-shadow-20261023/application-shadow-receiver-debug-2554
and NAP system assets from
Data/NAP/QA/renderer-alpha-shadow-20261023/application. The active manifest
for both paths was verified immediately before each launch; verification
outputs and all generated inputs, logs, and captures are under
Data/NAP/QA/atmosphere-parity-20261024/.

The save copies start in Iw02 aligned toward Atka, at 10,000 and 2,200 units
from its configured center (-21825, 0, 848). Retail/NAP Iw02 data sets
atmosphere_range = 2100; Atka uses planet_ice_blue_2000. The standalone
simulation was paused after loading, and --invulnerable=on was used only to
keep the close scene stable. The Client ran at 1280x720 on OpenGL 4.6 Mesa
25.2.8, Intel Iris Xe Graphics (RPL-P).

- Far image: atka-far.png, SHA-256
  55bb38bd8d59b03d7dd71f66f7ab435388312645ba240769d9f9675d3db7784f.
- Near image: atka-near.png, SHA-256
  c2f1d88b3c292a9cb7a213143501d4b393c07496d57c6e90a82110ec1401b796.

The far capture shows the planet disk with a faint violet-blue edge. At 2,200
units the surface fills almost the entire view; a separate atmospheric boundary
is not clearly distinguishable. This confirms that the NAP Client renders the
planet at both distances, but does not establish Retail parity or explain the
AtmosphereMaterial.Fade parameter. The C# fragment shader still does not read
that parameter.

## Retail comparison limit

The exact retail Freelancer.exe used for REA has SHA-256
ea4cb797acb1a31a7841f67200fb022a056af4df7b2f7216f8ae6424cb6d1fe9. The
local installation notes say this original SafeDisc executable does not start
under Wine because its SecDrv driver cannot load. A separate
FL-Discovery/EXE/Freelancer.exe has a different SHA-256 and was not treated as
an exact Retail reference or used for these captures. A controlled visual
Retail/Client A/B remains open.


## Sun-zone boundary run (2026-10-24)

The same verified NAP Client snapshot was launched with invulnerability off and
simulation paused after space load. The Iw02 zone record
ZONE_Iw02_Sun_death is centered at (-4, 0, -13), has radius 5,000 and applies
10,000 damage per second.

- At (0, 0, -5,200), 5,187 units from the zone center, the ship remained alive.
  Capture SHA-256:
  a31bfb3f2d7feef3ad620c67d40b7bc982401cc43ae18aab07de940128d3aa15.
- At (0, 0, -5,000), 4,987 units from the zone center, the screenshot showed
  the death screen. Capture SHA-256:
  28088cd2ef03821b9027761f517967d7b1ef2425b50e961ca6d70200ba50ed83.

Both launches verified the active manifests for the data and Client snapshots.
The saves, scripts, verification records, runtime logs, and screenshots are
under Data/NAP/QA/atmosphere-parity-20261024/. This confirms the C# server
damage/destruction path against the NAP zone boundary with invulnerability
disabled. It is not a Retail runtime comparison.
