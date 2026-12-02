# Retail star zone fade durations (2026-10-25)

The Retail `[Star]` parser reads `zone_occlusion_fade_in` and
`zone_occlusion_fade_out` as separate floating-point values. The star loader
stores fade-in in the duration consumed by the increasing-target branch
(`+0x2c`) and fade-out in the duration consumed by the decreasing-target
branch (`+0x28`). The `Sun` model carries both durations, and
`GameItemDb.InitStars` copies the parsed values, using the Retail constructor
default of 2 seconds when either entry is absent. `SunRenderer.Update` selects
the duration for the current transition direction and snaps immediately for a
non-finite or non-positive duration.

The shipped `DATA/SOLAR/stararch.ini` supplies 1 second for both values on its
star profiles. This removes the prior 2-second Client fade mismatch for those
profiles. Runtime timing against a controlled Retail capture remains unverified.
