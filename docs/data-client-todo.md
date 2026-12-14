# Freelancer Data: offene Client-Arbeiten

Diese Liste überträgt aus dem benachbarten [Data-Repository](../../Data/README.md)
die Aufgaben, die LibreLancer-Client, Engine, Renderer oder Laufzeit betreffen.
Die Quelldokumente bleiben maßgeblich für Änderungen an SDK-INIs, NAP-Dateien
und dem Datenimport. Originaldateien werden nicht in diesem Client-Repository
kopiert oder committet.

Stand der Sichtung: 2026-10-11. Die Quell-TODOs enthalten teils veraltete
Statuszeilen wie „Änderungen sind noch nicht committet“; diese wurden nicht als
Client-Aufgaben übernommen.

Die Reihenfolge, Abhängigkeiten und Abnahmekriterien zur Umsetzung stehen im
[Client-Umsetzungsplan](data-client-plan.md).

## Client-Aufgaben

### Musik-Playlists in Räumen

Quelle: [Data/TODO-musik.md](../../Data/TODO-musik.md)

- [x] Den Ablauf vom `[Room_Sound] music`-Parser über `GameItemDb` und
  `BaseRoom` bis `RoomGameplay`/`SoundManager.PlayMusic` nachvollziehen.
- [x] Kommagetrennte Nicknames in einer `music`-Zeile unterstützen; einzelne
  Nicknames und das bestehende `oneshot`-Suffix bleiben kompatibel.
- [x] Playlist-Regeln festlegen: zufälliger Track beim Raumwechsel, danach
  Weiterschalten nach Trackende ohne direkte Wiederholung. Ein Einzeltitel
  bleibt geloopt. Eine Playlist mit `oneshot` spielt genau einen zufällig
  gewählten Track und endet; es gibt keinen Timerwechsel.
- [x] Parser- und Auswahltests für mehrere Titel, `oneshot`, Einzeltrack,
  Leereintrag und Vermeidung direkter Wiederholungen ergänzen.
- [x] Wiedergabe und Trackwechsel in `Br0104Bar` mit dem lokalen
  Freelancer-Datenbestand zur Laufzeit geprüft. Der isolierte Debug-Lauf nutzte
  eine Retail-DATA-Kopie, startete `Br01_04_Base` in der Bar und ersetzte die
  Raum-Musik durch zwei synthetische Ogg-Tracks. Das Log zeigt zehn Trackwechsel
  im Wechsel `test_bar_b` / `test_bar_a`, ohne Error-, Fatal- oder
  Exception-Einträge; OpenAL lief im Null-Treiber, daher kein Hörtest.
- [x] Danach 131 generische Bar-Raum-INIs im Data-Repository auf die zehn
  generischen Titel umgestellt und alle 1252 SDK-INIs nach NAP synchronisiert.
  Nach Erhalt der CRLF-Zeilenenden wurden 131 Ziele aktualisiert, 1121 blieben
  unverändert; der finale Dry-Run meldete 1252 unveränderte Dateien.
  Alle 131 Bar-Ziele in `NAP/World` stimmen byteweise mit den SDK-INIs überein.

### Asteroidenfelder und Asteroidentexturen

Quelle: [Data/TODO-asteroiden.md](../../Data/TODO-asteroiden.md)

- [ ] Die aus der HD-Edition übernommenen Abstände (`fill_dist`, `start_dist`),
  Dichte und Farben in den betroffenen Systemen im Client darstellen und mit
  dem Originalverhalten vergleichen.
- [x] Codepfad für Feldwerte, Billboards, Band und Exclusion-Zonen von Schema
  über `GameItemDb` bis Renderer/Komponente geprüft. `fill_dist`,
  `empty_cube_frequency`, Farben, Billboard-`start_dist` und
  `fade_dist_percent` werden verwendet. Retail nutzt `Band.render_parts` und
  `Band.fade` beim Aufbau der Ringgeometrie; der Client bildet
  `render_parts` nun als zusammenhängende Draw-Bereiche des festen
  20-seitigen Zylinders ab, verwendet aber `fade` noch nicht. Retail speichert
  `ExclusionBand` als separates zonengebundenes Objekt und rendert es über
  dieselbe Bandroutine, sobald dessen Partbereich an der Reihe ist. Der Client
  überträgt Exclusion-Bänder nun zonengebunden ins Laufzeitmodell und zeichnet
  sie mit dem vorhandenen Zylinderpfad. `render_parts` partitioniert die festen
  Zylinderseiten bereits; Retail-Segmentauflösung, Frame-Partauswahl und `fade`
  sind weiter nicht nachgebildet. Mehrere Band-/Billboard-Felder
  sowie weitere Exclusion-Steuerwerte sind nicht oder nur teilweise
  angebunden. Details stehen im [Client-Umsetzungsplan](data-client-plan.md#phase-1--parser--und-datenflussprüfung).
- [x] Retail-Statikabgleich der Exclusion-Zonen in `common.dll`: der Feldparser
  verknüpft Universe-Zonen und übernimmt getrennte Einstellungen für
  Billboards, dynamische Asteroiden, Billboard-Anzahl und Würfelhäufigkeit.
  Der Retail-Manager besitzt getrennte Abfragen für Billboard-, dynamische,
  Client- und Common-Asteroiden. Zonen-`empty_cube_frequency` wird inzwischen
  für sichtbare und physische Würfel nach Retail-Priorität angewendet:
  überlappende Zonen werden in Ladefolge ausgewertet, ein fehlender Wert sperrt
  sofort und spätere gültige Treffer überschreiben den vorherigen Wert.
  `exclude_dynamic_asteroids` wird für Sphere-/Ellipsoid-Zonen innerhalb der
  Retail-Grenze von 100 Einheiten zur Zonenfläche berücksichtigt. Der Client-
  Asteroid-Aufruf (Kategorie 0) und Billboard-Aufruf (Kategorie 2) sind statisch
  bis zum Renderpfad verfolgt. Im Retail-Billboard-Builder verwirft ein wahres
  Ausschlussergebnis den Kandidaten; andernfalls kann die Zonen-Dichteausgabe
  die Auswahl beeinflussen. `exclude_billboards` wird nun für Billboards
  innerhalb der markierten Zone angewendet. Die globale Retail-Normalisierung
  ist umgesetzt: Der Pool nutzt das Maximum
  aus Feld- und positiven Zonenzählwerten; die globale Dichte ist Feldzählwert
  geteilt durch dieses Maximum. Billboard-Zonen mit Ausschlussflag sperren
  sofort, andernfalls gilt die erste passende positive zonale Dichte; ohne sie
  bleibt die globale Dichte aktiv. Common-Asteroid-Würfel übernehmen den letzten
  passenden Dichtewert; ein negativer Sentinel schließt sie aus. Die Auswahl
  verwendet einen separaten stabilen Positionshash. Dynamische Asteroiden prüfen
  markierte Zonen in sortierter Distanz bis zur Retail-Grenze. Indirekte
  Common-Asteroid-Würfel wenden den letzten passenden zonalen Dichtewert an;
  negative Werte schließen den Würfel aus. Die Auswahl nutzt einen stabilen
  Positionshash als deterministische Näherung, die Retail-Zufallsfolge ist
  nicht bekannt. Der Retail-Manager startet mit einem Client-Asteroiden-
  Cutoff von 1.000 Einheiten; ob der aktive Ladepfad diesen Wert überschreibt,
  ist noch offen. Weitere indirekte
  Aufrufstellen und sichtbare Laufzeitparität sind weiterhin offen.
  [Retail-Exclusion-Befund](evidence/renderer/asteroid-exclusion-common-retail-static-20261030.md).
- [x] Retail-Laufzeitbaseline für BR01 Cornwall aufgenommen: ein isolierter
  Debug-Client mit temporär missionsfreiem Startsave betrat das Zentrum des
  Asteroidenfelds und zeigte Asteroiden in der Szene. Log, Warnungen und
  Screenshot liegen unter `/tmp/lancer-br01-asteroid-runtime-20261012/`.
  Dieser Lauf prüft weder HD-Werte noch das Originalspiel.
- [x] Client-A/B-Lauf für Cornwall mit Retail-Feld-INI und HD-SDK-Feld-INI
  durchgeführt. Beide Varianten erreichten `Entering system Br01`; der HD-Lauf
  lud das Feld nach Bereitstellung der referenzierten SDK-`RockShapes.ini`
  ebenfalls ohne Error/Fatal/Exception. Die INI-Werte ändern gegenüber Retail
  `fill_dist` von 1650 auf 3300 und `start_dist` von 1000 auf 2000; die
  Würfelhäufigkeit (0,5), Feldfarben und Asteroidenwürfel bleiben gleich.
  Quellcode und Lauf bestätigen den erweiterten Render-Radius und die spätere
  Billboard-Einblendung im Client. Logs und Vergleichsbilder liegen unter
  `/tmp/lancer-proton-freelancer-asteroid-20261012/`. Das ist kein Vergleich
  mit dem Originalrenderer.
- [ ] Originalspielvergleich bleibt offen. Proton 7.0 und portables Wine 10.20
  endeten vor der Szene mit „Freelancer did not detect a 3D capable video
  card“; DXVK scheiterte an `VK_KHR_surface`. Ein Proton-9-Beta-Lauf auf dem
  Intel-HD4600-Desktop rendert mit einer vollständigen, temporären Retail-Kopie
  nun das animierte Freelancer-Titelmenü und dessen 3D-Hintergrund. Die Kopie
  enthält `DATA`, `EXE` und `DLLS` unter
  `/tmp/lancer-proton-freelancer-asteroid-20261012/FL/`; die Retail-Installation
  blieb unverändert. `xdotool`/XTest und isolierte uinput-Tastatur-/Mausereignisse
  wählten „New Game“ nicht aus. Deshalb ist weiterhin keine Retail-Szenenreferenz
  für den A/B-Lauf vorhanden. Log und Menüaufnahme liegen im selben
  `/tmp/lancer-proton-freelancer-asteroid-20261012/`-Verzeichnis.
  Im Wiederholungslauf erschien der Grafikkartenhinweis erneut; Win32
  `BM_CLICK` auf `IDYES` schloss ihn. Ein anschließender Win32-SendInput- und
  PostMessage-Klick auf „New Game“ löste keinen Szenenwechsel aus. Die X11-
  Aufnahme war danach schwarz, während das Spiel weiter Renderwarnungen schrieb;
  der sichtbare Szenenzustand dieses Wiederholungslaufs ist daher unklar.
  Auch mit `fullscreen = 0` und `size = 1024,768` in der temporären
  `freelancer.ini` blieb die Fensteraufnahme nach dem Warnhinweis schwarz. Die
  Konfiguration wurde danach auf den Retail-Stand zurückgesetzt.
- [x] HD-Asteroidenreferenzen statisch abgeglichen: alle 210
  `[Asteroids] file`-Verweise aus SDK-System-INIs zeigen auf Dateien in
  `SDK/solar/asteroids/`; der Sync-Trockentest legt BR01s System- und
  Asteroiden-INI unter `NAP/World/` mit passendem Pfad ab. Kein statischer
  Dateinamenbruch gefunden. Der echte NAP-Bestand ist weiterhin leer, daher
  bleibt der Paket-/HD-Clientlauf offen.
- [ ] Ungeklärte HD-Semantik und sichtbare Wirkung der erfassten Lücken in
  `Br01CornwallRockAsteroidField.ini` mit dem Originalspiel vergleichen;
  anschließend nur bestätigte Client-Abweichungen gezielt korrigieren.
- [x] Retail-DATA und SDK für die offenen `AsteroidArch.ini`-Felder
  abgeglichen: dieselben drei `[AsteroidMine]`-Einträge besitzen
  `explosion_impulse` (1000, 100, 1000) und dieselben drei
  `[DynamicAsteroid]`-Einträge besitzen `particle_effect` (`gf_blsmallasteroid`
  einmal, `gf_dynamiclavaast` zweimal).
- [x] Clientpfad implementiert: `DynamicAsteroid` parst `particle_effect`,
  `GameItemDb.InitAsteroids()` löst ihn über `Effects.ini` zu `ResolvedFx` auf,
  und `CGameSession` hängt den `ParticleEffectRenderer` mit der Effektlichtkurve
  an das dynamische Asteroidenobjekt. Drei Parser-Regressionen und der Release-
  Build bestehen; ein frischer NAP-Start erreicht `FP7_system` ohne die früheren
  `particle_effect`-Parsewarnungen. Ein sichtbarer Asteroidenfeld-Laufzeittest
  bleibt offen. `explosion_impulse` wird weiterhin nicht übernommen.
- [x] Retail-Binärpfad für `particle_effect` genauer verfolgt: `Freelancer.exe`
  liest den Wert in `FUN_00408cd0`, wandelt ihn mit `CreateID` um und speichert
  die ID bei Objekt-Offset `+0x54`; ein Byte bei `+0x58` markiert den geparsten
  Wert. `FUN_00408d20` erkennt anschließend `Archetype::CliDynamicAsteroid`
  und kopiert beide Felder in die Objektkopie. Das bestätigt Parsing und
  Weitergabe, aber keinen Effektaufruf bei Beschädigung oder Zerstörung.
  Für `explosion_impulse` fand die Literalsuche in den installierten EXE/DLLs
  keinen direkten Treffer; das allein beweist nicht, dass der Schlüssel
  ignoriert wird. Details und Evidence-IDs:
  [Retail-Asteroiden-Partikelspur](evidence/renderer/dynamic-asteroid-particle-retail-static-20261030.md).
- [ ] Minenexplosion und Zerstörung dynamischer Asteroiden im Originalspiel
  gezielt beobachten und mit dem Client vergleichen. Der `particle_effect`-
  Eintrag wird jetzt bis zum Renderer ausgeführt; Retail-Parität und sichtbarer
  Effekt im Asteroidenfeld bleiben offen. Die Bedeutung von `explosion_impulse`
  ist ungeklärt und wird bis zu einem belegten Verbraucher nicht umgesetzt.
- [ ] Die Asteroidenformen und Feldgrenzen in repräsentativen Systemen prüfen;
  Fehler bei Laden, Sichtbarkeit, Dichte oder Absturz reproduzierbar festhalten.
- [x] Die sieben `solar/asteroids/roids.txm`-Verweise der SDK-`Shapes.ini` bis
  zum Clientpfad geprüft. Weder Retail-DATA noch SDK-System-/Asteroiden-INIs
  referenzieren `solar/asteroids/Shapes.ini`; auch ihre 15 Shape-Namen werden
  außerhalb der Datei nicht verwendet. Der aktuelle Datenbestand aktiviert
  diesen Fehler daher nicht. Der Billboard-Renderer überspringt nun das Feld,
  wenn die konfigurierte Textur fehlt, und protokolliert dafür einmalig eine
  Warnung statt einer Nullreferenz. Die Retail-Laufzeitbaseline BR01 benutzt
  `RockShapes.ini`; der Sonderfall konnte dort nicht visuell reproduziert
  werden.
- [ ] Falls Data eine aktive Konfiguration für `Shapes.ini` ergänzt, den
  betroffenen Client-Lauf reproduzieren. Textur ersetzen oder SDK-Verweis
  ändern bleibt eine Entscheidung und Änderung im Data-Repository.

### Schwarze Löcher, Nebel und Ringsysteme

Quelle: [Data/TODO-blackhole.md](../../Data/TODO-blackhole.md)

- [x] Lokale Retail- und SDK-`Bh.ini` read-only verglichen: SDK entfernt
  `[Sound]`, `[FadeChunks]`, `[CloseChunks]` und ersetzt `lava_wisp` durch
  `rock_wisp`.
- [x] SDK-Systemreferenzen sowie Client-Schemas und Renderer nach einem
  Black-Hole-Pfad geprüft. Kein Systemverweis und kein dedizierter Client-Parser/
  Renderer gefunden; unterstützte Nebel-Schemas decken mehrere Black-Hole-Felder
  nicht ab. Details: [Client-Umsetzungsplan](data-client-plan.md#phase-1--parser--und-datenflussprüfung).
- [x] Nebelpfad von Schema über `GameItemDb.GetNebula()` bis
  `NebulaRenderer`/`SunRenderer` geprüft. Nicht angebundene SDK-Werte und
  Mehrfach-`NebulaLight`-Abschnitte sind im
  [Client-Umsetzungsplan](data-client-plan.md#phase-1--parser--und-datenflussprüfung)
  festgehalten.
- [x] Planetare `ring`-Dateireferenzen bis ins Datenmodell und zur
  Zonenabfrage verfolgt. Der Client rendert Exterior-Textur, `ringdetail`,
  Ring-Fades sowie gewichtete, bewegte `[Clouds]`-Puffs anhand der Ring-INI.
  Die Werte `fade_range`/`transition_dist` werden als Kameraentfernungs-Fade
  interpretiert; `puff_drift` als tangentiale Bewegung in Einheiten pro
  Sekunde. Diese Semantik ist eine begründete Implementierungsannahme, keine
  bestätigte Retail-Runtime-Beobachtung. Bericht:
  [Ring-Paritätsaudit](evidence/renderer/planetary-ring-parity-audit-20261026.md).
- [ ] Retail-versus-Client-Runtimebilder für Omega-13-`rock_wisp`-Puffs und
  planetare Ringsysteme aufnehmen; Fade-Kurve, Detail-Layer-Reihenfolge und
  Puffbewegung visuell mit dem Original verifizieren.

- [ ] Das Omega-13-Schwarze-Loch sowie betroffene Ringsysteme im Client laden und
  Darstellung, Sichtbarkeit, Speicherbedarf und Laufzeitstabilität prüfen.
- [ ] Gegenüberstellen, wie sich das Entfernen von `[Sound]`, `[FadeChunks]`
  und `[CloseChunks]` auswirkt. Die dauerhafte Datenentscheidung bleibt im
  Data-Repository; hier werden die tatsächlich unterstützten Engine-Pfade und
  Laufzeitfolgen festgehalten.
- [ ] Die `rock_wisp`-Puffformen und gemeinsam genutzten HD-Ringformen/-texturen
  gegen die verfügbaren Assets prüfen; fehlende Ressourcen und Parser-/Renderer-
  Grenzen mit konkreten Logs oder Screenshots dokumentieren.
- [ ] Tests für relevante Parserfelder und fehlende optionale Ressourcen
  ergänzen, sobald der Laufzeittest eine konkrete Client-Lücke zeigt.

### Solar-, Planeten- und Nebelwerte

Quelle: [Data/TODO-solar.md](../../Data/TODO-solar.md)

- [x] Solar-Archetypen bis `ResolveDrawable()` und zum Modellladen des
  Systemobjekts verfolgt. `material_library` und `DA_archetype` verwenden die
  exakt angegebenen VFS-Pfade; fehlende Dateien werden als Fehler protokolliert
  und es gibt keinen Flatten-/Alias-Fallback. Das HD-INI passt seine flachen
  `.mat`-/`.txm`-Pfade an die Paketnamen an. `Data/NAP/Material` enthält lokal
  nur `.gitkeep`. Der read-only Retail-DATA-Lauf reproduziert 932
  `SolarArch.ini`-Verweise, weist aber `detailmap_gas.txm` (9 Stellen) und
  `detailmap_ice.txm` (12 Stellen) als fehlend aus. Das kann der vollständige
  NAP-Bestand mit HD-Dateien ergänzen; der Paket-/Renderlauf bleibt offen.
  Details:
  [Client-Umsetzungsplan](data-client-plan.md#phase-1--parser--und-datenflussprüfung).
- [x] `solar_radius` bis Navmap und Besuchsradius, `atmosphere_range` bis
  `GameWorld.InAtmosphere()` verfolgt. `burn_color`/`ambient_color` werden
  kopiert, aber im Spielquellbaum nicht verwendet.
- [x] `StarArch.ini` geprüft: Glow, Center und Spines erreichen `SunRenderer`;
  Lens-Glow-Form, Farbe, Radius und Fade-Zeiten sind nun ebenfalls angebunden.
  `lens_flare` sowie die Stern-Intensitäts- und Zonen-Fades bleiben Parser-only;
  der visuelle Originalabgleich ist offen. Details: [Client-Umsetzungsplan](data-client-plan.md#phase-1--parser--und-datenflussprüfung).
- [x] Schlüssel-zu-Code-Abgleich vervollständigt: 14 von 28 `SolarArch.ini`-
  Schlüsseln werden in das Solar-Laufzeitmodell übernommen; bei `StarArch.ini`
  erreichen 6 von 11 Schlüsseln den Renderer. Die geparsten, aber im Solar-/Stern-
  pfad nicht angebundenen Schlüssel und getrennte Schiffverbraucher sind im
  [Client-Umsetzungsplan](data-client-plan.md#phase-1--parser--und-datenflussprüfung)
  dokumentiert.
- [ ] HD-Planetmaterialien und geänderte Stern-/Solarwerte im repräsentativen
  Client-Lauf visuell prüfen.
- [x] Stock-Renderbaseline im separaten Debug-Client-Lauf festgehalten:
  `FP7_system` aus lokaler Retail-DATA geladen; Screenshot zeigt Schiffe,
  Station, Sterne und Nebel. Log bestätigt Daten- und UI-Laden sowie den
  Systemeintritt, mit 108 Warnungen und ohne Error/Fatal/Exception. Beleg:
  `/tmp/lancer-solar-runtime-20261012/`. Der Lauf verwendet weder HD-/NAP-
  Inhalte noch Clusterwelten und vergleicht nicht mit dem Originalspiel.
- [ ] Planetendarstellung mit den flachen Materialpfaden (`solar/planets/*.mat`
  und `detailmap_*.txm`) im Client prüfen; Material- und Texturauflösung im
  Laufzeitlog festhalten.
- [ ] Die 59 geänderten Nebelkonfigurationen sowie Sterne, Sonnen und
  Asteroiden-/Sonnen-Loadouts in repräsentativen Systemen visuell und auf
  Laufzeitfehler prüfen.
- [x] Parserdeklarationen der 28 unterschiedlichen `[Solar]`-Schlüssel aus
  `SDK/solar/SolarArch.ini` mit `Schema/Archetype.cs` abgeglichen; alle besitzen
  ein `[Entry]` oder `[EntryHandler]`, kein unbekannter Schlüssel gefunden.
- [ ] HD-Planetenmaterialien und geänderte Stern-/Solarwerte im repräsentativen
  Clientlauf visuell prüfen. Der Quellcode-Abgleich belegt keine korrekte
  Darstellung; der vollständige HD-NAP mit den Texturassets fehlt lokal noch.
- [x] Fehlende `solar/asteroids/roids.txm`-Verweise zusammen mit dem
  Asteroiden-TODO erfasst; die sieben Einträge sind derzeit nicht über die
  Retail- oder SDK-Konfiguration erreichbar.

### Startup-Videos und moderne Videoformate

Quelle: [Data/TODO-video.md](../../Data/TODO-video.md)

- [x] `StartupMovies`-Verwendung geprüft: `FreelancerIni` parst
  `movie_file`; im Client-Quellbaum wurde kein Verbraucher und kein
  Wiedergabeaufruf gefunden. Der Playback-Pfad ist derzeit nicht angebunden.
- [x] Decoder-Inventar geprüft: in `src` ist kein Video-Decoder oder
  Video-Wiedergabe-Backend eingebunden. Die HD-Data-Dokumentation führt
  WMV9/VC-1 mit WMA als vorhandene Movie-Formate auf.
- [ ] Entscheiden und planen, ob Startup-Movie-Wiedergabe im Client umgesetzt
  werden soll; bei Umsetzung Playback-Pfad und Decoder für Zielplattformen
  ergänzen und testen.
- [ ] Unterstützte Video-/Audioformate und Decoder auf den Zielplattformen
  feststellen. MP4/H.264/AAC erst dann als Clientformat freigeben, wenn ein
  echter Wiedergabetest im Client gelingt.
- [ ] Für einen synthetischen oder anderweitig rechtmäßig bereitgestellten
  Testclip Bild, Ton, Synchronität, Abbruch und Fehlerverhalten prüfen; keine
  Originalvideos als Testfixture in Git ablegen.
- [ ] WMV als Spielasset beibehalten, bis Client- und Zielsystemtests ein
  alternatives Format bestätigen. Upscaling, Konvertierung, NAP-Ablage und
  `build_nap.py`-Schutz vor Überschreiben bleiben Data-Aufgaben.

### Mehrsprachige Texte und Sounds in NAP

Die Datenimport- und NAP-Aufgaben stehen im
[Data-Umsetzungsplan](../../Data/TODO-mehrsprachigkeit.md). Client-Aufgaben:
Die vorhandenen Decoderpfade sind im [Audio-Pipeline-Audit](asset-packages/audio-pipeline.md)
beschrieben.

- [ ] Versioniertes JSON-Ressourcenmanifest aus NAP laden und anstelle der drei
  Laufzeit-DLLs `InfoCards.dll`, `MiscText.dll` und `NameResources.dll`
  verwenden. Numerische IDs und DLL-Reihenfolge für zusammengesetzte IDs
  erhalten; RDL-Infocarddaten unverändert an den Renderer geben.
- [ ] Spracheinstellung im Client mit Text-/Infocardauflösung und NAP-VFS
  verbinden. BCP-47-Sprach-/Regionsauswahl und Fallback
  `Sprache-Region → Sprache → Standard` umsetzen; Sprachwechsel muss Texte
  ohne Änderung der Spiel-IDs neu laden können.
- [ ] Sprachabhängige Sprach-/Dialogaufnahmen und weitere lokalisierte Sounds
  über dieselben Sprachkennungen und Fallback-Regeln aus NAP auswählen.
  Sprachneutrale SFX und Musik bleiben gemeinsam nutzbar; Audioformate und
  Decoder laufen weiterhin über die bestehende Audio-Pipeline.
- [ ] Tests für DLL-zu-JSON-Parität (IDs und Inhalte), ungültige JSON-Daten,
  Sprach-/Regions-Fallback und NAP-Laden ergänzen. Zur Laufzeit Hauptmenütexte
  in mindestens zwei Sprachen sowie je einen lokalisierten Dialog-/Soundpfad
  prüfen; fehlende Original-Ressourcen-DLLs dürfen dafür im Clientpaket nicht
  vorausgesetzt werden.

### Ogg-/FLAC-Musik und Sounds

Quelle: [Audio-Pipeline-Audit](asset-packages/audio-pipeline.md)

- [x] Direkte AudioEntry-Wiedergabe geprüft: der native `lancerdecode`-Pfad
  erkennt Ogg/Vorbis und FLAC per Signatur und dekodiert beide zu PCM.
- [x] Musik-Loop geprüft: der alte Vorbis-Reset nach EOF startete den Stream
  nicht erneut. Patch 2172 öffnet den Decoder ab Streamanfang neu; Vorbis-
  und FLAC-Resetregressionen bestehen 2/2 mit dem 8192-Byte-Musikpuffer.
- [x] SFX-Loop-Pfad abgegrenzt: Einzelsounds werden zuerst vollständig zu PCM
  dekodiert; wiederholte Wiedergabe nutzt OpenAL `AL_LOOPING` und hängt nicht
  von einem Vorbis-Decoderreset ab.
- [x] NAP-gebundene Vorbis-, FLAC- und Ogg-FLAC-SFX aus dem aktiven Snapshot
  über `SoundData`/`AudioManager` abgespielt: Loop-Instanzen blieben nach 2,5 s
  aktiv, One-Shot-Kontrollen endeten nach 1,4 s. Die Client-SFX-Trigger in
  einer Spielsituation sind damit nicht gesondert abgenommen.
- [x] Raum-Playlistintegration mit synchronisiertem Debug-Paket nachgewiesen:
  `MusicPlayer` meldet Streamende, `RoomGameplay` wählt daraufhin A/B
  abwechselnd; 20-Sekunden-Clientlauf und Dateiöffnungen belegen den Übergang.
- [x] Nichtstille Client-PCM-Ausgabe im 44,1-kHz-Stereo-PulseAudio-Monitor
  nachgewiesen (-24 dBFS Spitzenpegel), geroutet auf einen temporären Null-Sink.
- [ ] Vorbis-Musik und Playlistwechsel im echten Client auf Lautsprecher oder
  Kopfhörer anhören und Loop-Übergangsqualität beurteilen.
- [x] Audio-Decoder mit Vorbis, FLAC und Ogg FLAC aus chunked NAP-Einträgen
  lesen, zurücksetzen und byte-identische PCM-Ausgaben prüfen.
- [x] Aktiven NAP-Paketbestand im vollständigen Linux-Client ohne loses
  `DATA` starten. Der Debuglauf lud Spieldaten aus dem aktiven Snapshot und
  wählte zwei NAP-gebundene Vorbis-Tracks abwechselnd; beide Testtöne sind in
  der Null-Sink-PCM-Aufnahme im Frequenzspektrum erkennbar. Ein separater
  Ein-Track-Lauf mit `oneshot=False` hielt den 440-Hz-Vorbis-Track über EOF
  hinaus aktiv; die akustische Loop-Grenze bleibt zu beurteilen.
- [x] `lancerdecode` als x86-64 Windows-DLL cross-kompiliert; PE32+ und
  `KERNEL32.dll`/`msvcrt.dll`-Importe geprüft.
- [x] Der BuildLL-Lauf `BuildEngine --with-win64` legt die x64-PE32+-DLL
  bytegleich unter `bin/librelancer-win-x64/lib/x64/` ab.
- [ ] Windows-Ladeauflösung und Fixture-Decodierung im CI-Runner bestätigen; der Workflow-Schritt ist eingerichtet, ein erfolgreicher Lauf steht noch aus.
- [x] Ogg FLAC separat mit synthetischem Fixture getestet: Container-/Codec-
  Erkennung, PCM-Decoding, Reset nach EOF und Musik-/SFX-Loopkontrollen
  bestehen unter Linux.
- [x] Synthetische FLAC- und Ogg-FLAC-Musik aus dem aktiven Linux-NAP-Client
  gestreamt und im Null-Sink-Spektrum bestätigt; beide Formate wechselten in
  der Deck-Playlist wiederholt.
- [x] Vollständige `LibreLancer.Tests`-Suite in Release am 2026-10-12 bestanden:
  677/677 Tests. Das ergänzt den fokussierten Audio-/Playlistlauf (12/12),
  bestätigt für sich allein aber keine Windows-Laufzeit oder Hörqualität.
- [ ] Vorbis/FLAC/Ogg FLAC unter Windows mit gestagter DLL auf Seek-/Chunk-
  grenzen prüfen; Loaderauflösung und Laufzeit-Decodierung sind offen.

### Grafische Erweiterungen: Normalmaps, Cubemaps und Vulkan

- [ ] Den [Grafik-Umsetzungsplan](graphics-implementation-plan.md) in der
  Reihenfolge P0–P9 abarbeiten. Zuerst den NAP-Bestand vervollständigen und
  die vorhandenen Surface-Karten mit INI-Auflösung, Tangenten und Material-
  Parametern im Client nutzbar machen; anschließend IBL, Render-Passes,
  Post-Processing und das vollständige SDL_GPU/Vulkan-Backend abnehmen.
- [ ] Die [Data-Aufgaben](../../Data/TODO-surface-maps.md) und das
  [aktuelle Inventar](evidence/graphics-input-inventory-20261012.json)
  für die leeren INIs/Bibliotheken und den unvollständigen Container verwenden.

### Figuren-Gesichter und Charaktertexturen

- [ ] Gesichter und sichtbare Hautmaterialien ausgewählter Figuren weniger
  plastikartig gestalten. Zuerst die passenden NAP-Texturen, UVs, MAT-Zuweisungen
  und vorhandenen Normalmaps/Rauheitsdaten einem konkreten Charaktermodell
  zuordnen. Danach optionale, per Image-to-Image-LLM überarbeitete Albedo-Maps
  sowie dazu passende Normal-/Roughness-Maps erzeugen und im isolierten NAP-Test
  mit den Originalen vergleichen. UV-Nähte, Beleuchtung, Gesichtsidentität und
  Dialog-/Raumansichten prüfen; Originalassets unverändert lassen und die
  Herkunft der generierten Varianten dokumentieren.

### Waffen- und Explosionseffekte

- [ ] Nach Renderer- und Lichtarbeiten Laser-/Waffenstrahlen, Treffer und
  Explosionen gestalterisch und technisch überarbeiten. Bestehende Effekt-
  Definitionen, Partikel, Materialien, Timing und dynamische Lichtanbindung
  inventarisieren; repräsentative Effekte vergleichen und anschließend gezielt
  modernisieren, ohne Originaleffekte oder Gameplay-Timing unbeabsichtigt zu
  verändern.
- [x] Beam- und Explosionseffektpfade inventarisiert; siehe
  [Effekt-Audit](beam-and-explosion-effects-audit.md). `flash_size` wird zwar
  vom Retail-Parser in den Beam-Datensatz übernommen und im Retail-Renderer
  bedingt zur Geometrieberechnung verwendet. LibreLancer wertet das Feld im
  Beam-Renderer noch nicht aus; Bedingung und Zeitpunkt müssen vor einer
  kompatiblen Umsetzung noch genauer verfolgt werden.

### Vollständige INI-Parameterabdeckung

- [ ] In einer späteren systematischen Prüfung die von der Client-Laufzeit
  geladenen INI-Dateien und ihre Parameter vom Parser über Datenmodelle und
  Zuordnung bis zum C#-Verbrauch verfolgen. Fehlende, ignorierte oder nur
  teilweise verwendete Werte inventarisieren und mit Beispielen und Tests
  planen.

### Modding-Erweiterung

- [ ] Nach Abschluss der INI-Abdeckung sinnvolle optionale Parameter für
  Verhalten oder Zustände identifizieren, die aktuell hardcodiert oder nicht
  ausgeführt werden. Kandidaten in passenden INIs mit rückwärtskompatiblen
  Defaults, klarer Zuständigkeit und Tests spezifizieren und nach Priorität
  umsetzen.

### NPC-Wegefindung (nach Renderer und dynamischen Lichtern)

- [ ] Nach Abschluss der Renderer- und Lichtarbeiten die NPC-Routenplanung
  und Laufzeitnavigation überarbeiten. Zuerst vorhandene Zielwahl, Wegpunkte,
  Sprungtore/-löcher, Hindernisvermeidung und Abbruch-/Neuberechnungspfade
  anhand reproduzierbarer Szenen prüfen. Danach festgestellte Fehler gezielt
  beheben und Verhalten in Einzel- sowie Gruppennavigation verifizieren.

### Flugphysik und Intro-Bewegungen

- [ ] Die ungewöhnlich hohe Geschwindigkeit der Intro-Sequenz reproduzieren
  und für repräsentative Schiffe Position, Wegstrecke, Dauer sowie daraus
  resultierende Geschwindigkeit dokumentieren. Intro-THN-Bewegungen und
  reguläre Schiffsphysik getrennt betrachten.
- [x] Den Laufzeitpfad von THN-Bewegung, `ShipPhysicsComponent`, Engine-Schub,
  linearer Reibung und Maximalgeschwindigkeit nachvollziehen. Feststellen, ob
  die beobachtete Geschwindigkeit aus Skript-Keyframes, Zeitschritt oder
  Flugparametern stammt. Für `m01a_fp7_01.thn` ist die Bewegung THN-kinematisch:
  `StartPathAnimationEvent` steuert `MotionPath` linear über die Ereignisdauer;
  `ShipPhysicsComponent` wird dabei nicht angewendet. Der isolierte Clientlauf
  bestätigt den Aufruf von `Act_CallThorn`. Die statische Weg-/Zeitmessung ist
  dokumentiert; ein visueller Framevergleich bleibt offen.
- [ ] Die gemessenen Werte mit lokalen Retail-DATA/EXE-Referenzen vergleichen
  und pro Schiffstyp Beschleunigung, Reisegeschwindigkeit und Höchsttempo
  ableiten. Keine globale Verlangsamung allein anhand des Intro-Eindrucks
  vornehmen.
- [ ] Bestätigte Abweichungen mit gezielten Daten-/Engineänderungen beheben;
  Änderungen an Enginecode als Client-Patch pflegen. Intro-Tempo und normale
  Steuerung anschließend separat im Client prüfen, einschließlich Beschleunigen,
  Abbremsen, Richtungswechsel und Szenenübergang.

Vorprüfung (2026-10-13): Die lokale Retail-Sequenz `m01a_fp7_01.thn` bewegt den
M01A-Transporter auf einem geraden 1.628,2-m-Pfad in 74 Sekunden, also mit rund
22 m/s. Das konfigurierte Transport-Engine-Modell ergibt aus `max_force=240000`
und insgesamt `linear_drag=3001` ein rechnerisches Endtempo von rund 80 m/s.
Die THN-Bewegung läuft kinematisch über `MotionPath`; ein Laufzeit-/Sichtvergleich
fehlt. Die statischen Werte bestätigen daher noch kein überhöhtes Spieltempo.

## Gemeinsame Prüfpunkte und Zuständigkeit

- [ ] Eine Client-Ladeprüfung mit einer lokalen Freelancer-Installation und
  einem aufgebauten NAP-Datenbestand durchführen; keine Asset-Dateien aus der
  Installation in dieses Repository kopieren.
- [ ] Fehlende Asset-Verweise vor Client-Fehlerzuordnung mit dem Data-Inventar
  abgleichen. `Data/README.md`, `Data/WISSEN.md` und `Data/missing.md` nennen
  derzeit unterschiedliche Zahlen für fehlende Ziele; diese Bestandszählung
  muss im Data-Repository vereinheitlicht werden.
- [ ] Für jeden reproduzierten Client-Fehler einen synthetischen Parser-/Engine-
  Regressionstest ergänzen und bei Engineänderungen die Client-Patchserie
  aktualisieren.

## Im Data-Repository belassen

Diese Punkte aus den Quelldokumenten werden hier nicht als Client-Codearbeit
dupliziert:

- HD-INI-Werte, Verweise und Entscheidungen zu fehlenden Dateien ändern.
- Musik-Playlists in Raum-INIs pflegen und SDK-INIs nach NAP synchronisieren.
- Videos hochskalieren/umkodieren, NAP-Inhalte bereitstellen und
  `tools/build_nap.py` bzw. `tools/hd_overrides.txt` ändern.
- `classes.md`, `missing.md`, `WISSEN.md` und den Data-Changelog pflegen.

## Daten-Quellen

- [Asteroiden](../../Data/TODO-asteroiden.md)
- [Schwarze Löcher](../../Data/TODO-blackhole.md)
- [Musik](../../Data/TODO-musik.md)
- [Solar und Nebel](../../Data/TODO-solar.md)
- [Video](../../Data/TODO-video.md)

### SDL3 für Datenzugriffe und Audio

- [x] Lose Dateien des Verzeichnis-VFS über `SDL_IOStream` öffnen, wenn SDL3
  verfügbar ist; Werkzeuge und Umgebungen ohne SDL3 behalten den normalen
  `FileStream`-Fallback. NAP-/ZIP-/LRPK-Anbieter liefern weiterhin normale
  seekbare .NET-Streams und funktionieren unabhängig vom SDL-Fensterbackend.
- [x] Datei-basierte SDL3-IO-Abdeckung abgeglichen: lose Verzeichnisdateien,
  ZIP-/LRPK-Containerdateien und mehrere standalone Data-Leser öffnen über
  `SDLIOStream`; Seek und Lebensdauer bleiben an der gemeinsamen .NET-Stream-
  Grenze. `Nexus.Assets` akzeptiert einen optionalen Stream-Provider; Client,
  LancerEdit und NAP-Diagnosen reichen `SDLIOStream.OpenRead` bis zum
  chunkweisen NAP-Payload-Lesen durch, während Server und Packaging-CLI ihren
  `FileStream`-Standard behalten. Der aktive Manifest- und NAP-Payloadpfad
  wurde mit einem verifizierten QA-Paket geprüft. Das Client-Keymap-Format liest
  und schreibt jetzt ebenfalls über `SDLIOStream`, mit `FileStream`-Fallback
  außerhalb von SDL3 und unveränderter UTF-8-/Truncate-Semantik. Der synthetische
  Vergleich zeigt bei großen
  sequentiellen Reads Gleichstand, bei zufälligen Reads aber Nachteile für
  SDLIOStream; weitere Umstellungen brauchen daher einen konkreten Verbraucher.
  Spielstanddateien (`FlCodec`) lesen und schreiben sowie dateibasierte INI-
  Ausgaben (`IniWriter.WriteIniFile`) verwenden nun ebenfalls SDL_IOStream mit
  dem gleichen .NET-Fallback.
  Die Client-Spielstand-Loads, der THN-Decompiler und Interface-XML-Leser nutzen
  nun ebenfalls die SDL3-IO-Brücke; bytebasierte APIs puffern ihre Daten wie
  zuvor vollständig im Speicher.
  Die Linux-Fontconfig-Schrift und macOS-Monospace-Schrift werden ebenfalls
  mit `SDLIOStream.ReadAllBytes` geladen.
  Die synchronen Dateiimporte/-exporte von LancerEdit, ContentEdit und
  InterfaceEdit nutzen SDLIOStream für Editor-Konfigurationen, UTF-/THN-/Text-
  dateien, Audio-/Texturimporte und LRPK-/Modell-/UI-Ressourcen. Die FRC-
  Textdekodierung behält ihren Windows-1252-Fallback über eine
  Encoding-Variante von `SDLIOStream.ReadAllText`. Screenshot-PNGs und
  Renderer-Profil-CSV werden ebenfalls
  synchron über SDLIOStream geschrieben. Asynchrone Updater-Downloads,
  asynchrone Tiefen-Readbacks und atomare `CreateNew`-Statusdateien behalten
  ihre .NET-Stream-Pfade, da SDLIOStream dafür keine gleichwertigen
  asynchronen beziehungsweise exklusiven Erstellungsmodi bereitstellt.
  Screenshotordner werden unter SDL3 über `SDL_GetUserFolder(Pictures)`
  bestimmt; ohne SDL3 greift weiterhin `Environment.SpecialFolder.MyPictures`.
  Zentrale Client-Ordnerprüfungen und -erstellungen (Screenshots,
  Spielstände und Capture-Ausgaben) nutzen nun `SDL_GetPathInfo` und
  `SDL_CreateDirectory`; fehlende SDL3-Dateisystem-APIs fallen auf .NET zurück.
  Das portable Client-Basisverzeichnis nutzt `SDL_GetBasePath` und fällt ohne
  SDL3 auf den bisherigen Prozesspfad zurück. Paket-/Runtime-Dateien bleiben
  an `AppContext.BaseDirectory` gebunden.
  Das `lleditscript`-Werkzeug nutzt SDLIOStream nun auch für Skripte,
  Assemblies und seinen synchronen Kompiliercache; die Renderer-Diagnose lädt
  direkte DFM-/VMesh-Dateien über denselben Streampfad. SDL_GPU-Smoke-Captures
  werden ebenfalls über SDLIOStream ausgegeben. Datei-Existenzprüfungen des
  losen VFS sowie der Spielkonfiguration und Keymap verwenden unter SDL3 nun
  `SDL_GetPathInfo`; ohne SDL3 oder bei älteren Laufzeitbibliotheken greifen sie
  auf .NET zurück. Die flache Datei- und Verzeichnisauflistung des losen VFS
  verwendet nun `SDL_EnumerateDirectory` mit `SDL_GetPathInfo` zur
  Unterscheidung der Einträge; ältere SDL3-Laufzeiten und Umgebungen ohne SDL3
  fallen auf .NET zurück. Der rekursive case-insensitive Cache nutzt nun die
  SDL3-Auflistungshelfer; `File.GetAttributes` bleibt gezielt für die
  Reparse-Point-Entscheidung zuständig. Savegame-Auflistung
  und -Löschung laufen ebenfalls über SDL3 mit .NET-Fallback; die `.sur`-
  Existenzprüfung verwendet das VFS statt des Host-Dateisystems.
- [x] SDL3-Verzeichnisauflistung und .NET-Fallback mit gemischtem Inhalt,
  leerem Ordner, Dateitypen und case-insensitiven VFS-Pfaden im Linux-Release-
  Client geprüft. Beide Pfade lieferten dieselben erwarteten Einträge; der
  SDL3-Lauf verwendete `SDLIOStream`, der Fallback `FileStream`. Das bestätigt
  keine native case-insensitive Dateisystemsemantik und prüft nicht den
  rekursiven `SysFolder`-Cache. [Laufzeitprotokoll](evidence/renderer/sdl3-directory-enumeration-smoke-20261101.md)
- [ ] SDL3-Verzeichnisauflistung auf einem nativen case-insensitiven
  Dateisystem abnehmen. Die rekursive `SysFolder`-Auflistung und das Stoppen an
  Verzeichnis-Reparse-Points wurden auf Linux mit dem fokussierten Testlauf
  geprüft; siehe [Ergebnis](evidence/renderer/sdl3-recursive-sysfolder-20261101.md).
- [x] SDL3-Audio-Machbarkeit für `AudioManager` untersucht: Decoder-Streaming,
  Loop-Replay, Mehrquellenmix sowie Stream-Gain/Mute sind als SDL3-Proben
  bestätigt. Die produktive SDL3-Routen-, Loop-, Spatial- und Musikstream-
  Integration ist in den folgenden Punkten dokumentiert.
- [x] `auto` bewahrt OpenAL, wenn dessen aktives Gerät HRTF meldet, statt auf
  die SDL3-Stereo-Pan-Abmischung umzuschalten. Ein explizites
  `librelancer_audio_backend=sdl3` bleibt möglich und meldet die nicht
  reproduzierte HRTF-Filterung. Die Backend-Entscheidung ist per Unit-Test
  abgedeckt; die Loopback-Messung bestätigt, dass der angeforderte OpenAL-HRTF-
  Modus aktiv war. Ein echter Kopfhörer-/Hardwarelauf bleibt offen.
- [x] Produktive SDL3-Audiointegration für Mono-/Stereo-SFX und räumliche
  Loop-SFX ergänzt, einschließlich 3D-Abstandsdämpfung, Richtwirkung,
  Stereo-Panning und Doppler-Pitch. Loops werden chunkweise nachgespeist;
  räumliche Stereoquellen werden vor der 3D-Positionierung zu Mono gefaltet.
  `auto` bevorzugt SDL3 hinter
  `librelancer_audio_backend=auto|sdl3|openal`; nicht unterstützte Formate
  fallen auf OpenAL zurück. Bei fehlendem OpenAL bleiben unterstützte SDL3-
  SFX und Loop-SFX verfügbar.
- [x] `MusicPlayer` streamt decodierte Musik über begrenzte SDL3-PCM-Queues.
  Looping, Crossfade, Stop und natürliches Streamende verwenden denselben
  Lebenszyklus wie der OpenAL-Pfad. SDL3 wird in `auto` bevorzugt; OpenAL bleibt
  bei verfügbaren Quellen Fallback.
- [x] SDL3 prüft regelmäßig das Wiedergabegerät und die gebundenen Streams.
  SDL3 dokumentiert die automatische Migration geöffneter Standardgeräte, wenn
  sich der Systemausgang ändert. Bei erkanntem Verlust öffnet der Client das
  Standardgerät zusätzlich erneut und bindet aktive Streams daran. Ein realer
  Gerätewechsel-/Verlustlauf und hörbare Kontinuität sind noch abzunehmen; die
  SDL3-Zusage und lokale Prüflogik sind unter
  [SDL3-Audioevidenz](evidence/renderer/sdl3-data-audio-feasibility-20261101.md#system-default-device-migration)
  zusammengefasst.
- [x] Deterministischen SDL3-Geräte-Rebind mit laufendem SFX-Loop und
  Musikstream auf SDL-Dummy geprüft. Beide Streams blieben nach Öffnen einer
  neuen logischen Default-Device-Instanz aktiv und mit gefüllter Queue gebunden;
  der Prozess endete mit Exitcode 0. Das prüft den Wiederanlaufpfad, simuliert
  aber keinen physischen Geräteverlust. [Messprotokoll](evidence/renderer/sdl3-data-audio-device-rebind-20261101.log)
- [x] Die SDL3-Stimmenbegrenzung verwendet dieselbe Prioritätsregel wie der
  OpenAL-Pfad: Bei 125 belegten SDL3-Stimmen darf ein neuer Sound nur eine
  Stimme mit niedrigerer Priorität verdrängen; gleiche Priorität behält die
  laufende Stimme. Wenn OpenAL verfügbar ist, kann die verdrängte Instanz über
  den vorhandenen Fallback weiterlaufen.
- [ ] SDL3 schrittweise als vollständiges produktives Backend für `AudioManager`
  integrieren. Für Playlistwechsel im echten Spiel, Quellenpriorisierung und
  reale Gerätewechsel/-verluste fehlt weiterhin Laufzeitabnahme. Der SDL-Dummy-
  Rebind-Smoke prüft jetzt zusätzlich aktive SFX- und Musikstreams; der
  Systemausgang war beim Hardwarelauf stummgeschaltet, daher steht der hörende
  Vergleich weiter aus.
- [ ] Vor einer Ablösung mindestens räumliche Stereo-Abmischung sowie Loop-
  Kontinuität im Spiel, Listener- und Quellenbewegung, Pitch/Doppler-Parität,
  Kategorien und Lautstärke, begrenzte Quellen samt Priorisierung, gestreamte
  Musik mit Playlistwechsel, Stop/Dispose sowie Geräteverlust und Gerätewechsel
  abnehmen. Decoder und NAP-Streaming sollen weiter chunkweise arbeiten; keine
  vollständigen Musikdateien puffern.
- [x] Audio-Backendwahl (`auto|sdl3|openal`) und SDL3-Initialisierungsdiagnose
  samt verfügbarer SDL-Audiotreiber dokumentieren.
- [x] Synthetische räumliche Mono-Panningprobe mit OpenAL Soft 1.23.1
  Basic Stereo abgeglichen. Die frühere SDL3-Kurve wich bei 45° um 14,87 dB
  ab; die korrigierte Pairwise-Stereoberechnung liegt bis 45° sowie an acht
  rückwärtigen/erhöhten/abgesenkten Positionen innerhalb von 0,01 dB. Bei
  hart seitlichen Quellen erreicht SDL3 exakt Null im leisen Kanal, während
  OpenAL nahe der Messgrenze bleibt; daraus folgt keine endliche dB-Parität.
  [Frontmessung](evidence/renderer/sdl3-openal-pan-aligned-20261101.log),
  [3D-Positionen](evidence/renderer/sdl3-openal-pan-3d-20261101.log),
  [Quellvergleich](evidence/renderer/sdl3-openal-pan-source-20261101.md).
- [x] Vier gemeinsame Drehungen von Quelle und Listener (Gieren, Nicken,
  Rollen und kombiniert) gegen OpenAL Basic geprüft. Der Laufzeittest
  bricht bei mehr als 0,05 dB Kanalbalance-Abweichung ab.
  [Messprotokoll](evidence/renderer/sdl3-openal-pan-listener-20261101.log).
- [x] Sechs konstante radiale Doppler-Konstellationen mit synthetischem
  440-Hz-Ton geprüft: berechneter Pitch gegen OpenAL-Loopback und tatsächlich
  erfassten SDL3-Postmix. Größte beobachtete Abweichung zur Vorhersage:
  etwa 0,002 Hz bei OpenAL und 0,007 Hz bei SDL3. Acht Unit-Testfälle
  sichern zusätzlich radiale, transversale und gemeinsame Bewegung ab.
  [Messprotokoll](evidence/renderer/sdl3-postmix-doppler-20261101.log).
- [x] Die SDL3-Loopqueue berücksichtigt den aktiven Doppler-Pitch. Der
  produktive AudioManager-Smoke bestätigt bei Geschwindigkeitswechseln eine
  Vergrößerung von 16.384 auf 121.784 Byte, fortgesetztes Queue-Nachfüllen,
  Geräte-Rebind und sauberes Stoppen. Drei Regressionstests sichern
  Zeitfenster und Speichergrenzen der Queue-Zielgröße ab.
  [Messprotokoll](evidence/renderer/sdl3-audiomanager-doppler-loop-20261101.log).
- [x] SDL3-Stimmengrenze im produktiven AudioManager mit 125 laufenden
  Loops geprüft: gleiche Priorität erhält keinen SDL3-Slot, höhere Priorität
  verdrängt genau eine bestehende SDL3-Stimme. Der OpenAL-Fallback bleibt
  verfügbar; dies belegt keine globale Begrenzung über beide Backends.
  [Laufzeitprotokoll](evidence/renderer/sdl3-voice-priority-20261101.log).
- [ ] Kontinuierliche Listener-/Quellenbewegung und Loop-Kontinuität im
  tatsächlichen Spiel hörend abnehmen. Konstante Geschwindigkeiten und
  beobachtete Queue-Füllstände beweisen keine klickfreie Audioausgabe.
- [ ] Identische PCM-, Loop- und Streamfixtures vollständig für Kategorien,
  Lautstärke, Quellenpriorisierung und Playlistwechsel vergleichen; danach
  Wiedergabe im echten Client und physische Gerätewechsel/-verluste abnehmen.
  HRTF bleibt ein eigenständiger OpenAL-Filterpfad; die SDL3-Kanalbalance
  ersetzt keine HRTF-Filterung. Die automatische Backendwahl bewahrt OpenAL
  bei aktivem HRTF. Die historischen
  [Messungen vor der Korrektur](evidence/renderer/sdl3-openal-spatial-pan-sweep-20261101.md)
  bleiben als Ausgangsbefund erhalten.

Auch die lokale `client-version.json` vor dem Gateway-Login wird über
SDL_IOStream mit .NET-Fallback gelesen.
