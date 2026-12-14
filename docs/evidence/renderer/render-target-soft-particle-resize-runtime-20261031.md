# Soft-Particle-Depth-Target: Release-Resize-Smoke (2026-10-31)

Der NAP-only Retail-Datenstand wurde vor dem Start erneut vollständig geprüft:
8.371 Archiveinträge sowie das aktive Manifest `renderer-retail-20261031-v2`
mit Paketpfaden, Größen und Hashes. Das Archiv und die aktive Momentaufnahme
stammen aus dem zuvor ausschließlich unter `Data/NAP/` zusammengestellten
Eingabebaum. Die Testanwendung hatte kein loses `DATA`-/`data`-Verzeichnis.

Der Release-Client startete unter SDL2/OpenGL 4.5, Mesa 25.2.8 llvmpipe und
Xephyr mit `--render-soft-particles=on`. Nach dem Laden der Spieldaten und UI
wurde das Fenster tatsächlich auf 1024×640, 800×600 und wieder 1280×720
verändert. `xwininfo` bestätigte jede Fenstergröße; bei jeder Größe wurde ein
FP7-Szenenbild aufgenommen:

- [1024×640](../../../Data/NAP/QA/renderer-runtime-resize-20261031/frame-1024x640.png)
- [800×600](../../../Data/NAP/QA/renderer-runtime-resize-20261031/frame-800x600.png)
- [1280×720](../../../Data/NAP/QA/renderer-runtime-resize-20261031/frame-1280x720.png)

Der Loglauf erreicht `Finished loading game data`, `Interface loaded` und den
Aufruf von `missions\\m01a\\m01a_fp7_01.thn`. Es gibt keinen Rendererfehler,
keine Exception und keine Meldung über ein fehlendes Soft-Particle-Depth-Target.
Logs, Resize-Beobachtungen, Prüfsummen und Laufparameter liegen im
[QA-Verzeichnis](../../../Data/NAP/QA/renderer-runtime-resize-20261031/).

Das ist ein Full-Renderer-Resize-Smoke mit angeforderten Soft Particles. Er
misst nicht die konkrete Anzahl lebender Targets und beschränkt den verfügbaren
GPU-Speicher nicht. Der Lauf bestätigt Stabilität auf diesem Softwaretreiber,
aber weder Hardwareverhalten noch Retail-Bildparität oder Bildqualität.
Der konkrete Ordnungsfehler aus Patch 2736 ist zusätzlich im Quellpfad
behoben: ein nicht mehr passendes separates Depth-Target wird vor der
Neuallokation entfernt.
