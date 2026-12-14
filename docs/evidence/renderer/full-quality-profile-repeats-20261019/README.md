# Hi02 Vollumfang-Rendererprofile auf Intel HD 4600 (2026-10-19)

## Aufbau

Zwei NAP-only-Release-Läufe verwendeten denselben Startspielstand, das
14er-Aktivmanifest und denselben vollständigen Renderoptions-Snapshot. Beide
starteten mit `--new-game --invulnerable=on --render-profile-capture=on` und
den Renderoptionen aus dem CSV-Snapshot. Die zusätzliche Unverwundbarkeit gilt
nur für den lokalen Spieler des eingebetteten Einzelspieler-Servers.

Der Client meldete `19edc4a-git (20261019)`, OpenGL 4.6/Mesa 23.2.1 und Intel
HD Graphics 4600 bei 1280×720, ohne VSync. Beide Läufe erreichten vollständig
geladene Spieldaten und UI, betraten Hi02 und speicherten 300 Frames. Die
Rendereroptionen stimmen in beiden CSV-Dateien überein. Das Aktivmanifest
entspricht dem Manifest im vorherigen
[Hi02-Asteroidenfeldprofil](../asteroid-field-intel-profile-20261019/README.md).
Alle 14 Archivgrößen und SHA-256-Werte passten vor dem Start; das QA-NAP aus
`Data/NAP/.runtime-test-stage/asteroid-profile-20261019/` bestand
`nexus-pack verify`. Das App-Verzeichnis hatte kein loses `DATA`/`data`.

## Messwerte

| Kennzahl | vorheriges Profil, 03bfd87 | 19edc4a Lauf 1 | 19edc4a Lauf 2 |
|---|---:|---:|---:|
| CPU Update + Draw p50 | 21,252 ms | 14,375 ms | 10,091 ms |
| CPU Update + Draw p95 | 56,279 ms | 26,317 ms | 19,049 ms |
| Frameintervall p50 | 27,055 ms | 15,890 ms | 17,995 ms |
| Frameintervall p95 | 63,251 ms | 63,971 ms | 39,036 ms |
| FPS p50 | 37,04 | 62,94 | 55,57 |
| Transparenzpass, Mittel | 22,067 ms | 16,484 ms | 14,486 ms |

Die GPU-Timerwerte sind asynchron; Passzeiten werden nicht summiert. Beide
neuen Logs melden beim Eintritt in die Szene erheblichen Simulationsrückstand:
86 beziehungsweise 147 verworfene Takte. Die Szene simuliert weiter, die
Kamera ist nicht festgehalten, und die Profile unterscheiden sich deshalb in
NPC-/Effektzustand und Bildinhalt. Der niedrigere Median ist kein isolierter
Nachweis für den LOD-Cache oder eine andere einzelne Renderänderung. Auch die
beiden neuen Läufe streuen sichtbar; diese Messreihe ist keine stabile
FPS-Baseline.

## Dateien

- `frame-profile-run-1.csv` und `frame-profile-run-2.csv`: je 300 Frames mit
  identischem Optionssnapshot.
- `runtime-run-1.log.txt` und `runtime-run-2.log.txt`: Lade-, Szenen- und
  Profilnachweise sowie Overload-Meldungen.
- `active-manifest.json`: die beim Start verwendete NAP-Montage.
- `full-quality-frame.png`: ein Bild aus Lauf 1; keine fixierte
  Vorher/Nachher-Kamera.

Für einen Leistungsnachweis bleiben feste Kamera und Simulationszeit,
mehrfach wiederholte Läufe, eine getrennte Vorher/Nachher-Buildpaarung sowie
weitere GPU-/Treiberprofile erforderlich.
