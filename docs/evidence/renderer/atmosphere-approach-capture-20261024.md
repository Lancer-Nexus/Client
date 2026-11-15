# Atka atmosphere approach capture — 2026-10-24

## Capture setup

This is a Client-only visual baseline made from the maintained NAP QA snapshot.
The capture script is
[`capture-approach.sh`](../../../../Data/NAP/QA/atmosphere-parity-20261024/capture-approach.sh);
the save and image are in that same QA directory. The script verified both
active manifests with `Nexus.Packaging.Cli verify-active` immediately before
launch. Data and application `packages/active.json` have the same SHA-256:
`3ab8e3b80092665679e8838e56c78c7113894ee4cddc11d77db1244fa1788d61`.
The verification outputs are `atka-approach-data-verification.txt` and
`atka-approach-app-verification.txt` beside the capture.

The save places the player at `(-21825, 0, -3152)`, 4,000 units from the Atka
center at `(-21825, 0, 848)`. This is outside the planet's 2,100-unit
`atmosphere_range`, with the planet large in frame. The capture used the same
Retail-derived NAP data and graphics setup as the existing 10,000-unit far and
2,200-unit near saves. The near save places the camera only 200 units above the
planet radius and crops the atmospheric limb from the view; it is not a useful
limb comparison.

The run used the packaged Client with `--pause-after-space-load` and
`--capture-space-frame`, producing a 1280x720 first-space-frame screenshot.
`--invulnerable=on` is present only to keep the player alive while capturing; it
does not affect the atmosphere shader. Runtime output records entry into IW02,
the paused standalone state, and successful frame readback.

## Observation and limits

`atka-approach.png` shows a thin blue-violet atmospheric rim around the visible
planet limb, most clearly at the left and right edges. This confirms the current
C# renderer draws a visible shell during this close approach. It does not
establish Retail parity, the shell's exact fade curve, or any
`burn_color`/`ambient_color` contribution. No matching Retail capture was made,
and the paused first frame does not test movement through the atmosphere.

The atmosphere material passes its `Fade` scalar to the shader, but the current
fragment shader does not consume it. REA's Retail `shading.dll` trace found the
`Fade Off` and `Fade 1D Texture` sampler registrations, but did not recover the
material scalar's constant offset or a planet-approach equation. See the
[Retail Fade investigation](atmosphere-fade-retail-20261017.md) and the
[combined atmosphere and sun-zone parity notes](atmosphere-and-sun-zone-parity-20261024.md).

## Artifact hashes

- `atka-approach.fl`: `52879ddad94d97c0ca799ef53f0bc5286d6a5742828fdaea321dd9b8e3c583ce`
- `atka-approach.png`: `ee55378acc49ceb74d75c350a85fb2f01d4e6be82377eea4667f1d3780cbeb44`
- `capture-approach.sh`: `6053f88f4f38cf85aa0c6f66684f46fdd39f3938083f6de17e0344c607ef9511`
- `atmosphere.ini`: `c6485a5beb9f13d251ba5077003aa778b16910e4b80208dbdd33a335f9f9d935`

## Client NAP boundary sweep after fade stabilization — 2026-10-25

A follow-up sweep used the current Release build
(`src/lancer/bin/Release/net10.0/LibreLancer.dll`, SHA-256
`fce5426af439eea71bf18a753fb17cecc22f8e3ccd3edf932b0d7ecc9d7c94a4`) with
the verified NAP-only QA application and the clean IW02 overlay. The QA
manifest is SHA-256
`42d961c5aa33e2c7e6d1bc5efb192f59f69eb9639238c6bca58345bc58e3fee4`; the
overlay archive is SHA-256
`8dc09cc2af8da75adda318900cc1671aee9728bcfa0a979dc34bf5826991051a`. The
manifest was verified before each launch. The captures used the same Atka
planet, `--pause-after-space-load`, `--invulnerable=on`, and 1280x720 output.
Each current-build log records `fade active=False` and `overlayAlpha=0`, so the
space-entry fade had completed before capture.

The radial captures at 3,500, 3,000 and 2,500 units show the violet shell at
the limb when it remains in frame; at the closer radial positions the surface
fills or clips the view. A tangential pair brackets Atka's configured
`atmosphere_range = 2100`: at player distance 2,200 the camera is 2,185.7 units
from the planet center, outside the range; at player distance 2,050 the camera
is 2,035.8 units away, inside it. Both frames show a visible violet limb shell.
There is no obvious step change in the shell across this Client-only pair. This
is a qualitative observation, not evidence of Retail parity or a measured fade
curve. Ambient traffic appears in the frames, so they are not suitable for
pixel-difference acceptance.

The images, position-specific saves, logs, and package verification record
are under
`Data/NAP/QA/atmosphere-frozen-20261025/sun-zone-damage/clean-overlay-20261025/approach-sweep-20261025/`;
`runtime-artifact-sha256.txt` records their hashes. The first exploratory
3,500/3,000/2,500 images in this folder, without `-current-build` in their
filenames, came from an older Client DLL and are excluded: their capture logs
do not establish that the entry fade had completed.

Retail's exact `AtmosphereMaterial.Fade` mapping and shader effect remain
unknown, and no Retail runtime capture was made. The Client fragment shader
still declares but does not consume `Fade`. Do not change its equation from
this visual sweep alone.

