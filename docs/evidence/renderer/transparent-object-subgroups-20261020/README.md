# Transparente Objekt-Drawcalls nach Renderer (2026-10-20)

Der Release-Client `19edc4a-git (20261019)` lief unter SDL3-Offscreen mit
`--new-game --invulnerable=on --render-profile-capture=on`. Er lud die
Spieldaten und UI und spawnt in Hi02. Vor dem Start wurden alle 14 Archive des
NAP-Manifests auf Größe, SHA-256 und interne Inhaltsversion geprüft;
`asteroid-profile` war Version 4. Das Anwendungsverzeichnis enthielt kein loses
`DATA` oder `data`.

Die CSV enthält 300 Frames bei 640×480 unter Mesa OpenGL 4.3 (`NVE7`). In jedem
Frame stimmen die transparenten Gesamt-Drawcalls mit der Summe ihrer Gruppen
überein. Die drei Objekt-Untergruppen summieren sich ebenfalls in allen Frames
zum Objekt-Gesamtwert; die Typen der Zusatzrenderer summieren sich in allen
Frames zum Zusatzrenderer-Gesamtwert.

| Gruppe | p50 | p95 | p99 | Frames mit Drawcalls |
|---|---:|---:|---:|---:|
| Transparent gesamt | 698,5 | 1100 | 1169 | 300 |
| Objekte gesamt | 609,5 | 1019 | 1088 | 300 |
| └ Modelle (`ModelRenderer`) | 8 | 12 | 26 | 300 |
| └ Zusatzrenderer | 597,5 | 1009 | 1078 | 300 |
|   ├ Charaktere | 0 | 0 | 0 | 0 |
|   ├ Projektile und ihre Effekt-Draws | 532,5 | 968 | 1032 | 296 |
|   ├ eigenständige Partikeleffekt-Renderer | 50 | 128 | 153 | 297 |
|   ├ Sonnen | 2 | 2 | 2 | 300 |
|   ├ Light-Equipment | 0 | 0 | 0 | 0 |
|   ├ Traktorstrahlen | 0 | 0 | 0 | 0 |
|   └ Gate-Tunnel | 0 | 0 | 0 | 0 |
| Gebündelte Beams | 1 | 1 | 1 | 286 |
| Asteroiden | 20 | 20 | 20 | 300 |
| Nebel | 53 | 53 | 53 | 300 |
| Effekte außerhalb der ObjectRenderer-Liste | 0 | 0 | 0 | 0 |
| Billboards | 2 | 8 | 11 | 238 |
| Sonstige / nicht direkt zugeordnet | 2 | 12 | 13 | 238 |

Die auffällige Drawcall-Last liegt im `ProjectileRenderer`-Pfad: dessen
`Draw()` ruft für aktive Projektile `ParticleEffectInstance.Draw()` auf. Die
separate `BeamsBuffer.End()`-Geometrie ist in der kleinen Beam-Gruppe gezählt.
Das grenzt die nächste Optimierungsprüfung auf Projektil-Partikeleffekte ein;
es beweist für sich allein noch keinen GPU-Zeitanteil oder eine Bildqualitäts-
Verbesserung. Die Renderoptionen waren im Profil-JSON festgehalten.

`NVE7` ist auf diesem Host die NVIDIA Quadro K1100M mit Nouveau. Die Messung dient der
Renderer-Arbeitszuordnung und ist keine FPS- oder RTX-Leistungsbasis.

## Dateien

- [300-Frame-Profil](frame-profile.csv)
- [Aktives NAP-Manifest](active.json)
- [Laufzeitlog](runtime.log.txt)
