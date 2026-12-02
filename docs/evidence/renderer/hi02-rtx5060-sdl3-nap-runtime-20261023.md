# Hi02 SDL3 NAP runtime on RTX 5060 (2026-10-23)

The current self-contained SDL3 Linux client started from an isolated run root
under `Data/NAP/QA/legacy-envmaps-rtx5060-20261023/sdl3-hi02-full/`. Its active
manifest referenced 13 NAP archives; every archive size and SHA-256 matched the
manifest before launch. Loose baseline data and the Hi02 test save were also
under `Data/NAP/`.

The client ran through Steam Linux Runtime 4 with X11 and explicit NVIDIA PRIME
offload. The log identifies SDL3, OpenGL 4.3, and an NVIDIA GeForce RTX 5060
Laptop GPU (driver 580.196.07). The full game data loaded, initialized all 53
systems, and entered Hi02. The local standalone server used
`--invulnerable=on`, preventing the test character from dying during the
capture. The first space-frame readback completed at 1280×720.

The capture and log are preserved under
`Data/NAP/QA/legacy-envmaps-rtx5060-20261023/hi02-full/` as
`hi02-invulnerable-off.png` and `run-invulnerable.log`. The screenshot SHA-256
is `b437ce8f696610cab96d73bc1468c016f57173119af44c33e915088e8ce93521`;
the log SHA-256 is
`c93fccdc63a4c44138bcbee2ffa64edfae8298063a976873e646e2e97760846c`.

This confirms full-game SDL3/OpenGL startup and a real Hi02 space render on the
RTX 5060 from the verified NAP snapshot. The screenshot shows active HUD,
ship, nebula, weapon/projectile effects, and the death screen is absent. It is
not a fixed-view A/B or a retail-quality comparison; the combat state changes
during startup, and renderer-option effect sizes and performance are not
measured here.
