# Windows x64 runtime probe under Wine (2026-10-23)

## Build and runtime

The Client source built a self-contained Windows x64 apphost and managed
payload:

```
dotnet restore src/lancer/lancer.csproj -r win-x64 -p:SelfContained=true
dotnet publish src/lancer/lancer.csproj -c Release -r win-x64 --no-restore -p:SelfContained=true -o /tmp/lancer-nexus-win-self-contained
```

Under Wine, `lancer.exe --help` printed the application usage. A full launch
initialized SDL3 and OpenGL 4.6, reported Mesa Intel Iris Xe (RPL-P), loaded the
NAP game data, logged `UI: Interface loaded`, and spawned in Hi02. The internal
OpenGL readback produced a valid 1280×720 RGB screenshot at
`Data/NAP/.runtime-test-stage/renderer-rtx5060-hi02-20261023/windows-runtime-run1/windows-hi02-internal.png`
(SHA-256 `5fadd2cb25f4c7733b82d11e067bb04501f8776d12bf586e6d14e5167b6cc29e`).
The matching application log is in `Data/NAP/.runtime-test-stage/renderer-rtx5060-hi02-20261023/windows-runtime-full.log`.

This confirms Windows apphost startup, UI initialization and an in-game scene
render under Wine. The host graphics stack is Linux Mesa; it is not a native
Windows GPU/driver result. The screenshot is a moving combat scene, so it does
not establish fixed-scene quality or a controlled A/B comparison.

## NAP provenance and verification

The isolated application and all 13 `.nap` archives are under
`Data/NAP/.runtime-test-stage/renderer-rtx5060-hi02-20261023/windows-runtime-run1/`.
The archives were copied from the NAP-derived renderer snapshot; provenance and
source roots are recorded in the parent stage's `provenance.json`. Before this
launch, `nexus-pack verify-active` passed against the Windows application root
and each archive passed `nexus-pack verify`. Verification output is retained in
`windows-active-verification.log`, `windows-archive-verification.log`, and the
SHA-256 inventory in `windows-runtime-evidence-sha256.txt`.

## Native Windows build status

`./build.sh --with-win64 BuildEngine` completed version generation, shader
dependencies and generated interfaces, then failed in `BuildNatives` because
`x86_64-w64-mingw32-gcc-posix` and `x86_64-w64-mingw32-g++-posix` are not
installed. Therefore the self-contained managed Windows publish and Wine
runtime pass, but the complete native MinGW engine build remains open.

The official `./build.sh Test` target passed 1,068 LibreLancer tests and
compiled all ten LancerEdit scripts. The Linux host result is not a native
Windows test run.
