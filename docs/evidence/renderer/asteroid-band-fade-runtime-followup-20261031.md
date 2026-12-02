# Asteroid-band fade runtime follow-up (2026-10-31)

The Retail fade curve is implemented in patch 2696. The focused fade test suite
passed 8/8, the Release Client project built with zero errors, and the shader
bundle compiled. This follow-up attempted visual acceptance with the current
Release client and a verified NAP-only application.

## NAP provenance and verification

The isolated QA application is retained at
`Data/NAP/QA/asteroid-band-fade-20261031/`. Its 13 base packages are hardlinked
from the Data/NAP renderer QA source; the asteroid profile archive and its
start-state inputs are also under Data/NAP. No Retail installation files or
loose game-data directories were used as package inputs. The copied active
manifest was extended with `asteroid-profile.nap` and passed
`nexus-pack verify-active`; the profile passed `nexus-pack verify` (three
entries, content version 4) before launch.

## Runtime result

The current Release client loaded all NAP game data, recognized Hi02, entered
space, and completed the deterministic 120-render-update capture. Both retained
images show the nearby orange sun and combat effects, not the target asteroid
band. The saved profile input decodes to Hi02 at `(-4690, 0, 16000)`, while the
capture diagnostic reports the ship at `(-27287, 0, -20000)`. The mismatch means
the captured scene is not a controlled asteroid-band comparison; its fade
appearance cannot be accepted from these images. Logs and captures are retained
in `Data/NAP/QA/asteroid-band-fade-20261031/` for investigation of the
standalone spawn/camera path.

## Build and test status

- `dotnet build src/lancer/lancer.csproj -c Release --no-restore`: passed, 0 errors (168 existing warnings).
- `AsteroidBandFadeTests`: passed, 8/8 with `EnableClusterIntegration=true`.
- `SystemRenderPassGraphTests`, `SystemRenderPassExecutionTests` and `SystemRenderSubpassExecutionTests`: passed, 13/13 with `EnableClusterIntegration=true`.
- `./build.sh LinuxDaily`: managed shader/interface generation passed; native CMake configuration stopped because pkg-config references the absent `/tmp/lancer-native-devpkgs/root/usr/include/harfbuzz` and `/tmp/lancer-native-devpkgs/root/usr/include` staging paths. The source audit and runtime capture did not modify native sources.

A fixed-camera image comparison against Retail is still required before declaring
visual parity.
