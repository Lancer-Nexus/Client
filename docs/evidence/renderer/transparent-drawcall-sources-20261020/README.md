# Transparente Drawcalls nach Quelle (2026-10-20)

Der Release-Client `19edc4a-git (20261019)` startete unter SDL3-Offscreen mit
`--new-game --invulnerable=on --render-profile-capture=on`. Er lud die
Spieldaten, initialisierte die UI und spawnt im Hi02-System. Der Start verwendete
den aktiven 14er-NAP-Snapshot `asteroid-renderer-current-qa-20261020`; alle
Paketgrößen, SHA-256-Werte und internen Inhaltsversionen wurden vor dem Start
geprüft. `asteroid-profile` war in Manifest und Archiv Version 4. Im
Anwendungsverzeichnis lag kein loses `DATA` oder `data`.

Das Profil enthält 300 Frames bei 640×480 und Mesa OpenGL 4.3 (`NVE7`). Die
Gruppenzähler summieren sich in allen 300 Frames exakt zu
`transparent_draw_calls`.

| Drawcall-Gruppe | p50 | p95 | p99 | Frames mit Drawcalls |
|---|---:|---:|---:|---:|
| Transparent gesamt | 794 | 1064 | 1119 | 300 |
| Szenenobjekte und Beams | 696 | 990 | 1039 | 300 |
| Asteroiden | 22 | 22 | 22 | 300 |
| Nebel | 52 | 53 | 53 | 300 |
| Effekte | 0 | 0 | 0 | 0 |
| Billboards | 9 | 18 | 20 | 258 |
| Sonstige / nicht direkt zugeordnet | 9 | 25 | 27 | 258 |

`other` enthält Commands ohne Gruppenmarkierung sowie Drawcalls, die innerhalb
des transparenten Passes außerhalb des gemessenen Material-Commands abgesetzt
werden. Die Nullwerte der Effektgruppe zeigen nur, dass in diesem Profilfenster
keine so markierten Effekt-Drawcalls ausgeführt wurden.

`NVE7` bezeichnet auf diesem Host die Quadro K1100M mit Nouveau. Der Lauf
dient der Zuordnung von Renderer-Arbeit und ist keine FPS- oder
RTX-Leistungsbasis. Eine isolierte Zuordnung der Objekte innerhalb der großen
Objektgruppe sowie der `other`-Restgruppe ist weiterhin offen.

## Dateien

- [300-Frame-Profil](frame-profile.csv)
- [Aktives NAP-Manifest](active.json)
- [Laufzeitlog](runtime.log.txt)
