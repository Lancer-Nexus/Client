# Atka atmosphere capture repeatability — 2026-10-25

## Setup

Captures used NAP-only QA applications under
`Data/NAP/QA/atmosphere-current-20261025/application` and
`Data/NAP/QA/atmosphere-frozen-20261025/application`. The active manifest was
verified before each launch; its SHA-256 is
`3ab8e3b80092665679e8838e56c78c7113894ee4cddc11d77db1244fa1788d61`, matching
the 2026-10-24 baseline. Repeated near captures use `atka-near.fl` and
1280x720. Runtime logs record standalone pause and screenshot readback.

## Results

Atka far and approach screenshots remain close to the 2026-10-24 captures
(MAE 0.65 and 1.40 RGB levels). Earlier near pairs were inconsistent: the
first paused-render-clock pair produced MAE 15.65, RMSE 21.41, and 920,509
pixels differing by more than 2 RGB levels; another pair produced MAE 30.20,
RMSE 35.55, and 921,013 such pixels.

Forcing render time to zero yielded MAE 46.14 and RMSE 48.01. Resetting the
chase camera to ship orientation yielded MAE 92.84 and RMSE 95.34 and visibly
changed framing. Increasing the capture delay from 120 to 300 loaded frames
also failed to stabilize those earlier runs. These experiments were reverted;
the capture delay remains 120 loaded frames.

After adding capture-time scene diagnostics, `near-11.png` and `near-12.png`
produced RGB MAE 0.224, RMSE 3.211, and 10,917 pixels whose maximum channel
difference exceeded 2. Ship pose, camera pose, Atka transform, and Atka spin
state matched. Nearby object lists differed: the world contained 38 versus 46
objects, with different `spacepop_*` instances and missiles. This pair is
visually stable overall; transient or population objects may explain the
remaining pixels, but that cause is unconfirmed. Per-run logs and manifest
verification files record each state.

The PNGs, save, per-run manifest verification, runtime logs, and assembly
hashes are retained in
`Data/NAP/QA/atmosphere-frozen-20261025/`. Earlier build captures are in
`Data/NAP/QA/atmosphere-current-20261025/`; comparison images and save are in
`Data/NAP/QA/atmosphere-parity-20261024/`.

## Render-time behavior and remaining uncertainty

The NAP system file `Data/NAP/World/universe/systems/iw02/Iw02.ini` defines
`Iw02_planet_Atka` with `spin = 0, 0.01, 0`. `GameWorld` copies this value to
`ModelRenderer.Spin`. `ModelRenderer.Update` advances its spin using render
elapsed time. `SpaceGameplay.Draw` calls `world.RenderUpdate(delta)` while the
simulation is paused, so the old screenshot path continued rotating Atka and
advancing other render effects.

The capture path now freezes `Game.TotalTime` when the standalone space scene
loads and passes zero elapsed time to `world.RenderUpdate`. This stops further
planet spin, material/light time curves, nebula motion, and transient render
effects during the capture delay. Earlier near captures had unexplained large
differences; the latest pair is substantially more repeatable, while nearby
dynamic objects still vary. These captures alone cannot establish
atmosphere-shader parity or a renderer regression.

## Next useful comparison

Keep the paused render-time freeze scoped to capture runs. Next, isolate or
hold the nearby dynamic population stable, then compare Retail and Client
atmosphere behavior at matched approach distances and camera poses. The current
renderer shows a blue-violet atmospheric rim during approach; the exact Retail
Fade behavior remains unresolved in
[`atmosphere-fade-retail-20261017.md`](atmosphere-fade-retail-20261017.md).
