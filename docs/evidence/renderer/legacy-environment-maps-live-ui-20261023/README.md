# Legacy environment maps live option on SDL3 / RTX 5060 (2026-10-23)

The Release Client was built after patches 2524–2526. Its NAP-only application
root is `Data/NAP/QA/legacy-envmaps-rtx5060-20261023/sdl3-option-final-full/`.
`nexus-pack verify-active` passed for the active 13-package snapshot before
launch. The UI and runtime data were sourced from the Client build and
`Data/NAP/`; the test save input was `Data/NAP/RuntimePackage/EXE/newplayer.fl`.

The client ran with SDL3, OpenGL 4.3, NVIDIA 580.196.07 and an RTX 5060 Laptop
GPU. It was launched with `--invulnerable=on` and
`--render-legacy-environment-maps=off`. After the intro and tutorial dialog, F1
opened the pause menu and Options opened the Performance panel. The new checkbox
was visibly separate from the SSAO radius control in the generated Release UI.
Clicking it applied the setting live and saved
`render_legacy_environment_maps = true` in
`Data/NAP/QA/legacy-envmaps-rtx5060-20261023/option-final/config/librelancer.ini`.
In an earlier UI session the same checkbox was also switched back to `false`.

The final UI capture is
[`final-options-live.png`](../../../../Data/NAP/QA/legacy-envmaps-rtx5060-20261023/option-final/final-options-live.png),
SHA-256 `23238d32fea096dad7edbc16621151ec2c472d02b8a20766f602b310454c094e`.
The runtime log is under the same NAP QA directory; its SHA-256 is
`df67794cc38dfbe12c6243afa9bbbbcd04dad1ca0251e1433dd4021c2e6f6cdd`.

This confirms the live UI-to-settings path and the corrected control layout. It
does not establish the visual contribution of legacy environment maps: the
room scene moved between the on/off captures, so a fixed-camera renderer A/B is
still required. Full-game space capture and renderer quality gates remain open.

## Paused room capture check

After the intro, the client was paused with F1 and the checkbox was toggled
inside the Performance panel without resuming the simulation. Captures were made
in the order off, on, on repeat, off repeat. The screenshot hashes are:

- Off: `fixed-room-legacy-off-1.png`, SHA-256
  `64cc679fe7b9e12b6fa966f5ace4716c2fa5a4f7bf4747422ba9a33f6d6e2625`.
- On: `fixed-room-legacy-on.png`, SHA-256
  `654323edb3d9dd0cef23c8cdbc0a7b898dd34b4597b3e4aa7b3779cb5238af7e`.
- On repeat: `fixed-room-legacy-on-repeat.png`, SHA-256
  `527b0f40d09198f33de88ea2e9d118ceb8dee33c08b7d41b47ba0837c9252419`.
- Off repeat: `fixed-room-legacy-off-2.png`, SHA-256
  `3f28225f501f65cc3663c3bbff1755c6eba2b8f95c7278f5c2a40fb527ba9fb7`.

The app-window captures are in
`Data/NAP/QA/legacy-envmaps-rtx5060-20261023/option-final/`. In the 205×720
left scene strip outside the options panel, off-to-on changed 0.00745% of
pixels by more than two channel values (RGB RMSE 0.28284). Two off captures
changed 0.01287% (RMSE 0.09258); two on captures changed 0.00271% (RMSE
0.02902). The scene contains no isolated PBR ship with a known environment-map
material, so this is not a feature acceptance scene and does not establish a
visible renderer effect. A fixed-view PBR-ship A/B remains open.
