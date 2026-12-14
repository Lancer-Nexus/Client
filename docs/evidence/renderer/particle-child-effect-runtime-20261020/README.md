# Partikel-Lebenseffekte: NAP-only-Lauf nach Patch 2479 (2026-10-20)

Der Client wurde in Release mit .NET 10 und SDL3-Offscreen gestartet. Vor dem
Start stimmten für alle 14 aktiven NAP-Archive Größe, SHA-256 und interne
Version mit `packages/active.json` überein. Die Archive stammen aus dem
`Data/NAP`-Test-Stage; im Anwendungsverzeichnis lag kein loses `DATA` oder
`data`. Das Manifest ist `asteroid-renderer-current-qa-20261020`, einschließlich
`asteroid-profile` v4.

Der Start lud Spieldaten und Oberfläche, spawnte den Spieler in Hi02 und
exportierte 300 Frameprofile. Es trat keine Renderer-Ausnahme auf. Die
Messung lief auf der NVIDIA Quadro K1100M mit Nouveau (Mesa OpenGL 4.3,
`NVE7`) bei 640×480. Normalmaps, Surface-PBR, HDR, diffuse IBL, dynamische
Beleuchtung, Partikeleffekte, Projektil-Beams, Soft Particles und kurzlebige
Effektlichter waren an; Bloom, SSAO und Schatten waren aus.

## Referenzlauf und Grenzen

Ein direkt davor gestartetes Release-Binary ohne Patch 2479 verwendete dasselbe
NAP-Manifest, dieselbe Renderoptions-Signatur und dieselbe Hi02-Auflösung. Beide
Läufe zeichneten 300 Frames auf. Die Szene war aber nicht kontrolliert: Der
Median der Projektil-Drawcalls betrug im Referenzlauf 260 und im neuen Lauf 649;
der Median aller transparenten Drawcalls betrug 409 gegenüber 796. Damit
unterscheiden sich NPC- und Projektilaktivität stark. Der Vergleich belegt
keinen FPS- oder CPU-Gewinn durch Patch 2479.

Die Frameprofile zeigen für den neuen Lauf p50 `update_ms` 1,348 ms und p50
`update_draw_ms` 109,820 ms. Die Quadro K1100M unter Nouveau ist eine schwache
Test-GPU; dieser Lauf ist keine Zielhardware- oder RTX-Leistungsbasis. Eine
feste Szene oder ein gezieltes Microbenchmark für Allokationen steht noch aus.

## Belege

- [NAP-Manifest](active.json)
- [Profil nach Patch 2479](frame-profile.csv)
- [Profil ohne Patch 2479](baseline-frame-profile.csv)
- [Laufzeitlog nach Patch 2479](runtime.log.txt)
- [Referenzlaufzeitlog](baseline-runtime.log.txt)
- [Lauf- und Binärprovenienz](provenance.json)
