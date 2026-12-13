# LibreLancer-Codeberg-Upstream: Übernahmestand 13.12.2026

**Prüfdatum:** 13.12.2026  
**Upstream:** `https://codeberg.org/Librelancer/Librelancer.git`, Branch `main`  
**Geprüfter Upstream-Commit:** `ee2892411` (05.12.2026)  
**Client-Basis für die Portierung:** `2427ff5ae` (`upstream/codeberg-2026-12-13`)  
**Gemeinsamer Vorfahr:** `a34226c75`  
**Vorheriger Prüfstand:** [upstream-sync-status-2026-10-15.md](upstream-sync-status-2026-10-15.md), Upstream `1dc5b39b`

## Status

Seit dem letzten Prüfstand sind 82 Upstream-Commits auf Codeberg `main` hinzugekommen
(`1dc5b39b..ee2892411`). Davon wurden 24 in den Client-Overlay übernommen, 14 sind lokal
bereits abgedeckt oder bewusst anders gelöst, die übrigen 44 gehören zum
Graphics-Refactor (#493), zu Submodul-Pins, zur Upstream-CI oder zu Editor-Umbauten,
die ohne den neuen Renderer-Unterbau nicht tragfähig sind. Kein Merge, Rebase
oder Cherry-pick; der Arbeitsbaum und die Fork-Basis bleiben unverändert.

Der Codeberg-Stand wurde über den zusätzlichen Remote `codeberg`
(`refs/remotes/codeberg/main`) eingelesen. `origin` bleibt `Lancer-Nexus/Client`,
`upstream` bleibt LibreLancer bei GitHub.

## Zusätzlich behoben: Overlay-Drift

Die Rekonstruktionsprüfung schlug vor der Portierung für 14 Client-Dateien und die
Protocol-`README.md` fehl: dort stand der Arbeitsbaum bereits auf einem neueren Stand
(Discovery-Sprach-/Audio-Fixes, Asset-Pfad-Fallback, Protocol-Dokumentation), der in
der Patch-Serie fehlte. `2963` und `2964` gleichen diese Drift aus; erst danach ist die
Serie wieder vollständig reproduzierbar. `patches/base-protocol-commit` pinnt dafür den
Protocol-Untermodul-Stand, auf dem die Protocol-Patches 2616/2618/2622/2643/2662
aufsetzen (`b97bf72`); ohne diesen Pin war die Protocol-Rekonstruktion nicht prüfbar.

## Übernommene Commits

| Upstream | Änderung | Umsetzung |
| --- | --- | --- |
| `ee2892411` | Thn-Pfad: korrekte Quaternion-Multiplikationsreihenfolge | `2965` |
| `0d91d1c0e` | MotionPath: uniformes Catmull-Rom und Squad-Quaternionen | `2965` |
| `28a200e44` | `Cutscene.Running` wurde immer `true` | `2965` (lokale `_Update`-Struktur) |
| `055e7d201` | Absturz bei fehlerhafter `PCurve` | `2965` |
| `37d2fdcbb` | Mathematik der Offline-Schildregeneration | `2965` |
| `64b607ad0` | PowerCore berücksichtigt Schildenergieabzug | `2965` |
| `648ea31b8` | `constants.ini` mit Defaults parsen | `2965` |
| `d6a5ee391` | Engine nutzt `CRUISE_ACCEL_TIME`/`CRUISING_SPEED` | `2965` |
| `3d87c9ce9` | Cockpits laden (Schema, `GameItemDb`, `ShipCockpit`) | `2965` (GameItemDb-Konflikt manuell) |
| `0aca62782` | `ShipCockpit.TurretCamera` | `2965` |
| `14a8c1105` | `Act_RandomPop` | `2965` |
| `e1745ee6f` | Audio-Double-Free durch `SoundData`-Refcounting | `2965` (SDL3-Pfad angepasst) |
| `12a9843ac` | `/version`-Kommando | `2965` (lokale Kanalstruktur) |
| `be34ddced` | `AppHandler` nutzt `Exception.ToString()` | `2965` |
| `5634d7ee4` | `InterfaceColor.GetColor()` Mikro-Optimierung | `2965` |
| `a4f54d779` | `GameWorld.GetSelection` erlaubt `null` als `self` | `2965` (Signatur manuell) |
| `ffc320086` | MaterialAnim mit Segmenten/Dauer (Kyushu-Flackern) | `2965` (Datei ersetzt) |
| `0fc488f06` | Mission-Editor-Typ-Icons inkl. `RtcLookup`/`ThornLookup` | `2965` |
| `3790486e8` | `RtcLookup` parst nicht mehr die ganze INI | `2965` |
| `900eea52a` | Blender-Pfadprüfung im Editor | `2965` |
| `0d79d659a` | Blender-Addon: Hardpoint-Property-Speicherung | `2965` |
| `212bc4433` | `axis_rotation` an Rev-Hardpoints | `2965` |
| `b7cd1491a` | ContentEdit erzeugt XML-Dokumentation | `2965` |
| `55b44b73c` | LLShaderCompiler begrenzt parallele DXC-Instanzen | `2965` |

## Lokal bereits abgedeckt oder bewusst anders gelöst

- `64aa6b4e4` (Explosions-Lifetime als Range): lokal als `[Entry("lifetime", MinMax = true)]`.
- `91d140e5c` (Blender-Export-Flags): `export_apply`/`export_merge_animation` sind lokal vorhanden.
- `ab172bcff` und `4a43fd3bc` (Selection-Distanz, Selector v2): lokal in `GameWorld.GetSelection`
  mit `SelectionMaxDistance`, Tradelane-Auswahl und eigenem Raycast-Pfad umgesetzt;
  nur die nullable-`self`-Signatur (`a4f54d779`) wurde übernommen.
- `7d68e8a2c` (Live-VSync-Umschaltung): lokal existiert bereits eine VSync-Option
  („gilt nach Neustart“); keine per-Frame-Umschaltung übernommen.
- `95c9aaff0` (S3TC-Dekompression): betrifft die neue Texture-API; der lokale
  Texture-Pfad hat eine andere Struktur (RTGTC-Fallback-Patch 2950).
- `d6e612881` (`IGameplayEventHandler`): lokal ist die Handler-Verkettung mit eigener
  Re-Entrancy-Absicherung gelöst; ein Umbau würde Lua-/UI-Pfade ohne Funktionsgewinn ändern.
- `1e2b5eceb`/`b6ff13e56` (arm64-CI und vortkompilierter arm64-DXC): Upstream-Infrastruktur
  mit eigenen Secrets und Upload-Zielen, für den Fork nicht nutzbar.
- `0e80cc5fa` (Doppelklick lädt Spielstand), `30bed20d0` (ThornTab entfernen),
  `a9e5d2682` (Gradient-Hintergrund), `4a43fd3bc` (Selector v2), `0fc488f06`-Umfeld:
  tiefe Eingriffe in das lokal stark veränderte `uixml`/Editor-Layout; offen.
- `b09ce1caf`/`b64aecd75` (Cockpit-Kameras im Model-Import/Export): setzen ein lokales
  `ModelEditor/ImportModelTab.cs` voraus, das der Fork nicht besitzt; offen.
- `a87612aec` (ModelEditor-3db-Speicherfehler): betrifft `ModelEditorTab.Animations.cs`,
  das es in der lokalen Editor-Struktur nicht gibt.
- `7a7abdcbd`, `10bbdbf77`, `77ac84973`, `31881a687` (Submodul-Pins SimpleMesh,
  wattlescript, blurgtext): würden die im Overlay gepinnten nativen Baselines verschieben.
- `80632b5d3` (Model-Editor-Undo-Refactor, bereits 15.10. offen): weiterhin offen.

## Nicht übernommen: Graphics-Refactor + SDL_GPU-Backend (#493)

`00c5d92c3` bis `323312db1` (Graphics-Abstraktion, `IInstanceBuffer`, Storage-Buffer-Lighting,
`SDLGPU`-Backend, MSAA, Pipeline-Cache, Shader-Compiler-Änderungen, Nebel-Rewrite
`bed6a5ede`, Partikel-Instancing `b05b089e1`, `e31cfbf66`) baut auf einer neuen
Renderer-Abstraktion auf. Der Fork hat dafür eine eigene, bereits laufende Umsetzung
(`Backends/SDL3` als `SDL3Gpu*`, eigene Storage-Buffer-Nutzung in `CommandBuffer`,
`DfmSkinning`, `ParticleMaterial`; Patches 2890–2960). Eine Übernahme würde den
kompletten Renderer-Overlay ersetzen; das ist ein eigenes Vorhaben und wurde hier
bewusst nicht begonnen.

## Login-/Netzwerkbegrenzungen (weiterhin offen)

`7c20faf24`, `a91466c93`, `0b3496a70`, `488b21966`, `fa3cc93bd`, `4bf6765b6` liegen an der
Gateway-eigenen Identitätsgrenze (Login-Handshake, Konto-/Charakterlimits, abgeleitete GUIDs).
Vor einer Übernahme muss die Schutzwirkung gegen Gateway-Authentifizierung, Charakteranlage
und GameServer-Handshake abgeglichen werden; unverändert offen wie im Bericht vom 15.10.

## Prüfergebnis

- Overlay-Rekonstruktion: **1688 Dateien** gegen eine saubere Patch-Rekonstruktion verifiziert
  (`python3 scripts/verify-lancer-nexus-overlay.py`).
- Solution-Build `LibreLancer.sln` Debug mit .NET 10: **0 Fehler** (727 Warnungen, davon
  überwiegend bestehende Nullable-/xUnit-Hinweise).
- Testfilter Thn/Shield/Power/Explosion/Constant/Cockpit/Audio/Material/Tradelane/Mission:
  **182 Tests, 0 Fehler**.
- Keine Laufzeitprüfung der Cockpit-, Mission-Icon- und Blender-Pfade; diese brauchen
  Editor-/Spielstart mit NAP-Container.

## Nächste Schritte

1. `b09ce1caf`/`b64aecd75` (Cockpit-Kameras im Model-Import/Export) setzen ein lokales
   `ImportModelTab.cs` voraus, das der Fork nicht besitzt; bei Bedarf auf die lokale
   Editor-Struktur portieren.
2. Live-VSync und Doppelklick-Laden erst nach einem UI-Abgleich mit dem eigenen
   `uixml`-Stand prüfen.
3. Login-/Netzwerkbegrenzungen gegen Gateway und Cluster abgleichen.
4. Graphics-Refactor als separates Vorhaben bewerten (eigener Branch, eigene Evidenz).
