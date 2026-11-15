# Hi02 GPU-Pass-Analyse (2026-10-20)

Ausgewertet wurde der vorhandene 300-Frame-Release-Lauf aus
[`asteroid-culling-runtime-20261020`](README.md). Die CSV enthält 299 gültige
GPU-Timer-Samples. Renderer: OpenGL 4.3, Mesa 23.2.1 auf der NVIDIA Quadro K1100M (GK107GLM)
mit Nouveau; die Mesa-Kennung lautet `NVE7`. Auflösung: 640×480, alle
protokollierten Renderoptionen aktiv. Adapterzuordnung: [`GPU-Zuordnung`](../gpu-adapter-identification-20261020/README.md).

| Messwert | Median | p95 |
|---|---:|---:|
| Update | 1,30 ms | 3,25 ms |
| Draw + EndFrame (CPU-Wandzeit) | 130,71 ms | 139,49 ms |
| Frameintervall | 132,30 ms | 141,28 ms |
| GPU Opaque | 50,45 ms | 55,19 ms |
| GPU Transparent | 22,01 ms | 27,81 ms |
| GPU Schattenkarte | 4,50 ms | 5,60 ms |
| GPU Tiefenpass | 4,57 ms | 6,20 ms |
| GPU SSAO-Tiefe | 4,80 ms | 6,65 ms |

Der Lauf weist den größten gemessenen GPU-Aufwand den Opaque- und
Transparent-Pässen zu. Pro Frame wurden median 843 transparente Material-
Commands und 748 VertexBuffer-Drawcalls aufgezeichnet. Das grenzt die nächste
Profiler-Arbeit auf die Objekt-/Materialgruppen dieser Pässe ein; es beweist
noch keine Ursache innerhalb eines einzelnen Shaders oder Materials.

Das ist ein einzelner Diagnoselauf mit nicht identifizierter GPU, kleiner
Auflösung und aktiver Profilerfassung. Er ist weder eine Vorher/Nachher-Messung
noch eine Release- oder RTX-5060-Baseline. Als nächstes müssen feste Szenen die
Opaque- und Transparent-Arbeit nach Mesh-/Materialklasse aufschlüsseln und auf
der Zielhardware wiederholt werden.
