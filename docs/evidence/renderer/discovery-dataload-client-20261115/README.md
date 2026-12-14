# Discovery-Datenbasis im Client (2026-11-15)

Beleg, dass der frisch gebaute LibreLancer-Client die importierte
FL-Discovery-4.85.3-Basis lädt, ein System betritt und rendert.

## Aufnahme

`hi02-discovery-client.png` — Ausschnitt des LibreLancer-Fensters aus einem
`--new-game --invulnerable=on`-Lauf. Sichtbar: Hi02-Nebel, Sonne, Planet,
Spielerschiff, HUD/Targets, Kampf-Laser und das Debug-Overlay (FPS ~180).

## Details

- **Client**: frischer Release-Build des Branch `renderer/sdl-gpu-hud-depth-fix`
  (Commit `4fc9887eb` + Vorgänger), Apphost
  `Client/src/lancer/bin/Release/net10.0/lancer`.
- **Datenbasis**: `Data/SDK` (Discovery 4.85.3, 132 Systeme) plus Assets aus
  `Data/NAP` (Material, Models, Surface, Script, Effects, Equipment, Mission,
  Sounds, System, UI, Video, World), case-gefaltet in ein Client-`data`-Staging
  hart verlinkt. Keine Quellen außerhalb `Data/`.
- **Display**: X `:0` mit `SDL_VIDEODRIVER=x11`, `GDK_BACKEND=x11`,
  `GTK_USE_PORTAL=0`, `WAYLAND_DISPLAY` entfernt.
- **Renderer**: OpenGL 4.6 (Core Profile) Mesa 25.2.8, Intel Iris Xe (RPL-P).
- **System**: Hi02 (Omicron Gamma, Discovery). Debug-Overlay zeigt
  FPS ≈ 179–180.
- **Log**: `client-run.log` (`UI: Interface loaded`, `Game: Entering system Hi02`).

## Befunde

- Der Client lädt die neue Basis vollständig und betritt ein Discovery-System.
- Nach den additiven Schema-Feldern (Commit `4fc9887eb`), dem Sph-Fix
  (`2e3904b35`) und dem Dateinamen-Resolver (`ad5a05d6f`) sinken die Warnungen
  im Client von 143 auf 5 (nur Perf-Hinweise und Datenduplikate), 0 Exceptions.
- Ohne `--invulnerable=on` stirbt der Spieler in Hi02 („You are dead") — erwartbar.
- `solar/suns/sun.sph` hat nur eine Seite (`M0`) und wird jetzt als
  Ein-Material-Kugel gerendert; die frühere „6 Seiten"-Warnung entfällt.
- Discovery benennt Pilot-/Fraktionsdateien ohne Unterstrich
  (`PilotsStory.ini`, `FactionProp.ini`); der Client lädt sie jetzt bevorzugt
  (Commit `ad5a05d6f`), statt die alte Retail-Kopie zu verwenden.
- **Robustheitsfix** (Commit `1b167b6c9`): nicht auflösbare Mission-NPCs
  (unbekanntes `ShipArch` oder Loadout aus Discovery-Daten) werden mit Warnung
  übersprungen statt mit `NullReferenceException` in `NPCManager.DoSpawn` zu
  crashen.

## Clean-Staging-Beleg (nur `Data/SDK` + `Data/NAP`)

`hi02-discovery-clean-stage.png` / `client-clean-run.log` stammen aus einem
Staging **ohne** die alte `output/dev/client/data`-Kopie — nur SDK + NAP.
Ergebnis: `Finished loading game data`, `Entering system Hi02`,
**0 Errors, 0 Crashes, 5 benigne Warnungen** (2 Datenduplikate, 3 Perf).

Dafür nötig (Commit `afff3a4a7`):

- `FreelancerIni` löst die in `librelancer.ini` gelisteten Retail-Pfade mit
  Unterstrich auf die Discovery-Namen ohne Unterstrich auf
  (`light_equip.ini` → `LightEquip.ini`, Verzeichnis-Unterstriche bleiben).
- Audio-Einträge mit `.wav` fallen auf das von Discovery gelieferte `.ogg` zurück.
- `AttachedSound.Play` stürzt bei fehlender Audiodatei nicht mehr ab.

## NAP-Paket-Beleg (aktiver Snapshot, keine losen Daten)

`hi02-nap-packages.png` / `client-nap-run.log`: Client läuft **ausschließlich aus
`.nap`-Paketen** über `packages/active.json` (kein `data/`-Verzeichnis).

- 12 Datenklassen mit `nexus-pack pack` gebaut und jede mit `nexus-pack verify`
  vollständig geprüft (Effects 788, Equipment 4, Material 413, Mission 217,
  Models 2938, Script 1568, Sounds 1852, Surface 54, System 9, UI 1272,
  Video 3, World 2984 Einträge; ~4,99 GB).
- Resource-DLLs aus `Data/NAP/Runtime` lose im App-Verzeichnis (müssen ladbar sein).
- Ergebnis: `Finished loading game data`, `UI: Interface loaded`,
  `Entering system Hi02`, **0 Errors, 0 Crashes, 5 benigne Warnungen**,
  FPS ≈ 180, Szene gerendert.

## Full-Stack-E2E (Client → Gateway → Coordinator → LLServer)

`e2e-full-stack-li09-base.png`, `e2e-full-stack-li09-space.png` (+ Logs):
ein echter Clientlauf gegen MySQL 8.4, Redis, Gateway, Coordinator und einen
LLServer mit den Clean-Discovery-Daten.

- Login über das Gateway (`Client: Login success`), Charakterauswahl gegen die
  echte Instanz (`opening id 4`, Snapshot `revision=7`).
- Basisaufenthalt (`music_losangeles`), Start ins All
  (`Client: Spawning in LI09`, `Entering system LI09`, `Spawning self`).
- Overlay im Spiel: `LANCER NEXUS | CONNECTED — INSTANCE li01,
  SERVER 127.0.0.2:25443, SYSTEM LI09, PING 0ms, FPS 177`.

Zwei dafür nötige Korrekturen:

- Die Instanz besitzt `SystemIds = ["li01","LI09"]` (der Discovery-Neustart liegt
  in LI09); sonst lehnt das Gateway die Charakterauswahl ab.
- Im `bin`-Ausgabeverzeichnis lag ein **alter NAP-Paket-Snapshot**
  (`packages/active.json`), der die losen Daten überstimmte (198 statt 465
  Basen, 53 statt 132 Systeme) und `LI09_07_Base` unauffindbar machte. Nach dem
  Entfernen lädt der Client `bases=465; systems=132` aus `Data/SDK`+`Data/NAP`.

## Reproduktion

Staging aus `Data/SDK` + `Data/NAP` in ein Client-`data` (case-gefaltet,
hart verlinkt), dann mit obiger Umgebung:

```
SDL_VIDEODRIVER=x11 GDK_BACKEND=x11 GTK_USE_PORTAL=0 DISPLAY=:0 \
  ./lancer <config mit freelancer_path=<staging>> --new-game --invulnerable=on
```

Aufnahme mit `import -window root <png>`.
## Assets in LI09 vollständig aufgelöst (2026-11-15, Teil 7)

Zwei Ursachen für die „fehlenden Texturen" waren keine Datenlücken, sondern
Auflösungsfehler:

1. **Text-IDs:** Die LI09-Namen liegen in `Discovery.dll`, nicht in den
   Retail-DLLs. `[Resources]` in `librelancer.ini` listet die DLL jetzt mit;
   `Strings: Not Found` fällt von 34 auf 0, HUD/Ziel/Kontaktliste zeigen
   „Battleship Gettysburg", System LI09, Entfernungen. Reproduzierbar über
   `Data/tools/make_librelancer_config.py --extra-resource Discovery.dll`.
2. **Materialien/Texturen:** Das Paket legt
   `solar/planets/<planet>/<planet>.mat` und
   `solar/planets/detailmaps/*.txm` flach unter `solar/planets/` ab. Der
   Client fragte die Retail-Struktur ab und meldete pro Sitzung 70 `.mat` und
   85 `.txm` als fehlend. `GameItemDb.DataPath` fällt jetzt auf die flache
   Variante zurück (`Client 90df060da`).

**Beleg** (`client-assets-resolved.log`, `li09-materials-resolved.png`):
`Entering system LI09`, `Spawning self`, **0 × „not found"** (vorher 172),
Debug-Overlay 376,8 MiB geladene Texturen. Töne: `Data/NAP/Sounds` enthielt
80 Waffen-/Effekt-Sounds nur als FLAC (kein Decoder im Client); `Data
f09fa3f` ergänzt `tools/transcode_audio_flac.py` und die WAV-Geschwister.
