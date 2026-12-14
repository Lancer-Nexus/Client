# Soft-particle live option and paused M01A A/B (2026-10-23)

## Change

The Effects panel exposes SOFT PARTICLES and a DEPTH FADE DISTANCE slider
covering the validated 0.05–20 range. The checkbox initializes from
GameSettings.RenderSoftParticles and applies its selected value immediately.
The distance is applied when the options panel closes, or along with the
checkbox when it is clicked. Both values are saved through Game.ApplySettings.
The renderer checks the toggle each frame and rebuilds its sampled scene-depth
target when the requested mode changes. Settings regressions cover toggle
copy/apply/INI reload and distance validation.

After the Release application was refreshed from the current build, a NAP-only
M01A launch displayed the distance slider in the Effects panel without
overlapping the other controls. The capture proves rendering and placement of
the control. Changing the value through mouse input and confirming the saved
distance still need a dedicated interaction check.

![Soft-particle depth-fade slider in the NAP Effects panel](../../../../../Data/NAP/.runtime-test-stage/soft-particles-live-20261023/application/captures/effects-slider.png)

## Runtime comparison

The Release client (40f4d13-git) ran at 1280×720 in Xephyr with Mesa 25.2.8
llvmpipe. It loaded NAP data and the interface, entered Mission_01a and
FP7_system, and ran the fp7_base_explode trigger. F1 paused the single-player
scene. The Effects panel was opened while paused; the checkbox changed live and
the setting was written to the isolated profile.ini.

The OFF and ON root-window captures were made 0.586 seconds apart from the
same paused scene. The camera and mission simulation remained paused. A crop
around the explosion plume (x=560..790, y=270..470) has mean absolute RGB
change 2.09; 8,065 of 46,000 pixels have a maximum channel change above 6.
These coarse metrics include the translucent menu and possible shader/effect
animation. They show a visible mode response, not a calibrated depth-fade curve.

![Paused M01A explosion with Soft Particles off and on](../../../../../Data/NAP/.runtime-test-stage/soft-particles-live-20261023/explosion-paused-ab.png)

Original captures: [OFF](../../../../../Data/NAP/.runtime-test-stage/soft-particles-live-20261023/explosion-off-paused.png), [ON](../../../../../Data/NAP/.runtime-test-stage/soft-particles-live-20261023/explosion-on-paused.png). The UI is visible in [the Effects panel capture](../../../../../Data/NAP/.runtime-test-stage/soft-particles-live-20261023/effects-panel-2.png).

## NAP provenance and limits

The isolated application and all 13 NAP archives are under
Data/NAP/.runtime-test-stage/soft-particles-live-20261023/application/.
The base package inputs came from
Data/NAP/.runtime-test-stage/renderer-assets-20261019/pack-inputs/;
runtime.nap was rebuilt from those NAP inputs with the base EXE/newplayer.fl
so --new-game entered M01A. No loose DATA directory was present. Every archive
passed nexus-pack verify, and the active manifest passed nexus-pack verify-active;
the output is retained in
Data/NAP/.runtime-test-stage/soft-particles-live-20261023/prelaunch-verification.log.
The runtime log is
Data/NAP/.runtime-test-stage/soft-particles-live-20261023/runtime-xephyr.log.

This llvmpipe run is not a hardware performance result. The menu overlay,
continued shader animation, one explosion, and one camera angle do not establish
fade calibration, viewport edge behavior, transparent-material coverage, or
quality across other scenes.
