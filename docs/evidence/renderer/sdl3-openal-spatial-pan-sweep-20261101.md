# SDL3 / OpenAL Soft spatial pan angle sweep (2026-11-01)

The loopback probe samples 0°, 10°, 20°, 30°, 40°, 45°, 60°, 75° and 90° to
the right, plus mirrored 30° and 45° left. It renders the same synthetic 440 Hz
mono PCM through SDL3's production pan-gain helper and two OpenAL Soft
`ALC_SOFT_loopback` contexts: basic stereo with HRTF disabled, and HRTF enabled
with `ALC_HRTF_STATUS_SOFT` queried to confirm the request took effect. Each
context is made current before its sample, and its source is stopped before
rendering.

Command:

```sh
dotnet build src/lancer/lancer.csproj -c Release --no-restore
SDL_AUDIO_DRIVER=dummy ALSOFT_DRIVERS=invalid \
LD_LIBRARY_PATH="$PWD/bin/natives/x64:$PWD/bin/natives${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}" \
src/lancer/bin/Release/net10.0/lancer --audio-backend-spatial-parity-smoke
```

Measured left/right energy ratios:

| Angle | SDL3 | OpenAL Soft basic stereo | Difference |
|---:|---:|---:|---:|
| 0° | 0.00 dB | 0.00 dB | 0.00 dB |
| 10° right | -1.52 dB | -3.86 dB | 2.33 dB |
| 20° right | -3.10 dB | -7.97 dB | 4.87 dB |
| 30° right | -4.77 dB | -12.68 dB | 7.90 dB |
| 40° right | -6.63 dB | -18.63 dB | 12.01 dB |
| 45° right | -7.66 dB | -22.53 dB | 14.87 dB |
| 60° right | -11.44 dB | -71.75 dB | 60.31 dB |
| 75° right | -17.61 dB | -149.40 dB | 131.79 dB |
| 90° right | -infinity | -149.40 dB | SDL3 hard pan; OpenAL near its measured floor |
| 30° left | 4.77 dB | 12.68 dB | -7.91 dB |
| 45° left | 7.66 dB | 22.53 dB | -14.87 dB |

HRTF loopback results:

| Angle | SDL3 | OpenAL Soft HRTF | Difference |
|---:|---:|---:|---:|
| 0° | 0.00 dB | 0.00 dB | 0.00 dB |
| 10° right | -1.52 dB | -1.06 dB | -0.46 dB |
| 20° right | -3.10 dB | -2.08 dB | -1.02 dB |
| 30° right | -4.77 dB | -2.98 dB | -1.80 dB |
| 40° right | -6.63 dB | -3.69 dB | -2.93 dB |
| 45° right | -7.66 dB | -3.94 dB | -3.71 dB |
| 60° right | -11.44 dB | -4.48 dB | -6.96 dB |
| 75° right | -17.61 dB | -4.63 dB | -12.98 dB |
| 90° right | -infinity | -4.61 dB | SDL3 hard pan |
| 30° left | 4.77 dB | 2.98 dB | 1.79 dB |
| 45° left | 7.66 dB | 3.94 dB | 3.71 dB |

The sweep confirms a growing, nonlinear channel-balance difference for this
specific OpenAL Soft mode. SDL3 is closer to the HRTF channel ratios at small
angles on this host, but diverges with angle and has no HRTF filtering, so the
energy ratio alone does not establish headphone parity. At the far-right basic
stereo samples OpenAL's quiet channel is
near the float measurement floor; those exact dB values should not be treated
as useful gain targets. This is diagnostic evidence only: it does not establish
the intended in-game mix or physical-output parity. In response, `auto` now
retains OpenAL when its active device reports HRTF enabled; forcing `sdl3`
remains available and logs that HRTF filtering is not reproduced. The result
does not justify changing the SDL3 production pan curve. OpenAL Soft documents
the HRTF request as a hint and provides `ALC_HRTF_STATUS_SOFT` for querying the
resulting state ([extension specification](https://openal-soft.org/openal-extensions/SOFT_HRTF.txt)).

## Recheck after integer-query ABI correction

The Release client was rebuilt after patch 2903 corrected `alcGetIntegerv`
to use a 32-bit integer count and requested one integer for each scalar query.
The loopback command above completed successfully and confirmed both basic
stereo and active HRTF. All reported channel ratios and differences match the
tables above to the displayed two decimal places. The incorrect query count
was therefore not the cause of the observed pan-curve difference.

The [raw recheck output](sdl3-openal-spatial-query-fix-20261101.log) preserves
the per-channel energies as well as the ratios. No physical output was used;
listener/source movement and audible continuity remain unverified.
