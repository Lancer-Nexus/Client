# Renderer-Drawcall-Gruppen in Frameprofilen (2026-10-20)

Patch 2475 ergänzt vier CSV-Spalten für VertexBuffer-Draws aus opaken
Systemobjekten, Asteroidenfeldern und Nebeln sowie aus dem transparenten Pass.
Die Zähler werden nur bei aktivem GPU-Timing erfasst. `VertexBuffer.TotalDrawcalls`
zählt jetzt auch Base-Vertex- und Immediate-Element-Aufrufe; direkte Backend-
Draw-Aufrufe außerhalb von `VertexBuffer` bleiben ungezählt.

## Laufzeitprofil

Der Release-Client erreichte Hi02 mit `--new-game --invulnerable=on` und
exportierte 300 Frames bei 640×480. `asteroid-profile` v4 stellte den
Hi02-Startspielstand bereit. Alle 14 NAP-Archive stimmten vor dem Start in
Größe, SHA-256 und interner Version mit `active.json` überein; der App-Ordner
enthielt kein loses `DATA`/`data`. Die Laufzeit meldete OpenGL 4.3 / Mesa
23.2.1 und Rendererkennung `NVE7`; diese entspricht hier der Quadro K1100M
mit Nouveau. Der SDL3-Offscreen-Pfad verwendet dieses Gerät, während der
Standard-X-Desktop die Intel HD 4600 nutzt. Details: [GPU-Zuordnung](gpu-adapter-identification-20261020/README.md).

| Zähler pro Frame | p50 | p95 | p99 |
| --- | ---: | ---: | ---: |
| VertexBuffer gesamt | 966,5 | 1.165 | 1.329 |
| Opake Systemobjekte | 36 | 139 | 356 |
| Asteroidenfeld | 3 | 3 | 3 |
| Nebel | 0 | 0 | 0 |
| Transparenter Pass | 747,5 | 919 | 1.079 |

Der Asteroidenzähler war in 258 von 300 Frames größer null. Der Nebelzähler
blieb null, da dieser Lauf kein Nebelfeld enthielt. Die Zähler lokalisieren
Drawcall-Mengen, keine gruppenspezifische GPU-Zeit. Die große Differenz
zwischen transparenten Drawcalls und den anderen Gruppen lenkt die nächste
Optimierungsprüfung auf transparente Szenen; sie beweist für sich allein keine
Ursache oder einen Optimierungsgewinn.

Im selben Lauf lagen CPU Update+Draw bei p50 100,216 ms und p95 112,130 ms.
Die asynchronen GPU-Proben lagen bei p50 39,905 ms für opak und 15,385 ms für
transparent; die Altersangaben der GPU-Proben stehen in der CSV. Der Lauf
verwarf kumulativ 2.157 Simulationstakte. Das ist kein Hardware-Benchmark:
Rendererkennung `NVE7` bezeichnet auf diesem Host die Quadro K1100M mit
Nouveau; die Auflösung beträgt 640×480 und der Lauf nutzte SDL3-Offscreen.
Eine feste Kamera sowie wiederholte Vorher-/Nachherläufe auf der Ziel-GPU
bleiben offen.

## Belege

- [300-Frame-Profil](pass-drawcall-breakdown-20261020/frame-profile.csv)
- [Aktives NAP-Manifest](pass-drawcall-breakdown-20261020/active.json)
- [Laufzeitlog](pass-drawcall-breakdown-20261020/runtime.log.txt)
