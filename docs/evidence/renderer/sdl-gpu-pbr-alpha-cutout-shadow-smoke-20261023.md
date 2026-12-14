# SDL_GPU production PBR alpha-cutout shadow smoke (2026-10-23)

## Lauf und Herkunft

Der Smoke verwendet die produktiven PBR-Shadervarianten `SHADOWMAP` und `DEPTH_ONLY`, eine synthetische 4×4-RGBA-Alpha-Cutout-Textur und eine samplebare 16×16-D32-Shadow-Map. Er läuft über SDL_GPU/Vulkan im Steam Linux Runtime-Container.

Der Client wurde mit `./build.sh BuildEngine` erzeugt und ausschließlich aus `Data/NAP/QA/renderer-alpha-shadow-20261023/lancer-release-stage-current/` in die QA-Anwendung kopiert. Vor dem Start meldete `Nexus.Packaging.Cli verify-active` einen gültigen aktiven NAP-Snapshot. Die Texturfixture liegt im Client-Smoke-Code; sie greift nicht auf Daten außerhalb von `Data/NAP/` zu.

## Ergebnis

`--sdl-gpu-pbr-alpha-shadow-smoke` beendete sich mit Exitcode 0.

- SDL_GPU wählte den Vulkan-Treiber und lud die produktiven SPIR-V-PBR-Varianten.
- Der DEPTH_ONLY-Caster ließ transparente Fragmente aus und schrieb opake Fragmente in die D32-Map.
- Transparenter Texel: D32 `1,000`; PBR-Receiver RGB `(126, 99, 49)`.
- Opaker Texel: D32 `0,500`; PBR-Receiver RGB `(42, 31, 11)`.
- Der Smoke prüft, dass die opake Receiver-Probe deutlich dunkler als die transparente Probe ist.

Verifikation und vollständiger Lauf: `Data/NAP/QA/renderer-alpha-shadow-20261023/pbr-alpha-shadow-smoke-verification.txt` und `pbr-alpha-shadow-smoke.log`.

## Geltungsbereich

Dies bestätigt den produktiven Shader-, Uniform-Binding-, Alpha-Discard-, D32- und Shadow-Receiver-Pfad für die synthetische Probe. Es bestätigt nicht die sichtbare Cutout-Schattenwirkung an Retail-Geometrie oder in weiteren Spielszenerien; die kontrollierten Li01-Läufe bleiben dafür nicht entscheidend.

## Cascaded shadow uniform update

Patch 2541 changed the production shadow block from one 80-byte matrix/value
payload to a 160-byte block with near/far matrices, bias/texel/depth values,
and camera/split data. The original smoke fixture still supplied the old
80-byte layout. Patch 2543 updates it to the production two-tile atlas and
asserts the managed field offsets. The post-patch SDL_GPU/Vulkan run passed on 2026-10-24. It used the 16×32
D32 atlas and the 160-byte uniform block. The transparent probe read RGB
`(126,99,49)` at depth `1.000`; the opaque/shadowed probe read `(42,31,11)` at
depth `0.500`. The full run, manifest verification, and provenance record are
`Data/NAP/QA/renderer-alpha-shadow-20261023/pbr-alpha-shadow-smoke-2543.log`,
`pbr-alpha-shadow-smoke-2543-verification.txt`, and
`pbr-alpha-shadow-smoke-2543-run.txt`.
