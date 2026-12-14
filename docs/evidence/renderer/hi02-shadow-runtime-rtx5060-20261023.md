# Hi02 shadow-map runtime on RTX 5060 (2026-10-23)

The current Release client was built with `./build.sh BuildEngine` and staged
under `Data/NAP/QA/renderer-alpha-shadow-20261023/application`. Its active NAP
snapshot was sourced from
`Data/NAP/QA/legacy-envmaps-rtx5060-20261023/sdl3-hi02-full`; all active package
archives and the manifest remain under `Data/NAP/`. `nexus-pack verify-active`
passed immediately before launch. The active manifest SHA-256 is
`3ab8e3b80092665679e8838e56c78c7113894ee4cddc11d77db1244fa1788d61`.

The invocation used `--new-game --invulnerable=on --render-shadows=on` and
`--capture-space-frame`. The log confirms the local save inventory loaded,
Hi02 restored, and gameplay entered. OpenGL initialized as 4.3.0 on the NVIDIA
GeForce RTX 5060 Laptop GPU with driver 580.196.07. The process reported the
SDL2 fallback, so this verifies the current Release renderer on NVIDIA OpenGL,
not SDL3.

The internal 1280×720 space capture is
`Data/NAP/QA/renderer-alpha-shadow-20261023/hi02-space.png` (SHA-256
`593d45a9313aa2f2477b715dc505e5f102668ccbff07830898fedb073dfab9a8`). A
same-session debug-overlay capture shows
`Shadow map: active 'Hi02_walkerlight' dir rgb=(0.824,0.463,0.102) Y=0.513`
and one asynchronous Shadow Map GPU timing sample of 0.004 ms. The overlay
capture SHA-256 is
`8df5fd6306f94f3a32272f06e2c37cd42a39395b2580c0ba3b21db48d3cd3e6e`; the
runtime log SHA-256 is
`ad0e7e3b122ea6bb7436d2441d1f929994bfd9911a6d7592795f6cf0999dc0d9`.

![Hi02 debug overlay with active shadow-map status](../../../Data/NAP/QA/renderer-alpha-shadow-20261023/debug-status-scrolled.png)

This confirms the current build creates the Hi02 shadow map on the RTX 5060.
The scene is active and the single GPU timing sample is not a performance
baseline. Neither capture isolates a cutout caster, so alpha-cutout shadow
appearance, fixed-camera shadow quality, and a controlled ON/OFF comparison
remain open.
