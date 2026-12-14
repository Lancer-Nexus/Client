# Renderprofil mit Simulations-Overload-Zähler (2026-10-19)

## Lauf

Der Release-Client `19edc4a-git (20261019)` startete mit
`--new-game --invulnerable=on --render-profile-capture=on`. Das Renderprofil
war vollständig aktiviert, `debug=false`, VSync aus, 1280×720. Der Lauf lud
Spieldaten und Interface, betrat Hi02 und exportierte 300 Profilframes. Die
Invulnerabilitätsoption wurde für den lokalen Einzelspieler-Lauf angenommen und
verhinderte, dass Spielerschaden den Lauf vorzeitig beendete. Renderoptionen und
asynchrone GPU-Passproben stehen in jeder CSV-Zeile.

`--invulnerable=on` ist eine lokale Testhilfe für den eingebetteten
Einzelspieler-Server. Sie eignet sich für Renderer-Aufnahmen mit `--new-game`
oder `--load-save`, wenn Spielerschaden den Szenenlauf sonst vorzeitig beenden
kann. Im Gateway-/Clusterbetrieb ist der Schalter nicht verfügbar.

Vor dem Start wurden alle 14 aktiven NAP-Archive mit `nexus-pack verify`
geprüft und Größe sowie SHA-256 gegen das Manifest verglichen. Das Manifest
ist identisch mit dem zuvor dokumentierten und aus `Data/NAP/` gepackten
[Hi02-NAP-Satz](../asteroid-field-intel-profile-20261019/nap-active.json).
Das isolierte Laufzeitverzeichnis enthielt kein loses `DATA` oder `data`.

## Ergebnis

Die CSV enthält jetzt `dropped_simulation_ticks_total` in jeder Zeile. In
Aufnahme 0 bis 299 stieg der kumulative Zähler von 0 auf 472; der Anstieg ist
monoton. Die Datei enthält genau 300 Datenzeilen. Das Lauf-Log meldet unter
anderem einen einzelnen Rückstand von 82 Takten beim Szenenstart.

Dieser Lauf bestätigt die Erfassung und Zuordnung des Overload-Zählers zu den
Renderframes. Wegen der 472 verworfenen Takte ist die Aufnahme keine stabile
FPS-Baseline und erlaubt keinen isolierten Leistungsvergleich. Der Client wurde
nach dem CSV-Export absichtlich beendet; der dabei beobachtete Exitcode 143 ist
die Beendigung per SIGTERM, kein Rendererabsturz.

## Dateien

- `frame-profile.csv`: 300 Frames, Optionssnapshot, GPU-Passzeiten und
  Simulationszähler.
- `runtime.log.txt`: vollständiger Lauf-Log.
- `active-manifest.json`: beim Start verwendetes 14er-NAP-Manifest.
