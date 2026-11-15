# SDL3 and OpenAL spatial panning probe (2026-11-01)

This diagnostic renders the same synthetic 440 Hz mono PCM through the SDL3
split-stream path and OpenAL Soft `ALC_SOFT_loopback`. It compares only the
left/right channel energy ratio, so it does not claim equal loudness or audible
parity. The OpenAL context explicitly requests `ALC_STEREO_BASIC_SOFT` using
`ALC_SOFT_output_mode`, then reads back the selected output mode. OpenAL Soft
defines this as basic two-channel mixing (for example, pan-pot). The source is
explicitly stopped before every OpenAL angle sample so each measurement starts
from the same source state.

The probe ran with `SDL_AUDIO_DRIVER=dummy` and
`ALSOFT_DRIVERS=invalid`; no physical output was used. Command:

```sh
SDL_AUDIO_DRIVER=dummy ALSOFT_DRIVERS=invalid \
DOTNET_ROOT=/opt/dotnet-10 DOTNET_ROOT_X64=/opt/dotnet-10 \
LD_LIBRARY_PATH="$PWD/bin/natives/x64:$PWD/bin/natives${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}" \
src/lancer/bin/Release/net10.0/lancer --audio-backend-spatial-parity-smoke
```

Output:

```text
OpenAL loopback output mode: basic stereo.
SDL3/OpenAL Soft spatial stereo comparison: same 440 Hz mono PCM, 48 kHz float stereo output; OpenAL uses SOFT_loopback.
center: SDL3 L/R=0.00 dB (29999994600,29999994600; 14336 frames), OpenAL L/R=0.00 dB (0.21279,0.21279), delta=0.00 dB.
30deg-right: SDL3 L/R=-4.77 dB (14999994880,44999993800; 14336 frames), OpenAL L/R=-12.68 dB (0.02746,0.50880), delta=7.91 dB.
45deg-right: SDL3 L/R=-7.66 dB (8786791160,51213203340; 14336 frames), OpenAL L/R=-22.53 dB (0.00334,0.59778), delta=14.87 dB.
45deg-left: SDL3 L/R=7.66 dB (51213203340,8786791160; 14336 frames), OpenAL L/R=22.54 dB (0.59796,0.00333), delta=-14.88 dB.
```

The symmetric center and mirrored-side results validate the probe's basic
direction handling. The off-center balance differs materially, so the SDL3
spatial panning curve is not yet equivalent to this OpenAL Soft stereo mode.
After adding the explicit source stop, a repeated run produced the same channel
ratios at all four angles, ruling out residual playback between samples as the
cause of the measured deltas.
This probe does not determine the desired game mix or establish parity with
all OpenAL output configurations. Keep the production curve unchanged until
the OpenAL behavior and in-game audible result are understood.

OpenAL Soft's output-mode definition is documented in the primary
[`ALC_SOFT_output_mode` extension](https://openal-soft.org/openal-extensions/SOFT_output_mode.txt).
