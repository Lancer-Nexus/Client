# RTX 5060 Hi02 renderer runtime profile (2026-10-23)

## Runtime and provenance

The Release client ran SDL3 3.4.18 and OpenGL 4.3.0 on the NVIDIA GeForce RTX
5060 Laptop GPU, driver 580.196.07, at 1280×720 with VSync off. The OpenGL
version string included a three-part version (`4.3.0 NVIDIA …`); the startup
parser fix is covered by `OpenGlVersionStringTests`.

The application mounted the 13-package active snapshot in `active.json`.
Every archive passed `nexus-pack verify`; `nexus-pack verify-active` passed
before launch. `package-sha256.txt` records their byte sizes and hashes. The
base package inputs came from
`Data/NAP/.runtime-test-stage/renderer-assets-20261019/pack-inputs`; the
Hi02 player-start override came from
`Data/NAP/.runtime-test-stage/asteroid-profile-20261019/pack-inputs/EXE/newplayer.fl`.
The only loose game file in the isolated application root was `EXE/freelancer.ini`,
copied from the NAP inputs so the client could identify the game root. There
was no loose `DATA` directory. The manifest, source roots, and archive hashes
are captured in `active.json` and `provenance.json`.

## Controlled paused capture

The client entered Hi02, F1 opened the pause menu, then F9 started the armed
300-frame capture. The paused screenshot shows the rendered scene behind the
pause menu. The cumulative dropped-simulation counter remained at 48 for all
300 rows. Renderer options were identical across the three moving captures and
the paused capture: HDR, bloom, SSAO, shadows, soft particles, normal and Surface
PBR maps, environment maps, diffuse IBL, dynamic lighting, transient effect
lights, weapon muzzle lights, sun ambient, lens glow, and lens flare were on;
VSync and antialiasing were off. Anisotropy was 16.

| Paused capture metric | p50 | p95 | p99 |
|---|---:|---:|---:|
| Frame interval (ms) | 1.197 | 1.836 | 2.553 |
| CPU update + draw (ms) | 1.110 | 1.707 | 2.342 |
| FPS | 835.1 | 888.7 | 910.8 |
| GPU opaque pass (ms) | 0.033 | 0.037 | 0.039 |
| GPU transparent pass (ms) | 0.113 | 0.116 | 0.119 |
| GPU shadow-map pass (ms) | 0.004 | 0.004 | 0.005 |
| GPU SSAO pass (ms) | 0.021 | 0.021 | 0.021 |
| GPU bloom extraction (ms) | 0.012 | 0.013 | 0.013 |
| GPU tone-map pass (ms) | 0.018 | 0.018 | 0.018 |

The per-pass GPU timings are asynchronous samples and must not be summed as
whole-frame GPU time. The pause menu is part of this capture. Shader-side
animation and render work can continue while gameplay simulation is paused.

## Moving captures and limits

Three unpaused 300-frame captures with the same NAP snapshot and options had
FPS medians of 183.9, 205.7, and 156.1. Their median frame intervals were 5.44,
4.86, and 6.41 ms; median transparent-pass GPU times were 0.84, 0.56, and
0.60 ms. Draw and effect counts varied between runs. These are scene-load
samples, not a before/after comparison or a stable performance baseline.

The captures demonstrate a real Hi02 scene on NVIDIA OpenGL with the current
renderer options and working pass timers. They do not establish image-quality
acceptance across scenes, performance targets, or behavior on other drivers.
The screenshot also shows active combat and nebula effects, so it is not a
fixed-camera material comparison.

## Artifacts

- [Active Hi02 frame](hi02-active.jpg)
- [Paused Hi02 frame](hi02-paused.jpg)
- [300-frame paused profile](profile-paused.csv)
- [Moving profile 1](profile-moving-01.csv), [2](profile-moving-02.csv), and [3](profile-moving-03.csv)
- [Active package manifest](active.json), [provenance](provenance.json), and [archive hashes](package-sha256.txt)
- [Armed runtime log](run-armed.log)
