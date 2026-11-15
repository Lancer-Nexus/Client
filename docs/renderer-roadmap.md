# Renderer-Pipeline: Ist-Stand und Abschlussplan

Stand: 2026-10-31. Dieser Überblick beschreibt den aktuellen Client-Overlay-Stand.
Quellcode und Laufzeitnachweise bleiben maßgeblich; ein vorhandener Schalter
allein gilt nicht als Qualitäts- oder Plattformabnahme.

## Vorhandene Funktionen

| Bereich | Stand | Nachweis / Grenze |
|---|---|---|
| Freelancer-Forward-Renderer | Vorhandener OpenGL-Renderpfad mit Depth-Prepass, opaken Objekten, Sternen/Nebeln, Transparenz und AA-Auflösung. | `SystemRenderer.Draw()` und `docs/evidence/renderer/forward-pass-order-audit-20261015.md`. Der Render-Graph beschreibt Verträge; er ersetzt noch nicht alle direkten Backend-Aufrufe. |
| Normalmaps | MAT-Normalmaps und optionale Surface-Zuordnungen für Meshes und DFM; UV-Auswahl, Tangentenaufbau, Cache und Laufzeitoptionen sind vorhanden. DFM-DetailMap-Materialien wählen für skinned Vertices eine eigene Shader-Variante, binden den Bone-Matrix-Puffer und transformieren generierte Tangenten. | Viewer-A/B für Schiffe, Basen und DFM liegen unter `docs/evidence/renderer/`. Der neue DFM-DetailMap-Pfad ist gebaut, aber visuelle Laufzeitabnahme und Kosten über weitere Szenen bleiben offen. |
| Metallic/Roughness | Ergänzende Karten sind in Materialauflösung und PBR-Shader eingebunden; DFM besitzt einen skinned PBR-Pfad. PBR berücksichtigt lineare Vertex-Tints und `Oc`-Materialopazität. Ein SDL_GPU-Pixeltest prüft jetzt zusätzlich die Alpha-Ausgabe des Produktions-PBR-Shaders mit Source-over-Blending. | Kartenwirkung ist asset- und materialabhängig. Transparenzsortierung, getönte/transparente Spielmaterialien, vollständige Asset-Abdeckung und systematische Spielabnahme fehlen noch. |
| Cubemaps / Reflexion | PBR bindet GGX-vorgefilterte Specular-Cubes und cosine-konvolvierte diffuse Irradiance. DDS-Cubemaps unterstützen zusätzlich lineare DX10-RGBA16F-Daten für HDR-Werte über 1. Die drei erzeugten Umwelt-Cubes und Metadaten liegen in `Data/NAP/Surface/` und `Data/SDK/fx/SurfaceMaps.ini`. | Ein NAP-only-LancerEdit-A/B lädt `envcube_sun` als `TextureCube`; im LI-Elite-Modellcrop ändern sich 13.492/99.000 Pixel, der Hintergrund bleibt pixelidentisch. Der Effekt ist subtil. Retail-Orientierung, Materialkalibrierung und Ingame-/Hardwareabnahme bleiben offen. Siehe [HDR-Cubemap-Laufzeittest](evidence/renderer/hdr-cubemap-live-ab-20261018/README.md). |
| Legacy-Environment-Maps | Bestehende Freelancer-Cubemap-Reflexionen lassen sich unabhängig vom PBR-IBL per Einstellung oder `--render-legacy-environment-maps=on|off` umschalten. Der Standard bleibt `on`, damit ältere Materialien ihr bisheriges Verhalten behalten. | Beide Startwerte laden bis ins Intro. Der gleiche Kamera-A/B-Bildvergleich fehlt noch; externe Bildschirmaufnahmen waren in der letzten Sitzung schwarz. |
| Sonnen-Lens-Flare | Retail-`[LensFlare]`-Profile werden in `Sun` übernommen und als bildschirmorientierte Beads mit Atlas-UVs und eigenem `render_sun_lens_flare`-Schalter gerendert. Die Bead-Reihenfolge, Radiusbegrenzung, Screen-Center-Positionierung und Center-Fade stammen aus `FUN_0050f850` der Retail-EXE. StarArch-`tex_shape`-Einträge werden jetzt im Renderer registriert, damit die Flare-Atlasformen auflösbar sind. Die Sichtbarkeitshistorie wird pro Probe mit den konfigurierten Glow-Fade-Zeiten geglättet und danach separat mit den Stern-Intensitätszeiten aggregiert. | Der EW06-Sun2-NAP-only-Release-A/B bestätigt den Flare-Schalter im bekannten Off-Axis-Save. Der ursprüngliche `Ew06_robot_planet`-Okkluder-Versuch bleibt wegen `Zone_Ew06_artifacts` ungültig. Eine neue Capture-Diagnose protokolliert pro Stern aktive Proben, Trefferzahl, Sichtbarkeit und das erste getroffene Weltobjekt. Im Clear-Klon trifft nur Probe 0 den Zielstern (25 Proben aktiv, Ziel-Sichtbarkeit 0,96). In einem von vier Schiff-Captures trifft zusätzlich Probe 19 den Nomaden `spacepop_…_2_1` rund 14 Einheiten neben der Sonnenachse; die Ziel-Sichtbarkeit sinkt auf 0,92. Damit ist ein physischer Schiffstreffer im Client-Probenpfad nachgewiesen. Zwei weitere NAP-Varianten mit enger platzierter Zone beziehungsweise Dichte/Maximalgröße 16 verbesserten die Quote nicht (2/4 und 1/4 Treffer; beobachtet wurden weiterhin vier Schiffe). Ein deterministischer NAP-Solar-Kollider trifft in vier Läufen stabil 13 von 25 Proben; die Ziel-Sichtbarkeit sinkt auf 0,48 und der Retail-Radiusfaktor auf 0,7296. Damit ist partielle physische Probeabdeckung reproduziert. Der große Pixelunterschied enthält jedoch die sichtbare Mondscheibe und beweist keine Flare-Bildparität. NPC-Schiff-Formationen bleiben zufällig; Stern-Selbsttreffer-Semantik, Retail-Kandidatenfilter, Atlas-Ausrichtung und sekundäre Ringhistorie bleiben offen. Siehe [Lens-Flare-Audit](evidence/renderer/lens-flare-retail-audit-20261020.md), [Runtime-Toggle](evidence/renderer/lens-flare-runtime-toggle-20261025.md), [Per-Probe-Sichtbarkeitshistorie](evidence/renderer/sun-lens-flare-per-probe-history-20261025.md) und [NAP-Okkluder-Versuch](evidence/renderer/sun-probe-occluder-nap-20261025.md). |
| HDR und Tonemapping | Linearisiertes Scene-Target, ACES-Tonemapping, linearisierte PBR-Albedo-/Licht-/Emissionswerte und exakte sRGB-Ausgabe im PBR-LDR-Pfad. System- und Nebel-Clearfarben werden ebenfalls vor dem HDR-Clear linearisiert; LDR bleibt unverändert. Ein Source-Audit hat alle 19 Ingame-Fragmentshader und den Postprocess-Ausgang geprüft; 2 Farbraum- und 21 Ambientlicht-Regressionstests bestehen. | Retail-Farbannahmen, visuelle Gleichheit zwischen Legacy/PBR, transparente Effekte, Fog und zusammengesetzte Ingame-Szenen brauchen weiterhin feste Bildvergleiche, Original-Client-Referenz und Hardware-GPU-Abnahme. HDR/LDR-Vergleiche: `docs/evidence/renderer/postprocess-four-mode-ab-20261017/` und der same-session-Hi02-Lauf `docs/evidence/renderer/hdr-ldr-hi02-live-ab-20261018/`; letzterer zeigt in dieser Legacy-Szene nur geringe Pixelabweichung und ersetzt keine Material-/Emissions-Referenz. Shaderaudit: `docs/evidence/renderer/hdr-shader-color-contract-audit-20261018.md`; Clear-Farbvertrag: `docs/evidence/renderer/hdr-clear-color-contract-20261018.md`. |
| Bloom | HDR-Extraktion mittelt jetzt ein vollständiges 4×4-Quellfenster in Viertelauflösung; aufrundende Zielmaße behalten Randpixel bei ungeraden Fenstergrößen. Basis-, mittlere und breite Blur-Stufen sowie Schwelle, Radius, Auflösung und Kernel sind konfigurierbar. | Die Extraktion beseitigt das bisherige Unterabtasten der zentralen vier Texel. Der Code führt alle drei Stufen aus. NAP-only M01A-Läufe am 19.10. vergleichen Bloom ein/aus und schalten in einem dritten Lauf zusätzlich Partikeleffekte aus. Der große Ring verschwindet mit den Explosionspartikeln; NAP-Fuse- und ALE-Daten verknüpfen ihn mit dem `planetflare`-Flashbang der Freeport-7-Explosion und grenzen ihn von Bloom ab. Die bewegten Frames sind nicht pixelgenau, die einzelne Flashbang-Instanz bleibt offen. Siehe [`NAP M01A Bloom-/Partikelmatrix`](evidence/renderer/nap-full-runtime-20261019/README.md). GPU-Kosten bleiben offen. |
| Blur außerhalb von Bloom | ALE-Motion-Blur ist für entsprechend markierte Partikel implementiert: Der Partikelshader richtet sie an der Bewegungsrichtung aus und streckt sie. Separat davon blenden Soft Particles an Szenentiefe Partikelquads und ALE-Beamstreifen aus. | ALE-Motion-Blur ist lokales Partikelstrecken, keine kameraweite Bewegungsunschärfe. Soft-Particle-Depth-Fade ist jetzt auch an `BeamsBuffer`/`ProjectileMaterial` für prozedurale Waffen-Beams angebunden (Patch 2613). Ein gezielter NAP-Capture zeigt zwei Strahlen bis zur Planetenkante. Der OFF/ON-Vergleich bei Distanz 2 ist visuell nahezu gleich; Distanz 20 zeigt mögliche Abschwächung, aber wechselnde Weltpopulationen verhindern eine sichere Zuordnung. Kameraweite Motion Blur mit Bewegungsvektoren, Tiefenschärfe, UI-Blur und Cutscene-Radialblur sind weiterhin nicht implementiert; siehe `docs/graphics-implementation-plan.md` (P7/P8 und HDR/Bloom-Abschnitt) sowie [Soft-Particle-/Beam-Audit](evidence/renderer/soft-particle-atka-burn-ab-20261026/README.md). |
| Partikelpfad | `ParticleBuffer.RemoveAt` verschiebt beim Entfernen die kürzere Seite des Ringpuffers und bewahrt dabei die Reihenfolge. Basic-, orientierte, rechteckige und Perp-Partikel überspringen jetzt CPU-Arbeit für Alpha-Werte bis `ParticleEffectPool.MinimumVisibleAlpha`; bei Perp-Partikeln wird zuerst die akkumulierte Orientierung aktualisiert. | `AddParticle` verwirft dieselben Alpha-Werte, daher ändern sich weder sichtbare Geometrie noch Blend-Reihenfolge. Wie häufig der Fall auftritt und welchen Framezeitgewinn er bringt, ist noch nicht gemessen. Beam-Punkte bleiben unverändert, da ihr Entfernen die Beam-Topologie verändern könnte. |
| Projektil-Effekt-Culling | `ProjectileRenderer` prüft den Partikeleffekt nach der Simulation gegen die aktuelle Kamerafrustum und lässt Simulation, Beams und Effektlichter weiterlaufen. Für Effekte ohne statischen Radius berechnet `ParticleEffectInstance` einen konservativen Radius aus den aktuell lebenden Billboards, Rechtecken, Beam-Punkten und verschachtelten Partikeleffekten. Quadratische Distanzschranken überspringen Partikel, die den bisherigen Maximalradius sicher nicht erweitern; Motion-Blur-Partikel verwenden dafür eine konservative Cauchy-Schwarz-Schranke. Profil-CSV-Zähler unterscheiden geprüfte Effekte, verfügbare Bounds und verworfene Draws. | Ein NAP-only-Hi02-Capture belegt 5.954 verfügbare Bounds und 977 übersprungene Effektinstanzen in 300 Frames; ohne dynamische Bounds waren es null. Drawcall- und GPU-Zeit-p50 sanken im zweiten Lauf, aber bewegte Szene und Projektilverlauf waren nicht fixiert und FPS-p50 änderte sich nicht. Daraus folgt kein Performancegewinn. Die CPU-Arithmetik wurde reduziert, der Laufzeitgewinn ist noch nicht kontrolliert gemessen. Unbekannte Appearance-Typen, ungültige Werte und mehr als 16 Verschachtelungsebenen deaktivieren das Culling sicher. Eine visuelle Prüfung mit fester Kamera und eine kontrollierte Vorher-/Nachher-Leistungsmessung bleiben offen. Siehe [Projectile-effect culling live profile](evidence/renderer/projectile-effect-culling-live-20261020/README.md). |
| Transparente Draw-Commands | Transparent-Commands und Sortierindizes wachsen bei Bedarf geometrisch über die bisherige 16.384-Grenze hinaus; beide Arrays behalten dieselbe Kapazität. Der Sortiervergleich wird pro CommandBuffer wiederverwendet und nach einer Puffervergrößerung auf das neue Array umgestellt. Leere Queues werden ohne Sortieraufruf übersprungen. | Unit-Tests prüfen geometrisches Wachstum und fügen 16.385 Commands ein; derselbe Test sortiert die leere und anschließend vergrößerte Queue. Dichte Ingame-Szenen müssen die höhere Kapazität, ihren Speicherbedarf und die FPS-Wirkung der geringeren Allokationen noch prüfen. |
| Objektlicht-Bindung | `RenderHelpers.ApplyLights` übergibt die nach Priorität ausgewählten Quellindizes kompakt. `RenderMaterial.SetLights` verarbeitet so direkt höchstens acht Lichtindizes pro Materialdraw statt bis zu 128 Frame-Einträge erneut zu durchsuchen; manuell gebaute Lighting-Werte behalten den Bitset-Fallback. | Auswahl-/Bitset-Übereinstimmung ist im `TransientLightTests`-Pfad geprüft. Der CPU- und FPS-Gewinn muss mit derselben festen Szene vor/nach der Änderung gemessen werden. |
| LOD-/Modell-Culling | Die größte Archetyp- oder Mesh-LOD-Distanz wird ohne LINQ-Iteratoren ermittelt und pro Renderer gecacht, bis sich Modell oder Override-Array ändern. Leere Modelldistanzen blenden das Modell nicht mehr fälschlich aus; Mesh-eigene LOD-Distanzen aktivieren den frühen Distanz-Cull auch ohne Archetypwerte. | Vermeidet wiederholte Scans aller Modellteile im frühen Draw-Cull und erhält gültige Mesh-LODs. Der tatsächliche CPU-/FPS-Gewinn muss in festen Schiff-, Stations- und Asteroiden-Szenen gemessen werden. |
| Asteroidenfeld-Culling | Asteroidenwürfel und Billboards vergleichen ihre quadrierten Distanzen gegen die jeweiligen Reichweiten; die innere Kandidatenprüfung vermeidet damit wiederholte Quadratwurzeln. | Der Cull-Grenzwert bleibt mathematisch äquivalent für endliche, nichtnegative Reichweiten. Der CPU-Gewinn und Sichtbarkeit an Grenzfällen müssen in dichten NAP-Asteroidenfeldern gemessen werden. |
| Asteroidenfeld-Puffer | Kandidatenpuffer für dynamische Billboards und Asteroidenwürfel wachsen vor dem Einfügen, wenn ein dichtes Feld die bisherige Standardkapazität überschreitet. | Verhindert Indexfehler bei größeren Feldern; Billboard-Endausgabe bleibt weiterhin auf die konfigurierte Zahl begrenzt und nach Distanz sortiert. Speicherkosten bei Extremfeldern müssen noch gemessen werden. |
| Asteroidenfeld-Culling | Ausschlusszonen werden ohne LINQ-Iterator geprüft; die Cube-Oberflächenentfernung wird einmal je Cube berechnet. Vor der Wiederverwendung gemeinsamer Cull-Puffer wartet `Update` auf Aufgaben eines vorherigen Fixed-Updates. | Entfernt pro Kandidat Iterator-Allokationen und wiederholte Quadratwurzeln; verhindert parallele Schreibzugriffe, wenn mehrere Fixed-Updates vor `Draw` laufen. FPS-Wirkung und Grenzsichtbarkeit brauchen weiterhin ein festes Asteroidenfeld-Profil. |
| Temporäre Effekte | `SystemRenderer.SpawnTempFx` reiht keine fehlenden ParticleEffects ein; `ParticleEffectRenderer(null)` gilt sofort als beendet und bleibt auch nach `Restart()` beendet. Der Partikel-Cull verwendet die vorhandene vorberechnete Distanzkonstante statt `Math.Pow` pro Effekt und Frame. Kurzlebige Effektlichter akkumulieren nur endliche Framezeiten und sättigen ihr Animationsalter, bevor es nicht-endlich werden kann. Über `SpawnTempFx` erzeugte Partikeleffekte simulieren außerhalb der Distanzgrenze weiter und können regulär auslaufen; dauerhafte Effekte bleiben gecullt. Verschachtelte Partikel-Lebenseffekte verwenden wiederverwendete IDsammlungen und entfernen beendete Kind-Effekte ohne HashSet- und LINQ-Array-Allokationen pro Update. | Regressionstests decken Null-Effekt-Lebenszyklus, Kind-Effekt-Ende und die Wiederverwendung der IDsammlung ab. Fehlende oder nicht auflösbare ALE-Effekte bleiben als mögliche Ursache unsichtbarer Einzel-Explosionen gesondert zu diagnostizieren. |
| Antialiasing | SMAA-Pässe und MSAA-Auflösung; OpenGL und SDL_GPU/Vulkan bestehen matched-LDR für Low/Medium/High/Ultra bei 96×64 und 128×80 einschließlich Textur- und Rich-Text-Proben. Die backendabhängige UV-Orientierung wird nun konsistent in Edge-Erkennung, Weight-Berechnung und Nachbarschaftsblendung verwendet. | Alle vier Presets liefern im synthetischen Diagonalband 46 gemischte Pixel auf beiden Backends. Die finalen Edge-Region-Hashes sind nicht bytegleich; eine Bildabnahme mit Retail-Szenen fehlt. Vulkan-Resize ist intermittierend. X11-Minimize/Restore, weitere Treiber, wiederholte Lifecycle-Zyklen und Fehler-Injektion bleiben offen. Siehe [SMAA-Qualitätsmatrix](evidence/renderer/smaa-quality-modes-20261101/README.md) und [OpenGL-SMAA-Fix](evidence/renderer/smaa-opengl-presentation-fix-20261101.md). |
| GPU-Subpass-Abbruch | Postprocess-, Bloom-, SMAA-, SSAO- und MSAA-Subpasses melden `Begin`, `End` oder `Abort`. Nur ein erfolgreich beendeter Subpass veröffentlicht seine geschriebenen Ressourcen für nachfolgende Pässe. | Zwei Regressionstests prüfen, dass abgebrochene Ausgaben nicht verfügbar werden und erfolgreiche Ausgaben weitergereicht werden. Fehler-Injektion im nativen Backend bleibt offen. Siehe Patch `2407-render-subpass-abort-contract.patch`. |
| Nomad-Gradient | Der HLSL-Shader begrenzt den View-/Normal-Dot-Product wie der frühere LibreLancer-Shader auf `[0, 1]` und bindet MAT-`BtSampler` als Legacy-Facing-Gradient; `NtSampler` bleibt Rückfall, falls BT fehlt. | Auswahlfälle sind regressionsgeprüft und der Shader wird im Release-Build kompiliert. Gezielter Nomad-Schiff-A/B mit Retail-NAP-Daten und Hardware-GPU steht aus. Quellvergleich: `docs/evidence/renderer/nomad-gradient-legacy-parity-20261018.md`. |
| GPU-Readback | Asynchrones OpenGL-Textur-Readback verwendet PBO und Fence. Synchron liest Desktop-GL die angeforderte Mip-Ebene mit `glGetTexImage` und kopiert die Region in den Zielbereich; GLES verwendet ein temporäres FBO und `ReadPixels`. Pack-Alignment und PBO-Bindung werden wiederhergestellt. | Ein Release-Runtime-Probe mit Mip 1, Teilrechteck und Zieloffset besteht auf Mesa/OpenGL mit Intel HD 4600. Komprimierte Formate werden ausdrücklich abgelehnt. GLES-Lauf, Fehler-Injektion und Editor-Export bleiben offen. Siehe `docs/evidence/renderer/gl-texture-readback-smoke-20261018.md` und `docs/evidence/renderer/gl-texture-async-readback-lifecycle-20261018/`. |
| Postprocess-Lifecycle | Postprocess-Pässe werden in umgekehrter Ausführungsreihenfolge entsorgt; bei einem Fehler läuft die Freigabe aller übrigen Pässe weiter. Der Plan ist idempotent entsorgbar und meldet Fehler gebündelt. | Regressionstests decken Reihenfolge, Fehlerfortsetzung und wiederholtes Dispose ab. Fehler im eigentlichen Backend-Ressourcenfreigabepfad und Kontextverlust sind weiter offen. |
| Systemrenderer-Lifecycle | `SystemRenderer.Dispose()` versucht die Freigabe aller Frame-/Effekt-/Target-Ressourcen und GPU-Timerabfragen auch dann, wenn einzelne Freigaben fehlschlagen; Fehler werden gebündelt. Wiederholtes Dispose ist wirkungslos. | Fehlerfortsetzung der allgemeinen Bereinigungsroutine ist unit-getestet. Native GL-Fehlerinjektion und Kontextverlust bleiben offen. Siehe `docs/evidence/renderer/system-renderer-cleanup-20261018/`. |
| RenderContext-Lifecycle | SDL2/SDL3 geben den RenderContext vor dem nativen Kontextabbau frei. Nach Abschluss der GPU-Fences werden Shader, SMAA-Texturen, Fullscreen- und Renderer2D-Puffer, Font-Texturen sowie der unmanaged 2D-Pool auch bei Einzel-Fehlern bereinigt. GPU-Retirement verwirft jetzt außerdem verspätete Fence-Callbacks aus einem fehlgeschlagenen Submissionversuch, damit ein später Retry keine bereits erneuteingereihten Ressourcen doppelt freigibt. | Headless-Regression prüft Fence-Drain, Retry, verspätete Callbacks, Wiederholbarkeit und bekannte Kontext-Ressourcen. GL-native Fence-Fehlerpfade und Kontextverlust bleiben offen. Siehe `docs/evidence/renderer/render-context-shutdown-20261018/` und Patch 2714. |
| Shader-Cache über Context-Wechsel | Built-in-Shaderbündel werden je `RenderContext` neu bezogen; `AsteroidBandMaterial` hält keinen globalen Shaderverweis mehr. | Headless-Regression prüft den Wechsel nach dem Schließen des ersten Shader-Scopes. Native GL-Kontextverlust- und Gerätewechselabnahme bleiben offen. Siehe `docs/evidence/renderer/render-context-shader-cache-20261018.md`. |
| Shader-Kompilierung | Alle 26 Shader-Bundles und die definierten Feature-Permutationen kompilieren mit dem im Repository enthaltenen DXC; der Release-Build vom 19.10. bindet zusätzlich den skinned DFM-DetailMap-Shader ein. Der SDL_GPU/Vulkan-Pipeline-Audit erstellte alle 3.495 Produktionspipelines. | Shader- und Pipeline-Erstellung sind belegt, nicht das Zeichnen realer Assets auf unterstützten Treibern. Der Haswell-Vulkan-Treiber meldet unvollständige Unterstützung. Siehe [Pipeline-Audit 2026-10-19](evidence/renderer/sdl-gpu-production-pipeline-audit-20261019.md). |
| Dynamische Lichter und Schatten | Persistente und kurzlebige Lichter werden priorisiert; `lgt_effect`-Lichter von fliegenden Projektilen folgen nun dem Projektilalter und seiner Position. Ein ausgewähltes Richtungslicht läuft durch Shadow-Map-Pass und 3×3-PCF. Alpha-Test-Texturen werden auch in PBR-Depth-/Shadow-Pässen anhand eines Material-Uniforms ausgeschnitten; blendtransparente Materialien werfen keine Schatten. Lichtprojektion ist im Licht-XY-Raum verankert und texelgesnappt; Mesh-Cullingradien berücksichtigen `RenderScale`. Der Shadow-Frustum-Fit hält seine acht Ecken in einem Stack-Puffer statt pro Frame ein Array zu allozieren. Die Frame-Lichtaufnahme verwirft jetzt zusätzlich nicht-endliche Positionen, Richtungen, Farben, Attenuation- und Projektionsparameter, bevor Priorisierung oder Shaderbindung sie verwenden. | Unit-Tests decken Lichtkurvenzeit, Position, Gruppe und ungültige Radien für Projektil-Lichter ab. Hi02 belegt Pass, Lichtauswahl und Live-Schaltung auf einer OpenGL-GPU. Kamera-Fit-/Stabilitäts- und RenderScale-Radiustests bestehen. Ein NAP-only-Hi02-A/B auf Intel HD 4600 bestätigt den aktiven Pass bei Bias 0 und 0,02; der Hull-Unterschied ist subtil und kalibriert keinen empfohlenen Wert. Ein NAP-only-M01A-Lauf mit unveränderten Retail-Effekt- und LightAnim-Daten führte den Zerstörungstrigger mit transienten Effektlichtern an und aus aus; der Ship-Explosionseffekt blieb in beiden Läufen sichtbar. Die Frames sind wegen unterschiedlicher Kameraphase nicht pixelgenau vergleichbar. Retail-Lichtbeitrag und Farbe sind damit noch nicht kalibriert. Waffenfeuer-/Projektillichter, Offscreen-Caster, weitere Materialien/Szenen und GPU-Kosten bleiben offen. Siehe [Retail-Explosion transient lights](evidence/renderer/retail-explosion-transient-light-20261020/README.md). Siehe `docs/evidence/renderer/shadow-map-hi02-live-toggle-20261017/`, `docs/evidence/renderer/shadow-camera-stability-20261018.md` und `docs/evidence/renderer/scaled-model-culling-20261018.md`. |
| Diagnose | CPU-Framezeitprofile trennen nun Simulation-Update von Draw plus GPU-Submit; asynchrone OpenGL-GPU-Passzeiten, Bloom-/Shadow-Passzeiten, Ziel-/Speicherschätzungen und CSV-Ausgabe sind ebenfalls enthalten. Environment-Cubemaps mit mehreren Catalog-Aliasen werden im geschätzten GPU-Texturspeicher nur einmal gezählt und bei Bereinigung auch nur einmal freigegeben. Fehlende nullable GPU-Timer-Handles werden beim Polling übersprungen; das Abschalten des Profilings nutzt denselben fehlerfortsetzenden Freigabepfad wie der Systemrenderer-Lifecycle. | Fokustests prüfen fehlende und erfolgreiche Timer-Samples sowie Cleanup-Fehlerfortsetzung. Langzeitprofile und plattformübergreifende Vergleichsbaselines fehlen. Einzelne asynchrone Samples sind keine FPS-Baseline. |

Der Null-Lichtpfad ist mit `RenderLightingTests.SetLightsAcceptsAmbientOnlyLightingWithoutSourceOwner` direkt abgesichert: Ambient-Beleuchtung ohne `SourceLighting`-Besitzer muss gültig bleiben. Der NAP-only-Intro-Smoke in [Intro-Licht-Smoke](evidence/renderer/dynamic-lighting-intro-smoke-20261018/README.md) erreichte FP7 mit dynamischer Beleuchtung an und aus ohne Renderer-Ausnahme. Die visuellen Unterschiede zeigen, dass deaktivierte dynamische Beleuchtung das Intro deutlich abdunkelt; abschließende Kalibrierung und Hardware-Performance sind offen.

## Neueste Ingame-Beobachtung

Der NAP-only-Cityscape-Lauf vom 2026-10-18 zeigte vor dem Sky-Fix einen
schwarzen Himmel. Ursache war der Stars-/Nebula-Pass: Ohne Depth-Prepass blieb
`Less` aktiv, wodurch THN-Sphären mit Tiefenwert 1 gegen den Clear-Depth
verworfen wurden. Patch `2353-fix-sky-sphere-depth-test.patch` rendert diesen
Pass mit `LessEqual` und stellt Tiefenfunktion und Tiefenbereich danach wieder
her. Der Release-Lauf zeigt nun den blau-violetten Cityscape-Himmelsdom. Vorher-
und Nachherbild, Manifest-ID `lancer-nebula-ambient-smoke-20261018` und
NAP-Hashprüfung stehen unter
[`Sky-Sphere Depth Fix`](evidence/renderer/sky-sphere-depth-20261018/README.md).
Die Kamera war zwischen den Bildern weitergelaufen; Perspektive und Ausschnitt
sind daher nicht identisch.

Ein separater FP7-Intro-Loglauf meldet, dass `sun.sph` nicht alle sechs Seiten
enthält. Die NAP- und Retail-Dateien sind bytegleich und enthalten nur eine
Seite mit Materialname `none`; der `SphFile`-Pfad erzeugt dafür keine
Cubemap-Sphere-Geometrie. Der sichtbare Stern und Lens Glow werden separat über
`StarArch.ini` und `SunRenderer` gezeichnet. Ein früherer NAP-only A/B zeigte
eine sichtbare Lens-Glow-Schalterwirkung. Der Fade-Cull berücksichtigt jetzt den konfigurierten Lens-Glow-Radius statt nur den Sonnenscheibenradius. Der `sun.sph`-Hinweis belegt daher
keine fehlende sichtbare Sonne oder Lens-Glow-Funktion; Details stehen unter
[`Sun sphere asset and renderer path`](evidence/renderer/sun-sph-placeholder-20261018.md).
Ein deaktivierter Lens-Glow-Draw überspringt weiterhin seinen Vertexbereich, damit
nachfolgende Sun-Spines ihre eigenen Vertices verwenden. Dieser Indexpfad ist
quellseitig korrigiert und die vier Quad-Offsets sind durch
`SunRendererVertexLayoutTests` abgedeckt; ein NAP-Lauf mit einer Sonne, die
beide Effekte enthält, steht als visuelle Bestätigung noch aus.

Der NAP-only FP7-Intro-Vergleich vom 2026-10-17 zeigt im `Original`-Profil
und mit den zusätzlichen Renderfunktionen aus dieselben gesättigt blauen
Polygonflächen auf der Station. Die Flächen bleiben auch bei ausgeschalteten
Surface-Maps sichtbar; weitere Aufnahmen mit deaktivierten Schatten, Depth
Prepass und HDR entfernen sie ebenfalls nicht. Die Ursache ist damit noch
nicht isoliert. Der CMP/VMesh/MAT-Inventarlauf ordnet dem `Root`-Teil unter
anderem `padpiller2.tga`, `frontrt.TGA` und `animatedpiller2.TGA` zu;
`Building_main` verwendet unter anderem `frontrt_mdgrnd.tga` und drei
`palace*`-Materialien. Die Diffuse-Konstanten dieser Gruppen sind weiß. Das
verknüpft mögliche Quellgruppen, aber nicht die blauen Bildschirmbereiche mit
einem bestimmten CMP-Part oder Material. Eine QA-only Objektisolation ordnet
die Flächen `fp7base` (`freeport7_dmg.cmp`) und dessen CMP-Part `Root` zu:
Wird Root ausgeblendet, verschwindet die Fläche. Material-CRC-Filter reduzieren
sie bei `STADTLS2_128G` und `STADTLS1_128G`, nicht aber bei `STADTL2_256`.
Die `STADTLS1_128`-Textur ist im Mittel blaugetönt; ein Rendererfehler ist
damit nicht belegt. Triangle-/UV-Zuordnung und Retail-Bildvergleich bleiben
offen. Aufnahmen, Parserinventar und Grenzen: [`FP7 intro feature
matrix`](evidence/renderer/fp7-intro-feature-matrix-20261017/README.md).

## FP7-System: NAP-Lauf mit HDR-Optionen (2026-10-18)

Ein aktueller Debug-Client-Lauf wurde in einem isolierten Xephyr-Display mit
OpenGL 4.5/Mesa llvmpipe und dem verifizierten 14er-NAP-Manifest gestartet.
Das Spiel lud Daten und UI, betrat `FP7_system` und zeigte im pausierten Frame
Station und Nebel. HDR, Bloom, Schatten, SSAO, Sun Ambient, Lens Glow, Soft
Particles, Normalmaps, PBR-Maps, Umweltreflexionen, diffuse IBL und Legacy-
Environment-Maps waren aktiviert. Das ist ein Laufzeitbeleg für den kombinierten
Optionssatz, aber kein Einzelnachweis jeder Funktion und kein HDR/LDR-A/B.
Schwarze Randbereiche entsprechen dem expliziten THN-Letterboxing (518 px
Szenenviewport, 101 px Rand bei 1280×720); daraus ergibt sich kein bestätigter
Viewportfehler. Aufnahme und
Manifestbedingungen: [`FP7 HDR NAP runtime`](evidence/renderer/fp7-live-hdr-nap-20261018/README.md).

## HDR-Cubemap-Laufzeitstatus (2026-10-18)

`DDS.FromStream` akzeptiert für Cubemaps nun DX10 `R16G16B16A16_FLOAT` mit
einer 2D-Cube-Arrayebene. Die HalfVector4-Texturen bleiben linear; Basic- und
PBR-Shader überspringen für diese Texturen die sRGB-Decodierung. Vier headless
DDS-Regressionstests decken Mipfaces, abgeschnittene Nutzdaten und nicht
unterstützte DX10-Formate ab. Die Cubemap-Generatoroption `--hdr-cubes` erzeugt
Werte oberhalb 1 ohne LDR-Clipping.
Lancer und LancerEdit bauen mit diesem Pfad. Ein 256-Pixel-HDR-Cube belegt mit
Mips ungefähr 4,2 MB statt rund 2,1 MB für RGBA8; das Budget für gleichzeitig
resident gehaltene Cubes muss noch gemessen und begrenzt werden.

Der Surface-NAP wurde ausschließlich aus `Data/NAP/Surface/` gepackt und mit
45 Einträgen verifiziert. Ein isolierter NAP-only-LancerEdit-Lauf lud die
Freelancer-Daten und zeigte LI_ELITE im ModelViewer. Die frühere Auswahl von
`envcube_sun` im `Textured`-Modus lud erwartungsgemäß keinen Cube; der Render-Tab
führt nun direkt in den Lit-Modus und unterscheidet „noch nicht geladen“ von
einem Cube-Load-Fehler. Am 2026-10-18 bestätigte ein NAP-only-Lit-Lauf den
`envcube_sun`-Load als `TextureCube` und einen Ein/Aus-Bildunterschied auf dem
LI-ELITE-Draw. Der DDS ist DX10 RGBA16F und enthält RGB-Werte über 1. Messwerte
und Aufnahmen stehen unter
[`HDR cubemap live A/B`](evidence/renderer/hdr-cubemap-live-ab-20261018/README.md).
Die Änderung bleibt subtil; Retail-Orientierung, Materialkalibrierung und
weitere feste Ingame-Szenen sind noch abzunehmen.

## Normalmap-Qualität: BW Pygar airlock (2026-10-18)

Ein kontrollierter LancerEdit-Lit-A/B des NAP-Modells `bw_pygar_airlock.cmp`
trennte die drei sichtbaren Normalmap-Zuordnungen einzeln. Die stärkste
Streifenwirkung kam von `dig_site_18.tga` bei der ursprünglichen Stärke 1,09;
`dig_site_20.tga` bei 4,48 wirkte ebenfalls sichtbar. `dig_site_16.tga` bei
0,73 änderte in dieser Ansicht keine Pixel. Roughness-/Metallic-Maps und
PBR-Reflexionen waren aus, Modell, Kamera und Licht blieben konstant.

Der gemeinsam getestete Satz 0,73 / 0,50 / 2,00 für die drei Karten behielt
Oberflächendetails und senkte das Ein/Aus-RMSE im Viewport-Crop von 0,0441831
auf 0,0242191. Diese Stärken wurden in `Data/SDK/fx/SurfaceMaps.ini`,
`Data/NAP/Surface/fx/SurfaceMaps.ini` und den Generatorparametern übernommen.
Die Karten sind aus Diffuse-Helligkeit abgeleitete Schätzungen; die Änderung
ist eine visuelle Kalibrierung dieses Modells, kein allgemeiner Tangentenfix.
Weitere Schiffe, Basen und Spielansichten müssen noch abgenommen werden.
Messwerte, Manifest-Provenienz und Bilder: [`BW Pygar airlock Normalmap A/B`](evidence/renderer/bw-pygar-map-isolation-ab-20261018/README.md).

## Minimize/Restore und Framebuffer-Resize (2026-10-18)

Ein LancerEdit-Lauf auf SDL3/OpenGL mit Mesa llvmpipe lädt die NAP-Daten bis
`Finished loading game data`. Im reproduzierten XWayland-Test löste
`xdotool windowclose` die Ereignisse `MINIMIZED`, `OCCLUDED`, `FOCUS_LOST`,
`RESTORED` und `EXPOSED` aus; danach meldete Mesa `GL_OUT_OF_MEMORY in Resizing
framebuffer`. Es gab dabei kein `CLOSE_REQUESTED`- oder `DESTROYED`-Event für
das Hauptfenster. Deshalb ist dieser Lauf kein Beleg für einen Fehler im
normalen SDL-Fenster-Schließpfad. Ein separates, kurzlebiges SDL-Fenster wird
beim Start zerstört; der Eventhandler filtert `WINDOW_DESTROYED` nun nach der
Hauptfenster-ID, damit dieses Nebenfenster den Renderer nicht beendet.

Beim Ersetzen eines AA/HDR/SSAO-Ziels entsorgt der Renderer jetzt zuerst den
bisherigen vollständigen Zielsatz und legt danach den neuen an. Damit entfällt
die gleichzeitige GPU-Residency beider Full-Resolution-Zielsätze während Resize
und Optionswechsel. Ein neuer NAP-only-Release-Lauf mit HDR, Bloom, SSAO und
SMAA High durchlief 960×540, 1280×720, 1920×995 sowie Minimize/Restore auf
Intel HD 4600 ohne `GL_OUT_OF_MEMORY` oder Rendererfehler. Das prüft reguläre
Größenwechsel, reproduziert aber nicht den älteren `xdotool windowclose`-Ablauf;
dessen OCCLUDED-/FOCUS_LOST-Ereignisse und Hardware-GL bleiben offen. Siehe
[`Resize target reallocation runtime`](evidence/renderer/render-target-resize-release-20261018/README.md).
NAP-Paket und Log des bisherigen Laufs liegen in
`/tmp/lancer-renderer-lit-20261018/` und sind nur lokale Diagnoseartefakte.

Die SSAO-/HDR-Framebuffer-Wiederherstellung ist jetzt über injizierte
Allokationsfehler getestet. Ein Fehler beim SSAO-Tiefenziel wiederholt die
Allokation ohne SSAO; ein HDR-Fehler beim Retry wechselt zusätzlich auf LDR.
Die 32 Rendergraph-Tests und der vollständige Release-Engine-Build bestehen. Ein
Fehler des LDR/MSAA-Ziels selbst bleibt ein harter Fehler; Hardware-GL-
Fehlerinjektion und ein Lauf auf NVIDIA bleiben offen.

## OpenGL shadow depth-range runtime check (2026-10-18)

Nach Patch 2374 wurde der aktuelle Release-Client in einem NAP-only-OpenGL-Lauf
auf Intel HD Graphics 4600 gestartet. Die FP7-Intro-Szene erreichte den
Systemrenderer; das Debug-Overlay meldete einen aktiven Shadow-Map-Pass mit
`0,210 ms`. Damit ist die OpenGL-Ausführung nach dem expliziten
Clip-Tiefenvertrag bestätigt. Der Lauf ist keine feste Vorher/Nachher-Aufnahme
und bewertet weder Schattenqualität noch Lichtauswahl oder FPS. Manifest,
Archivprüfungen, Logauszug und Screenshot stehen unter
[`OpenGL shadow depth-range runtime check`](evidence/renderer/opengl-shadow-depth-contract-20261018/README.md).

## Offene Renderer-Arbeiten

1. **Farbvertrag abschließen.** Legacy-Albedo, diffuse Materialfarben, Vertexfarben,
   Emission, Fog, Partikel, transparente Effekte und Clear-Farben je Pfad
   eindeutig als sRGB-Eingabe oder lineare Größe behandeln. Beleuchtung und
   Blending im HDR-Ziel müssen konsistent linear erfolgen; LDR muss unverändert
   als Rückfallprofil erhalten bleiben.
   Patch 2433 behebt eine dabei gefundene doppelte sRGB-Linearisierung im HDR-
   Pfad von `IllumDetailMapMaterial`: `ApplyPixelLighting` konvertierte den
   Diffuse-Sample bereits; für die Illumination-Mischung wird jetzt eine eigene
   lineare Kopie benutzt. Der LDR-Pfad bleibt unverändert. Die vollständige
   Farbvertrag-Abnahme mit Material-, Alpha- und Clear-Fixtures bleibt offen.
   Patch 2473 stellt die CPU-seitige sRGB-EOTF/OETF als gemeinsame
   Renderhilfen bereit und prüft Transfer, Breakpoints, Werte über 1.0 sowie
   unverändertes Alpha. Zusammen mit den vorhandenen Clear-Tests bestehen jetzt
   alle 10 `RendererColorSpaceTests`. Am 23.10. bestehen außerdem die
   Produktions-PBR-Pixel-Smokes auf SDL_GPU/Vulkan: der GPU-Readback prüft den
   opaken Fixture-Ausgang, Source-over mit 50%-Opacity (Luma 241/120) und den
   Spotlight-Ausgang (In-Cone/Off-Cone-Luma 241/0). SDL protokolliert dabei
   keine konkrete Adapter-ID; der Test belegt den SDL_GPU-Vulkan-Ausführungspfad,
   aber keine zuordenbare RTX-Messung. Ein nachfolgender Lauf mit der Steam
   Linux Runtime 4 und explizitem NVIDIA-PRIME-Offload identifiziert nun den
   Adapter als GeForce RTX 5060 Laptop GPU (Treiber 580.196.7): Produktions-
   PBR-Readback, HDR/LDR-Farbtransfer, 50%-Source-over und Spotlight-Smokes
   bestehen. Rohlogs und Hashes liegen in
   `Data/NAP/QA/renderer-color-fixtures-20261023/rtx5060-*`. Damit ist der
   SDL_GPU/Vulkan-Pixelvertrag auf dieser GPU bestätigt; die Smokes verwenden
   synthetische Fixtures und ersetzen keine realen Legacy-/Effekt-Szenen.
   Feste HDR/LDR-Bildvergleiche für reale
   Legacy-Materialien und Effekte sowie die Annahme sRGB-kodierter Retail-Farben
   bleiben offen. Der Produktions-PBR-Smoke zeichnet denselben synthetischen
   FVF3-Fixture zusätzlich in ein RGBA16F-HDR-Ziel und vergleicht dessen
   linearen GPU-Readback mit der sRGB-Dekodierung des SDR-Readbacks (RGB-Toleranz
   0,02). Auf Xephyr/Mesa-Vulkan bestand der Test mit LDR sRGB `(200, 150, 0)`
   und HDR linear `(0.5796, 0.3057, 0.0000)`. Das ist ein synthetischer
   Shader-/Target-Vertrag, keine Abnahme realer Legacy-Materialien, Effekte oder
   Ingame-Szenen. Testumfang und Grenzen:
   [Farbtransfer-Regressionen](evidence/renderer/color-space-transfer-tests-20261020.md)
   und [PBR GPU-Pixel-Fixtures](evidence/renderer/pbr-gpu-color-fixtures-20261023.md).
2. **PBR/IBL visuell abnehmen.** GGX-Prefilterung und diffuse Irradiance sind
   in Generator, NAP-Assets, Metadaten und Shaderpfad vorhanden. Cubemap-
   Orientierung, Roughness-Verlauf, Energieerhaltung, Normalstärke und fehlende
   Texturen auf Schiff, Basis, Planet und DFM mit festen Kameras vergleichen.
   Ein neuer NAP-only ModelViewer-A/B zeigt sichtbare Änderungen durch Surface-
   PBR-Maps und Normalmaps; beim neutralgrauen `envmapbasic`-Defaultcube bleiben
   Umweltreflexionen erwartungsgemäß pixelidentisch. Die Messreihe und ihre
   Grenzen stehen unter
   [`LI Elite PBR live A/B`](evidence/renderer/pbr-live-ab-nap-20261017/README.md).
   Ein Same-Session-A/B mit dem nichtgrauen HDR-`envcube_sun` bestätigt, dass
   Cube-Load und Reflexionsschalter den LI-ELITE-Produktionsdraw beeinflussen;
   die mittlere Bildabweichung bleibt gering. Reflexionsstärke,
   Materialkalibrierung und feste Ingame-Szenen sind deshalb weiterhin offen.
   Messwerte stehen in den Berichten zu [LI Elite PBR](evidence/renderer/pbr-live-ab-nap-20261017/README.md)
   und [HDR cubemap live A/B](evidence/renderer/hdr-cubemap-live-ab-20261018/README.md).
   Ein NAP-only ModelViewer-Lauf prüft jetzt auch den DFM-Materialpfad: das
   Aktivieren der normalen Surface-Map ändert 4,02 % der modellnahen Crop-Pixel;
   Roughness-/Metallic-Maps ändern danach weitere 6,79 %. Die QA-Zuordnung nutzt
   mangels Charakterkarten eine LI-Schiffshüllen-Map auf dem Anzug und belegt
   daher nur das Laden und die Wirkung der DFM-Maps, nicht deren Qualität.
   Charaktergerechte Karten und feste Ingame-DFM-Szenen bleiben offen. Siehe
   [DFM Surface-map runtime A/B](evidence/renderer/dfm-surface-map-nap-20261019/README.md).
   Ein zusätzlicher SDL_GPU/Vulkan-Lauf auf RTX 5060 zeichnet einen skinned
   DFM mit den Produktions-PBR-Varianten; die aus `Data/NAP/` geladenen Surface-
   Maps ändern die GPU-Readbacks. Da dafür eine Schiffshüllen-Map auf dem
   Charaktermodell lag, ist das ein Pfadnachweis und keine Qualitätsabnahme.
   Details und Grenzen:
   [SDL_GPU DFM NAP-Probe](evidence/renderer/dfm-sdl-gpu-nap-20261023.md).
   Ein fester SDL_GPU/Vulkan-Draw auf der RTX 5060 lädt außerdem den realen
   Bretonia-Elite-CMP/MAT samt NAP-Diffuse-, Normal-, Roughness- und
   Metallic-Texturen. Surface-Maps-on/off änderten 44.311 Pixel bei RGB-RMSE
   42,32; beide Läufe deckten alle vier VMesh-Probes ab. Das bestätigt den
   realen Mesh-/Material-/Texture-Pfad auf dieser GPU, ersetzt aber keine
   vollständige Ingame-Szene oder Retail-Kalibrierung. Siehe
   [Bretonia-Elite SDL_GPU NAP A/B auf RTX 5060](evidence/renderer/br-elite-sdl-gpu-nap-rtx5060-20261023.md).
   Beim PBR-Spotlichtpfad ergab der Shadervergleich einen Vorzeichenfehler:
   `surfaceToLight` zeigt vom Fragment zur Lichtquelle, während
   `Lights[i].Direction` die Lichtlaufrichtung angibt. Der Spotkegel nutzt wie
   im Legacy-Pfad `dot(surfaceToLight, -Direction)`, eine zusätzliche Prüfung
   `dot(normal, Direction)` hatte aber genau die zum Licht gerichteten Flächen
   ausgeschlossen. Patch 2488 entfernt diese widersprüchliche Prüfung; die
   BRDF verwirft weiterhin Flächen mit `NdotL <= 0`. Die Shaderkompilierung ist
   geprüft. Ein repräsentativer Lauf mit einer sichtbaren `LightKind.Spotlight`-
   Szene bleibt offen.
   Derselbe Vorzeichenfehler bestand im Legacy-Pixelpfad: dessen zusätzliche
   `dot(normal, Direction)`-Prüfung schaltete die Lichtattenuation für die dem
   Spotlight zugewandte Fläche ab. Sie wurde entfernt; Kegeltest und
   diffuse `NdotL`-Berechnung bestimmen nun unabhängig voneinander Kegel- und
   Flächenbeleuchtung. Der SDL_GPU-Smoke zeichnet jetzt auch die eingebettete
   Produktionsvariante `Basic_FVF`: Vulkan/Lavapipe liefert für In-Cone/Off-Cone
   Luma 357/0 bei Alpha 255. Das bestätigt den synthetischen Legacy-Pixelpfad,
   aber noch nicht `BasicMaterial`-Uniformbindung in einer Freelancer-Szene.
   Eine sichtbare Ingame-Spotlight-Szene bleibt offen. Messlauf und Grenzen:
   [Legacy-Spotlight-GPU-Readback](evidence/renderer/legacy-spotlight-gpu-readback-20261101.md).
3. **Schattenqualität abnehmen.** Der dominante Richtungslichtpfad einschließlich
   Shadow-Target, Frustum-Culling und 3×3-PCF ist integriert. `render_shadow_bias`
   (0 bis 0,02; Standard 0,0015) ist jetzt als INI-Wert und
   `--render-shadow-bias`-Startparameter einstellbar. INI-Serialisierung und
   Copy/Apply erhalten den Wert; die Laufzeitvalidierung weist Werte außerhalb
   dieses Bereichs zurück. Das ermöglicht reproduzierbare Kalibrierungen, ersetzt
   aber keine Szenenabnahme. Ein erster NAP-only-Hi02-Vergleich auf Intel HD 4600
   bestätigt den aktiven Schattenpass bei Bias 0 und 0,02; die Aufnahmen und
   Messgrenzen stehen unter [Hi02 Shadow-Bias A/B](evidence/renderer/shadow-camera-hi02-bias-20261018/README.md).
   Bias-Kalibrierung, Caster-Abdeckung,
   Alphamaterialien, Detailflimmern und GPU-Kosten in festen Schiffs-/Basisszenen
   vergleichen; Cascades und weitere Schattenlichter bleiben Erweiterungen.
   Patch 2551 fixes an OpenGL binding-order bug where lower material slots
   overwrote the high-water mark after the shadow atlas had been assigned to
   slot 6, so the atlas could be omitted from state application. The same-session
   receiver diagnostic now matches 90.9% of 4,582 sampled station pixels to the
   depth-atlas readback within 0.02 on Mesa. A fresh NAP-only RTX 5060 run after
   the fix reports an active `System_LIGHT` map with 988 depth draws (12 alpha-test)
   and a station ROI ON/OFF change of 1,839 pixels versus 637 between repeated
   ON frames. This confirms a visible shadow contribution on NVIDIA; the captures
   still move slightly, so they do not calibrate quality or bias. Remaining work
   is static-scene bias/caster quality, additional materials/scenes, and GPU-cost
   profiling; Cascades and further shadow lights remain extensions. See
   [OpenGL shadow texture-slot binding](evidence/renderer/opengl-shadow-texture-slot-binding-20261024.md)
   and [SDL_GPU production PBR alpha-shadow smoke](evidence/renderer/sdl-gpu-pbr-alpha-cutout-shadow-smoke-20261023.md).
   Die vorhandene Hi02-Leistungsmessung auf Intel HD 4600 erreichte bei
   1280×720 einen Median von 99,44 FPS mit aktivierten Renderoptionen;
   der Debug-Profiler war dabei eingeschaltet. Sie ist Diagnosematerial,
   keine Release-Baseline. Für die kommende RTX-5060-Umgebung gelten die
   kontrollierten Profile und Messgrenzen aus [Performance-Abnahmematrix]
   (evidence/renderer/performance-acceptance-matrix-20261018.md).
### Späteres TODO: adaptive Schiffsschutzblasen

Der Retail-Datensatz enthält bereits `shield_link`-Verweise auf Schiffen und
`shield_hit_effects`-Schwellen 0/100/500 in den Schilddefinitionen. Der Client
aktiviert/deaktiviert den verknüpften Schild-Hardpoint mit dem Schildstatus und
parst die Trefferstufen; im aktuellen Quelltext ist noch kein Verbraucher für
`ShieldHitEffects` auffindbar. Der Hardpoint-/Kollisionspfad belegt keine
sichtbare Energiekugel. REA-Literaltraces auf Retail `Freelancer.exe`
(SHA-256 `ea4cb797acb1a31a7841f67200fb022a056af4df7b2f7216f8ae6424cb6d1fe9`)
mit den Suchanfragen „shield hit shield bubble shield impact shield low shield
recharge“, „shield impact effect shield bubble“ und „shield strength shield
health“ lieferten keine definierten String-/Prozedurtreffer (Evidenz
`ev_ddec6d966f47eb4a428dc4a19eabc7792f58478f97cd0c907e70dad2dbc4da6f`,
`ev_3d3decdb082b76d605019d67b859a9cebd685486183c48af2fee3588de62fe46`,
`ev_0f076dc0c2c9f902e5a0e9645ec8e603ce65d4c21aa2f4b856ba0e0d2385ba19`).
Das ist ein begrenzter negativer String-/Prozedur-Befund und kein Beweis, dass
Retail keine Schildvisuals hat. Die Retail-`server.dll` (SHA-256
`9f4c1ebdcdb4784cbe21e4dd419592e669653bde63835ada41bf9dec947abbd8`)
enthält „Implement me! Linked shield damage!“; ein Ghidra-Xref führt von
`0x6ddadb2` in einen nicht klassifizierten Codeblock. Die Instruktionen prüfen
einen Wert gegen `0x100` und führen in diesem Zweig den Logaufruf aus. Das ist
ein Hinweis auf einen nicht implementierten Retail-Pfad für verknüpften
Schildschaden, aber wegen fehlender Funktionsgrenze keine vollständige
Funktionsrekonstruktion (Evidenz `ev_6809c4cdec8ec501607501ffe77f99ca6b47effd91b693975b649637fedeefd1`,
`ev_b9f464731ab84560c60f528b40266fd8f0589e93014a535c31e871225cea959c`,
`ev_432ddf79557029367ba8d2bea699167a112a49394aebf96f48db1dab1cbf02b4`).
Die genaue Auswahlbedingung für `shield_hit_effects` und die sichtbaren Retail-
Treffereffekte müssen weiterhin an Assets oder in einem kontrollierten
Retail-Lauf nachvollzogen werden.
Die C#-Schemaebene parst die Trefferstufen. Projektilkollisionen werden auf
Clients lokal vorhergesagt, während der Server den Schaden anwendet und den
Schildstand periodisch repliziert. Ein lokaler Effekt kann daher nahe der
Schildentladung vom autoritativen Ergebnis abweichen. Die Retail-Schwellenregel
ist ebenfalls noch nicht durch einen kontrollierten Lauf bestätigt; vor einer
paritätsgetreuen Implementierung sind Schwellenverhalten und Trefferabgleich zu
messen. Details: [Shield hit effects parity](evidence/renderer/shield-hit-effects-parity-20261024.md).

Das spätere, noch nicht umgesetzte Design soll den Schild zusätzlich als
energieabhängige, annähernd kugelförmige Blase sichtbar machen: Bei vollem
Schild bleibt die Hülle unsichtbar; bei Treffern erscheint am Einschlag ein
kurzer bläulicher Impuls. Mit sinkender Schildenergie wird die Hülle schwächer
und kann sich bei kritischem Ladestand rötlich verfärben. Größe und Form sollen
sich am Schiff orientieren. Große Schiffe wie die Osiris sollen eine größere
Schutzhülle bereitstellen, in der verbündete Schiffe Schutz finden können. Zu
klären sind dabei Reichweite, Trefferzuordnung für Schiffe innerhalb der Hülle,
Priorität zwischen eigenem und verbündetem Schild sowie das Verhalten beim
Aufladen oder vollständigen Verbrauch des großen Schilds.

Dies ist ein Designwunsch, noch kein bestätigtes Retail-Verhalten und keine
fertige Spezifikation. Vor einer Implementierung sind Retail-Treffereffekte,
Schildshader, Energie-/Schadenspfad und Multiplayer-Synchronisierung zu
vergleichen. Akzeptanzkriterien und kontrollierte NAP-Laufzeitbilder fehlen
noch.

### Späteres TODO: konfigurierbarer MMO-Chat

Der Chat soll später als konfigurierbares Mehrkanal-Fenster überarbeitet
werden. World-, Region-, Gilden-, Allianz-, Party- und Whisper-Nachrichten
sollen gemeinsam angezeigt und je Kanal ein- oder ausgeblendet werden können.
Farben und Hervorhebungen sollen pro Kanal beziehungsweise Nachrichtentyp
konfigurierbar sein. Noch festzulegen sind Filter/Tab-Verhalten, private
Whisper-Darstellung, Persistenz der Einstellungen, Barrierefreiheit und die
serverseitige Autorisierung der Kanäle. Das ist ein MMORPG-Produktwunsch, keine
bereits verifizierte Freelancer-Funktion.

### Späteres MMO-TODO: planetare Banken

Banken auf Planeten sollen Spielerkonten, Ein- und Auszahlungen sowie Zinsen
anbieten. Noch offen sind Kontowährung, Zinsberechnung und -intervalle,
Einzahlungs-/Abhebungslimits, Gebühren, Rundung, Offline-Zeit und Schutz vor
Ausnutzung durch Zeit-/Transferwechsel. Das Client-UI darf nur anzeigen und
Anfragen stellen; Kontostände, Zinsgutschriften und Geldbewegungen müssen
serverseitig autoritativ verarbeitet und dauerhaft gespeichert werden. Das ist
ein MMORPG-Produktwunsch und noch keine implementierte oder bestätigte
Freelancer-Funktion.

4. **Atmosphären und Effekte vervollständigen.** `AtmosphereMaterial.Fade` wird
   vom MAT-Parser bis zum Shader-Parameter weitergereicht, im Shader jedoch
   nicht verwendet. Retail-MATs setzen den Wert typischerweise auf 1,1; ein
   Retail-MAT und Binärspur sind unter
   `docs/evidence/renderer/atmosphere-fade-retail-20261017.md` dokumentiert;
   `Fade=1.1` ist bestätigt, seine Retail-Berechnung bleibt ungeklärt. Die
   Ghidra-Nachprüfung ordnet die gefundenen `Fade`-Strings nur dem separaten
   `Fade 1D Texture`-Sampler zu; sie belegt keine Verwendung des MAT-Skalars.
   Vor einer Änderung muss die tatsächliche Winkelwirkung im Retailpfad geklärt
   werden.
   Der kontrollierte IW02-NAP-Lauf bestätigt die Sonnenzone jetzt auch zur
   Laufzeit: bei 4.000 Einheiten wird das Schiff ohne Unverwundbarkeit zerstört,
   bei 5.200 bleibt es außerhalb der Zone intakt. Ein isolierter Client-Lauf
   mit Retail-Atka-Material, Retail-Texturen und Retail-Atka-Spin zeigt eine
   sichtbare Oberflächenabweichung gegenüber den HD/NAP-Daten. Die zuvor
   gemessene globale Belichtungsdrift stammte aus dem noch aktiven
   SpaceGameplay-Einblend-Fade während der Capture-Stabilisierung. Patch 2589
   wartet vor der Aufnahme auf das Fade-Ende; zwei neue Aufnahmen liegen danach
   bei Gain 1,000001 und normalisiertem MAE 0,0203. Der Fade-bedingte Drift ist
   damit behoben. Der direkte Retail-Lauf steht weiterhin an der EULA;
   AtmosphereMaterial.Fade und der direkte Retail-Bildvergleich bleiben offen.
   Der neue NAP-Grenz-Sweep mit aktuellem Release-Build zeigt Atkas violetten
   Limb-Shell sowohl knapp außerhalb als auch innerhalb `atmosphere_range=2100`;
   eine sichtbare Sprungänderung ist in diesem Client-only Vergleich nicht zu
   erkennen. Die Aufnahmen sind qualitativ, enthalten Ambient-Verkehr und
   belegen keine Retail-Parität oder Fade-Kurve. Retail-Fade-Zuordnung bleibt
   offen; Details und Hashes stehen im Atka-Annäherungsbeleg.
   Der Atka-Atmosphären-MAT-Knoten ist Retail/NAP feldweise identisch
   (`Alpha=0.7`, `Fade=1.1`, `Scale=1.025`, `Dt_flags=0x4a`); ein erweiterter
   Bytevergleich bestätigt dies für alle 39 gepaarten Planeten-Atmosphären-MATs.
   Alle verweisen auf die gemeinsame Textur `atmosphere` mit `Dt_flags=0x4a` und
   `Fade=1.1`; Alpha und Scale variieren. Der Mip-Befund gilt damit für alle
   gepaarten Planetenschalen. Beide Pfade begrenzen U/V. Das NAP-Top-Mip nähert
   Retail-Alpha gut an. Die gespeicherten unteren Mips weichen am festen
   Shader-Rand deutlich ab (bis RMSE 12,86/255 bei 8×8). Hohe Roh-RGB-Abweichungen
   liegen nach Alpha-Gewichtung bei höchstens RMSE 2,69/255; der belegte Textur-
   unterschied betrifft vor allem Alpha. Trilineare Filterung kann kleine
   Planetendarstellungen beeinflussen;
   konkrete LOD-Wahl, Shaderwirkung und Retail-GPU-Abgleich bleiben offen.
   Ein aktueller Release-Distanzlauf zeigt den violett-blauen Atka-Rand von
   10.000 bis 320.000 Einheiten, auch bei sehr kleiner Planetendarstellung.
   Das belegt den NAP-Renderpfad, aber weder Retail-Parität noch einen sichtbaren
   Fehler durch die abweichenden Mips. Siehe
   `docs/evidence/renderer/retail-atmosphere-texture-alpha-parity-20261025.md`.
   Ein Retail/SDK/NAP-Inventar findet zwei ausgewählte Datenabweichungen:
   BW07 Hiran 2.100→2.200 und ST03-Wüstenplanet 700→800. SDK und NAP stimmen
   überein; das Datenrepo legt die HD-Spielwerte als Basis fest, daher bleiben
   die Werte erhalten. Die Gameplay-Reichweite wird getrennt vom MAT-basierten
   visuellen Atmosphärensaum geprüft. Details und Quellhashes:
   `docs/evidence/renderer/retail-atmosphere-range-inventory-20261025.md`.
   Siehe
   `docs/evidence/renderer/atmosphere-sun-zone-runtime-followup-20261025.md`,
   `docs/evidence/renderer/atmosphere-capture-repeatability-20261025.md` und
   `docs/evidence/renderer/atka-retail-content-runtime-20261025.md`.
   Die Sonnenzonen sind datengetrieben: Retail enthält 46, die ausgewählten
   NAP/HD-Daten 48 sonnennamige Schadenssphären. Werte einzelner Systeme weichen
   ab (unter anderem IW01 100 vs. 10.000 Schaden/s, BR02 1.000 vs. 10.000).
   Das bereinigte IW02-Laufzeitpaar bestätigt Tod innerhalb und Überleben
   außerhalb des 10.000/s-Radius. Ein aktueller Release-Lauf mit 100/s zeigt
   nach etwa fünf Sekunden einen sichtbar reduzierten Hüllenbalken und bei zehn
   Sekunden den Todesschirm; die Welt schaltet sich nach rund 13 Sekunden ab.
   Das ist wegen simulierter Tickverluste eine Wall-Clock-Klammer, keine genaue
   Schadenskurve. Ein aktueller Release-Lauf mit 1.000/s zeigt den Todesschirm
   bereits bei der ersten gültigen Aufnahme nach einem schwarzen
   Übergangsframe. Das bestätigt Zerstörung in diesem NAP-Szenario, aber weder
   Hüllenwerte noch Zerstörungstick. Exakte Hüllenwerte und der Zerstörungstick
   bleiben offen. Aktuelle Release-Läufe bestätigen die HD-Zonen EW01_Sun2 und
   EW06_Sun2; weitere HD-Zonen bleiben offen. Ein aktueller
   Release-Lauf bestätigt außerdem EW01_Sun2: Der kontrollierte Spawn bleibt
   2.500 Einheiten vom Sonnenzentrum innerhalb des 3.000er-Radius; der
   Todesschirm erscheint innerhalb der 10-Sekunden-Wall-Clock-Aufnahme. Ein Spawn
   direkt im Zentrum lag im Sonnenkörper; die erste Aufnahme fand das Schiff
   bereits außerhalb der Zone. Die Ursache der Verlagerung ist ungeklärt; dieser
   Lauf ist ausgeschlossen. Auch EW01 hat wegen simulierter Tickverluste keine
   gemessene Schadenskurve. EW06_Sun2 zerstört das Schiff bereits in der ersten
   1-Sekunden-Wall-Clock-Aufnahme; die interne Aufnahme bestätigt den Spawn
   innerhalb der 7.000er-Zone. 23 verworfene Simulationsticks verhindern eine
   präzise Zeitzählung. Auch hier bleiben Hüllenwerte und Zerstörungstick offen.
   Ein kontrollierter EW06-Lauf mit 100 Schaden/s zeigt die aktive, angehängte
   `atmosphereburn.ale`-Emission und einen sichtbaren Plume am Schiff; nach vier
   Sekunden ist es noch am Leben und die rote Hüllenanzeige reduziert, bei zehn
   Sekunden erscheint der Todesschirm. 22 verworfene Simulationsticks machen
   dies zu Wall-Clock-Klammern; Planetendarstellung und Retail-Parität sind damit
   nicht belegt.
   Ein Boundary-Paar mit unveränderten EW06-Daten zeigt den Übergang: Bei 7.200
   Einheiten liegt das Schiff im 8.000er-Atmosphärenbereich, aber außerhalb der
   7.000er-Schadenszone und bleibt am Leben; bei 6.900 Einheiten erscheint der
   Todesschirm in der ersten Sekundenaufnahme. In beiden Fällen ist der
   Atmosphäreneffekt aktiv. 20 bzw. 22 verworfene Simulationsticks begrenzen
   die Aussage auf Wall-Clock-Aufnahmen; Retail-Verhalten bleibt offen.
   Die Warnungs-Priorität `SunCorona > Atmosphere` konnte beim Verlassen der
   7.000er-Schadenszone im weiterhin aktiven 8.000er-Atmosphärenbereich eine
   falsche `EnteringAtmosphere`-Ansage auslösen. `SpaceGameplay` koppelt diese
   Ansage nun an den tatsächlichen Eintritt in `world.InAtmosphere`; der
   Quellenpfad ist angepasst, Audio-Laufzeitaufnahme und Retail-Stimmenvergleich
   bleiben offen. Details stehen im EW06-Sun2-Folgebeleg.
   Der frühere
   44-Ticks-Lauf nutzte eine
   veraltete QA-DLL und gilt nicht als Abnahme. Der vorherige QA-Lauf mit beschädigten
   `density_restriction`-Werten ist ungültig und als solcher dokumentiert. Keine
   universelle Sonnenschadenskurve hardcodieren. Details und Hashes stehen im
   Sonnenzonen-Datenvergleich der Runtime-Folgebelege.
   Die vollständige Inventarprüfung über 40 Systeme findet alle 46 Retail-Zonen
   im NAP; NAP ergänzt nur EW01/EW06. Bei 43 Treffern stimmen Form, Radius
   und Schaden überein; die drei Abweichungen sind IW01, BR02 und LI02.
   Das ist ein Datenvergleich, kein Beleg für Retail-Schadenspriorität.
   Eine weitere statische Geometrieprüfung findet 14 überlappende
   Schadenssphärenpaare in Retail und NAP. In BR06 überschneiden sich
   zwei 10.000/s-Sphären deutlich; der Client addiert sie dort zu
   20.000/s. Ob Retail addiert oder auswählt, bleibt ungeklärt. Bis
   dieser Pfad rekonstruiert oder im Retail beobachtet ist, bleibt
   die vorhandene Prioritätsregel unverändert. Einzelheiten und
   Quellhashes stehen im Überlappungsinventar unter `Data/NAP/QA/`.
   Der Soft-Particle-Pfad bindet eine samplebare Szenentiefen-Textur in Partikel-
   und Beamshader ein und bietet einen Legacy-Fallback bei fehlgeschlagener
   Zielallokation. Vor dem Abtasten wird bei einem Backbuffer-Viewport dessen
   OpenGL-Ursprung unten links umgerechnet und von den Fragmentkoordinaten
   abgezogen; dadurch passt Letterboxing zum lokalen Offscreen-Tiefenziel. Ein
   Das Effects-Menü bietet SOFT PARTICLES als Live-Schalter und den Regler
   DEPTH FADE DISTANCE (0,05 bis 20); der Reglerwert wird beim Zurückkehren
   übernommen und gespeichert. Ein NAP-only-M01A-Lauf
   pausierte am Trigger fp7_base_explode und verglich den Schalter im selben
   pausierten Kamera-/Missionszustand. Die ON/OFF-Aufnahmen liegen 0,586 s
   auseinander und zeigen eine sichtbare Änderung im Explosionsbereich. Das
   halbtransparente Effects-Menü bleibt im Bild; Shader-Animationen können trotz
   pausierter Simulation weiterlaufen. Der Lauf belegt die Live-Schaltung und
   einen kontrollierten Bildunterschied, aber keine pixelgenaue Tiefen-Fade-
   Kalibrierung oder GPU-Kosten. Tiefenkanten, Letterbox-Viewports, transparente
   Überlagerungen, weitere NAP-Szenen und Hardware-Performance bleiben offen.
   Siehe Soft-particle paused live A/B
   (evidence/renderer/soft-particle-live-options-20261023/README.md).
   Sonnen-/Planetenatmosphären, Lens Glow, Jump-Gates,
   Tradelanes, Laser, Explosionen und Partikel ebenfalls in repräsentativen
   Szenen abnehmen. Zonen- und System-SpaceDust laufen nun als getrennte Effekte gleichzeitig.
   Beim Tradeline-Spielereffekt ist die ALE im Retail und NAP byteidentisch;
   die von ihr referenzierten SARMA- und Planetflare-TXMs unterscheiden sich
   jedoch sichtbar, Kioncannon-Sprites deutlich weniger. Das ist ein Kandidat,
   noch kein bestätigter Grund der Überstrahlung; kontrollierter Retail-/Client-
   Bildvergleich bleibt offen. Details: [Retail-/NAP-Assetvergleich](evidence/renderer/tradelane-retail-asset-comparison-20261029.md).
   Zonengebundene Partikeleffekte werden aus `spacedust`/
   `spacedust_maxparticles` erzeugt und mit Retail-Skalierung sowie
   einem `edge_fraction`-Randband für Kugel-/Ellipsoidzonen überblendet. Die
   Randgewichtung und überlappende Zonenauswahl sind Näherungen. Der
   Retail-Systemstaub blendet die festen Werte 30 und 80 linear mit
   `space_dust_detail` und wird unabhängig vom Zonenstaub aktualisiert; Patch
   2566 rekonstruiert diese Formel. Ein frischer NAP-LI01-Lauf
   rendert ein Partikelbild, aber der eingefrorene 2554-Client
   zeigt an derselben Stelle ähnlichen Dunst; der Effekt ist visuell noch nicht
   eindeutig Patch 2559 zuzuordnen. Retail-Bildvergleich, exakte Randgewichtung und die Retail-Einstellung
   `space_dust_detail` (Standardwert 1) ist jetzt als Client-Einstellung mit
   Retail-Schwelle und unabhängiger Systemstaub-Skalierung eingebunden;
   Wertebereich und UI-Platzierung bleiben offen; für Nichtstandardwerte ist die
   Retail-Formel jetzt abgebildet, ein quantitativer Laufzeitvergleich bleibt
   ausstehend. Siehe
   [SpaceDust-Zonenrekonstruktion](evidence/renderer/atmosphere-and-sun-zone-parity-20261024.md).
   Die konfigurierte Glow-Ring-Sequenz wird nun auch beim
   Eintreffen am Zieltor gestartet, sofern `render_jump_gate_effects` aktiv ist;
   Laufzeitbild und Retail-Zeitabgleich bleiben offen.
   Patch 2696 bildet die nun nachverfolgte Retail-Formel für die vier Band-
   `fade`-Werte nach: Abstandsüberblendung in quadrierter Distanz und beidseitige
   Normalen-/Blickwinkelkante; zugleich korrigiert er die Zylinderhöhe auf den
   Retail-Gesamtwert. 8 gezielte Fade-/Uniformtests und die Shaderkompilierung
   bestehen. Der Client berechnet pro Pixel, Retail pro generiertem Vertex;
   Geometriedichte, Interpolation und sichtbare Parität müssen mit einer
   kontrollierten Retail-/Client-Aufnahme bestätigt werden. Details und Ghidra-
   Adressen stehen im [Asteroidenband-Retail-Abgleich]
   (evidence/renderer/asteroid-band-retail-static-20261030.md).
   Beim Retail-`BeamBolt`-Geometriepfad verwendet `FUN_004fb1e0` `flash_size`
   nur bei einem Skalierungsparameter von exakt null. Die einzige gefundene
   Aufrufstelle übergibt einen Quotienten aus zwei bislang unbenannten
   Objektfeldern (`[EBX+0x78] / [EBX+0x80]`), nicht direkt die im Client
   verwendete Weltlänge `maxTrailLen`. Die Feldbedeutung und der Laufzeitwert
   sind nicht geklärt; eine Änderung an der Bolt-Geometrie und ein kontrollierter
   Retail-/Client-Bildvergleich bleiben offen. Siehe
   [BeamBolt-Flash-Size-Untersuchung](evidence/renderer/beam-bolt-flash-size-investigation-20261020.md).
5. **Render-Graph backendneutralisieren.** Der Systemrenderer und Postprocessing
   führen ihre Pässe bereits über den Graph-Scheduler aus und validieren
   Attachment-Verträge. Die Attachment-Formate in den Contracts tragen nun keine
   GL-Backendnamen mehr; die konkreten Speicherformate werden weiterhin vom
   Backend angefordert. Editor-Overlay, Physik-Debuglinien und AA-Auflösung
   deklarieren ihre Farb-/Tiefenzugriffe jetzt im Graph; dessen Ressourcen-
   abhängigkeiten ordnen diese Actions auch ohne Namensverkettung ein. Ein
   `FrameState`-Token wird vom Frame-Setup erzeugt und von Tiefen-, Schatten-,
   Opaque-, Sterne- und Transparenzpass gelesen; dadurch folgen diese Pässe dem
   Setup über einen Ressourcenvertrag. Während Callback-Ausführung weist der
   Graph Änderungen, erneute Ausführung und Schedule-Kompilierung zurück, damit
   ein Callback die laufende Frame-Reihenfolge nicht invalidieren kann. Graph-Tests
   decken sowohl den vollständigen Forward-Pass-Ablauf als auch Lesezugriffe vor
   dem nächsten Writer ab. Der aktuelle
   Systemrenderer enthält keine direkten
   GL-Aufrufe; seine Pass-Callbacks setzen jedoch sofort Zustand und Ressourcen
   über den konkreten `RenderContext`, dessen Laufzeitfabrik weiterhin das
   OpenGL-Backend erzeugt. Der Pass-Graph plant und validiert Callbacks, zeichnet
   aber keine backendneutralen GPU-Kommandos auf und verwaltet kein Aliasing.
   Ein aktueller Quellaudit grenzt die fehlenden Eingaben für einen sicheren
   Allocator ein: Eigentümerschaft, Extents/Subressourcen, vollständige Usage-
   und Format-Auflösung sowie ein gemeinsamer Lebenszeitplan über Haupt- und
   Postprocess-Pässe. Die konkrete Ausbaureihenfolge steht im
   [Ressourcen-Allokationsaudit](evidence/renderer/render-graph-resource-allocation-audit-20261031.md).
   Die 21 logischen Ressourcen haben eigene typisierte IDs; Pass-Verträge,
   Scheduler-Abhängigkeiten und Sequenzprüfungen verwenden sie intern. Bestehende
   Renderer-Aufrufstellen behalten vorerst die kompatible Flag-Maskenansicht.
   Patch 2699 ergänzt pro logischer Ressource eine backendneutrale Beschreibung
   von Eigentümerklasse, Extent-Ausdruck, Aspekt, Usage, Format-/Samplevorgabe
   und Resolve-Verhalten. Dazu gehören Framebuffer- und Presentation-Ziele,
   Shadow-Atlas, Bloom-Skalierungen und importierte SMAA-Lookup-Texturen. Ein
   backendneutraler Resolver berechnet daraus konkrete Maße für Framebuffer,
   Presentation, Shadow-Atlas und Bloom-Pyramide; SMAA-Assets und `FrameState`
   bleiben absichtlich ohne Renderermaß. Modusabhängige Eigenschaften bleiben
   bis zur Auflösung durch Renderer und Backend ausdrücklich abstrakt.
   Patch 2701 hängt MSAA-Resolve, Postprocess-Eingabe, Postprocess-Stages,
   Ausgabeabschluss und Target-Wiederherstellung an denselben Frame-Graph wie
   die Szenenpässe. Damit kompiliert und führt der Systemrenderer diese
   Abhängigkeiten gemeinsam aus. Patch 2702 hebt SMAA-Kantenerkennung,
   Blend-Gewichte und Neighborhood-Blend als einzelne Scheduler-Aktionen mit
   ihren Attachment-Abhängigkeiten heraus. Patch 2703 leitet inklusive
   Lebenszeitintervalle aus der kompilierten Graphreihenfolge ab und meldet
   konservative Alias-Kandidaten nur für identische Anforderungen ohne
   Überlappung. Optionale und externe Ressourcen bleiben ausgeschlossen.
   Das ist eine Analyse; Targets werden weiter von ihren bisherigen Besitzern
   angelegt. Patch 2704 erweitert den Graph um Bloom-Extraktion, die drei
   horizontalen und vertikalen Blur-Paare sowie die Laufzeitveröffentlichung
   ihrer Ausgaben. Die Abhängigkeitstests prüfen die Reihenfolge bis Tone Map.
   Patch 2705 weist nicht überlappenden Ressourcen mit passenden deklarierten
   Anforderungen backendneutrale Slots zu. Patch 2706 lässt `AntialiasTarget`
   daraus SMAA-Farbziele und ihr gemeinsames D24S8-Backing durch den aktiven
   RenderContext anlegen. Die Farbziele bleiben wegen überlappender Lebenszeiten
   getrennt. Null-Backend-Tests prüfen Allokation und Verträge; ein nativer
   OpenGL-/NAP-Lauf sowie tatsächliche Speicherersparnis fehlen. Andere
   Renderer-Ziele, Mip-/Layerbereiche, bedingte Fehlerwiederherstellung,
   Synchronisierung und GPU-Freigabe sind offen. Patch 2707 richtet die Bloom-
   Extentauflösung an der Laufzeit aus: Extraktion auf ein Viertel der
   Framebuffermaße, danach Bloom-Auflösungsskalierung samt Medium-/Wide-Faktor.
   Die Auflösungstests decken volle und halbe Bloom-Skalierung ab.
   Patch 2708 führt diese Bloom-Ziele für aktivierte Frames durch den
   Ressourcenplan und lässt die Blur-Pässe in die zugewiesenen Backend-Targets
   schreiben. Größenwechsel stellen alte Targets bis zum Frame-Ende zurück;
   Null-Backend-Tests prüfen die Extents der sieben Bloom-Ziele bei halber
   Auflösung. Ein Release-NAP-Lauf unter Xephyr/Mesa OpenGL 4.5 lädt Li01 mit
   HDR und Bloom aktiv und schließt den 1280×720-Readback ab; die Szene eignet
   sich nicht als Bloom-Qualitätsvergleich. Manifest, Hashes und Grenzen stehen
   im [Bloom-Frame-Graph-Laufzeitnachweis]
   (evidence/renderer/bloom-framegraph-runtime-20261031/README.md).
   Patch 2710 injiziert im Null-Backend einen Fehler nach der ersten
   Target-Erzeugung und prüft, dass das Teilresultat entsorgt wird. Patch 2711
   typisiert Fehler aus Backend-Target-Allokationen; Bloom kann diese gezielt
   abfangen und den Frame ohne Bloom fortsetzen, während die betroffene
   Ressource und Backend-Ausnahme erhalten bleiben. Patch 2713 injiziert den
   Backendfehler durch den Bloom-Frame-Graph und prüft, dass die Ausgaben leer
   bleiben und der Graph ohne Bloom fortläuft. Der Intel-Iris-Xe-Lauf bestätigt den OpenGL-Pfad auf
   nativer Hardware; ein
   paralleler RTX-5060-PRIME-Start blieb nach dem Laden der Spieldaten vor der
   UI hängen und lieferte keinen Frame. Der Fehlerbericht steht im selben
   [Bloom-Frame-Graph-Laufzeitnachweis]
   (evidence/renderer/bloom-framegraph-runtime-20261031/README.md). RTX-Start,
   Patch 2715 erweitert den Target-Allocator um samplebare Depth-Texturen und
   migriert den zweistufigen Shadow-Atlas des `SystemRenderer` auf den
   Frame-Graph-Ressourcenplan. Null-Backend-Tests prüfen Depth-Format, Atlasmaß
   und bedingte Eligibility. Patch 2716 verschiebt auch die
   Soft-Particle-Depth-Textur in den Ressourcenplan des bedingten
   `ParticleDepthPrepass`; ein Null-Backend-Test prüft die Framebuffer-Auflösung.
   Patch 2717 migriert auch das von `AntialiasTarget` verwaltete SSAO-Depth-
   Target auf denselben Renderer-Ressourcenplan.
   Patch 2718 dokumentiert zwei vollständige Li01-NAP-Smokes unter Xephyr/
   llvmpipe: SSAO an sowie SSAO aus bei aktivierten Soft Particles. Beide
   Capture-Logs melden den aktiven Shadow-Pass mit 245 Depth-Draws und 7
   Alpha-Test-Draws; sie belegen keinen Hardwarepfad. Native Hardware-
   Schattenqualität, Soft-Particle-Fade und tatsächliche Speicherersparnis
   bleiben offen. Patch 2719 nimmt `RenderResourceAllocationException` in den
   SSAO-/HDR-Target-Fallback auf; ein injizierter Sampleable-Depth-Fehler behält
   im Regressionstest seine Ressourcen-ID. Ein Ende-zu-Ende-Test der
   Fallback-Schaltung steht noch aus. Patch 2720 ergänzt den Ende-zu-Ende-
   Factory-Test für SSAO- und HDR-Fallbacks. Patch 2722 verlegt das SSAO-
   Ausgabeziel, Patch 2723 die eigenständigen Bloom-Ziele und Patch 2724 die
   MSAA-Resolve- sowie SMAA-Tonemap-Ziele in den Ressourcenplan. Patch 2725
   migriert auch HDR-/LDR-/SMAA-Szenenziele samt separatem D24-Depth-Backing.
   Patch 2726 ergänzt das multisamplefähige Szenenziel mit gewählter Samplezahl
   und Format als Planressource; das Backend erzeugt weiterhin sein gekoppeltes
   Multisample-Color/Depth-Target und meldet dessen Speicherbedarf.
   Patch 2727 leert vor Target-Ersatz oder Renderer-Shutdown die GPU-Retirement-
   Queue und wartet auf den Abschluss ausstehender GPU-Arbeit. Erst danach wird
   das alte Set synchron entsorgt und Speicher für einen Ersatz angefordert;
   bei fehlgeschlagenem Wait bleibt das aktuelle Set installiert. Tests prüfen
   die Reihenfolge, Retry-Zustand und einen nicht schließenden Retirement-Drain.
   Patch 2728/2729 protokolliert einen assetfreien OpenGL-4.6-Lauf auf
   Mesa/Intel. Nach einem Warm-up-Frame bestanden vier 2x-LDR-MSAA-Ziele in
   geraden und ungeraden Größen Clear, Pixel-Readback, echte Kantenmittelung
   (0/128/255) und GPU-Drain. Ein zusätzliches 2x-HDR-MSAA-Ziel meldete
   RGBA16F-Speicher, bestand Resolve und ACES-Tonemapping und lieferte den
   erwarteten Grauwert 154. Das prüft den HDR-Ausgabepfad auf diesem Treiber,
   aber nicht mehrere HDR-Resize-Größen. Ein echter SDL-Fensterlauf wechselte
   128×96 → 160×120 → 95×71 → 128×96 und bestätigte jede Drawable-Größe vor den
   Renderzielprüfungen. Die HDR-/ACES-Prüfung lief ebenfalls an allen vier
   Zielgrößen. `SystemRenderer`-Framegraph, Hardware-Fehlerinjektion und native
   GPU-Retirement-Laufzeit bleiben offen. Weitere Subressourcen wie Mip-/Layer-
   Bereiche sind ebenfalls nicht abgedeckt.
   Patch 2736 retiret das separat angelegte Soft-Particle-Depth-Target vor einer
   Größenänderung oder bevor ein SSAO-Depth-Target es ersetzt. Zuvor wartete der
   Besitzer erst nach dem Erzeugen des Ersatzes auf GPU-Abschluss; damit konnten
   zwei Vollbild-Depth-Targets gleichzeitig Speicher belegen. Bei unveränderter
   Größe bleibt das separate Target bei unabhängigen AA-/HDR-Wechseln erhalten.
   Patch 2737 ergänzt den Full-Renderer-Release-Smoke mit Soft Particles: Der
   NAP-Lauf überstand 1024×640, 800×600 und 1280×720 und zeichnete die FP7-Szene
   in jeder Größe. Der Nachweis gilt für Mesa llvmpipe; tatsächlicher Target-
   Lebenszeitzähler und Lauf unter knappem GPU-Speicher bleiben offen. Details
   und Aufnahmen: [Soft-Particle-Resize-Smoke]
   (evidence/renderer/render-target-soft-particle-resize-runtime-20261031.md)
   und [Render-Graph-Ressourcen-Audit]
   (evidence/renderer/render-graph-resource-allocation-audit-20261031.md).
   SDL_GPU besitzt weiterhin nur einen separaten Diagnosepfad.
   Patch 2738 bündelt den SDL3-Fensterclaim und die Swapchain-Akquisition in
   `SDL3GpuWindowBinding` und besitzt den Frame-Kommandopuffer bis Submit oder
   Cancel mit `SDL3GpuCommandBuffer`; `SDL3GpuDeviceOwner` übernimmt die
   Geräteerzeugung und abschließende Freigabe. `SDL3GpuUploadBatch` zeichnet
   Vertex-, Index-, Fixture- und optionale
   DDS-Mip-Uploads in einen Copy-Pass und übermittelt ihn einmal. Die
   Produktions-PBR-Probe lädt fünf synthetische Ressourcen in diesem Batch,
   läuft auf Vulkan und besteht ihren HDR/LDR-Readback. Patch 2740 ergänzt die
   Fence-basierte `SDL3GpuWorkQueue`; Patch 2741 ergänzt den generischen
   `SDL3GpuOwnedResource`-Owner und prüft seine verzögerte Sampler-Freigabe.
   Patch 2742 ergänzt `SDL3GpuTexture` mit Format-/Nutzungsmetadaten; die Probe
   führt synthetische RGBA8- und BC5-Texturen über diesen Wrapper und reiht ihre
   Freigabe hinter dem letzten GPU-Gebrauch ein.
   Patch 2743 ergänzt `SDL3GpuBuffer` mit Nutzungsflags, Byte-Größe und Fence-
   Freigabe für Vertex-, Index- und optionalen DFM-Storage-Buffer.
   Patch 2744 erweitert den Texture-Owner auf komprimierte DDS-Mipketten; ein
   synthetischer zweistufiger DXT1-Lauf besteht Parsing, BC1-Upload und PBR-
   Readback. Der Retail-/NAP-DDS-Pfad braucht weiterhin einen assetbasierten Lauf.
   Patch 2745 extrahiert die Uniform-Pushes und prüft Slots gegen die reflektierte
   Shader-Stufenzahl. Dabei wurde der ungültige Slot-2-Push des ein-Slot-
   DEPTH_ONLY-Shaders beseitigt; Alpha-Caster- und Shadow-PBR-Smokes bestehen.
   Der Smoke bestätigt, dass dieser verzögerte Freigabe-Callback vor dem
   Ressourcenabbau ausgeführt wird. Ein verborgenes Fenster mit nicht drawable
   Swapchain wurde geprüft; der Frame wird ohne Draw abgebrochen. Ein echtes
   OS-Minimierungsereignis, die Integration in den Live-Client und ein
   vollständiger GPU-Kommandopfad sind weiterhin offen.
   Upload-Batch, Fence-Warteschlange und Buffer-/Texturwrapper sind
   Diagnosepfade, noch keine allgemeinen Renderer-Ressourcenverwalter. Als nächstes kommt eine optionale
   Backend-Auswahl in `SDL3Game` mit eigenem SDL_GPU-Device-/Fensterlebenszyklus;
   danach werden Ressourcen und Pipeline-/Pass-Abbildung in den Live-Client
   integriert. Die Schnittstellenlücken sind im
   [SDL_GPU render-context contract audit]
   (evidence/renderer/sdl-gpu-render-context-contract-audit-20261031.md)
   erfasst. Details:
   [SDL_GPU window-binding smoke]
   (evidence/renderer/sdl-gpu-window-binding-smoke-20261031.md).
   Patch 2786 carries the engine sampler slot separately from the SDL descriptor
   slot in shader-bytecode version 6. Patch 2787 validates every sampled-image
   sampler slot while reading production bundles; for already-combined stages
   with no GL pair list it uses the shader's same-numbered `tN`/`sN` binding.
   The refreshed audit parsed 3,496 variants in 27 bundles and validated their
   sampler slots and uniform-block maps. This is compiled-metadata evidence; it
   does not establish live SDL_GPU game rendering or forwarding from
   `RenderContext`.
   Patch 2788 adds a swapchain-frame blit for a completed SDL_GPU color target.
   It closes the active render pass, clips the requested screen offset, records
   the blit, then resumes a load/store pass with draw state rebound. The Release
   build compiles the path; a pixel runtime smoke and the `IRenderContext`
   presentation bridge remain open.
   Patch 2789 adds device-queried SDL_GPU multisample color/depth attachments
   with pass-end resolve into a sampleable single-sample texture. Offscreen
   sessions accept both target kinds, and the pipeline cache keys sample count.
   The Release build compiles this path; device runtime pixels and live
   `IRenderContext` selection remain open. Patch 2790 adds a dedicated smoke
   that creates a 4x pipeline, draws a triangle, checks the clear and resolved
   center pixel by texture readback, and blits the result into an acquired
   swapchain frame. Patch 2791 fixes sampler-slot metadata for combined
   sampled-image bundles compiled without GL-stage metadata. The Release build
   and one SDL 3.5.0/Vulkan runtime smoke pass on this host; the SDL runtime was
   built temporarily under `/tmp`, so packaged SDL3 deployment and live
   `IRenderContext` integration remain open. Runtime evidence is in
   [the MSAA smoke report](evidence/renderer/sdl-gpu-msaa-smoke-20261101.md).
   Patch 2792 resolves reflected separate `tN`/`sN` resources in the SDL_GPU
   texture-slot bridge when the source register indices match. It resolves the
   texture from the image slot and sampler state from the sampler slot, and
   rejects missing or ambiguous pairs. Pairing separate image and sampler
   registers with different indices still needs explicit compiler metadata.
   This path compiles but has not yet been exercised by an SDL_GPU draw; the
   live `IRenderContext` integration remains the next larger renderer step.
   Patch 2793 lets a swapchain frame suspend its screen pass, record an
   offscreen target pass on the same command buffer, and resume the screen pass
   with its prior draw state. This preserves command order for mixed screen and
   offscreen work and shares one frame submission/fence. It is build-verified;
   the full game frame graph is not yet routed through this coordinator.
   Patch 2794 applies `GraphicsState` through this coordinator and switches its
   active target in order: end the prior offscreen pass, enter the new target
   without an implicit clear, and bind the requested state. It also adds
   pipeline-backed no-vertex-buffer draws for fullscreen geometry. This is the
   session-level bridge needed by `IRenderContext`; the interface and SDL3 game
   loop still do not construct or use it. Swapchain frames now use a matching
   depth attachment and preserve its contents when resuming after an offscreen
   pass, so depth-tested screen pipelines have a concrete attachment format.
   `SDL3GpuSwapchainDepthCache` reuses that attachment across frames and retires
   it after drawable-size changes.
   Patch 2795 adds `SDLGPUClear.bin`: the fullscreen shader writes color and
   depth while the pipeline applies the current color/depth masks and stencil
   replacement. The clear draw uses the requested scissor over the full target
   viewport and restores the previous draw state afterward. It compiles with
   the Base Release build; SDL_GPU pixel/runtime parity for scissored clears
   remains unverified.
   Patch 2796 adds the SDL_GPU storage-buffer adapter, staged streaming upload,
   original-binding lookup and frame/offscreen draw-state resolver. Since SDL_GPU
   graphics storage binding accepts handles without range offsets, `BindTo`
   copies a requested CPU-side range into an immutable temporary GPU buffer and
   retires it after the active frame. Repeated range binds reuse the immutable
   view within the frame; uploads flush in a batch before frame submission.
   This preserves the engine's zero-based range semantics without shader
   bundle changes. Patch 2797 adds binding for unpaired, read-only shader images
   when their engine texture has SDL_GPU graphics-storage-read usage; writable
   graphics storage images remain unsupported by SDL_GPU. Current engine texture
   constructors do not create this usage, so this is a binding path rather than
   an end-to-end runtime feature. Neither adapter is exposed through a live
   `IRenderContext` yet.
   Patch 2798 adds an explicit storage-read usage option to the SDL_GPU 2D and
   cubemap backing constructors. It rejects depth and compressed 2D formats and
   validates the requested usage against the active device. Patch 2799 centralizes
   those choices in `SDL3GpuTextureFactory`; the multisample resolve allocation
   now uses its sampled-texture path. The factory is not yet called by a live
   `IRenderContext`, and no current shader consumes storage-read textures.
   Patch 2831 queries the active SDL_GPU device for sampled BC1/BC2/BC3 and
   BC4/BC5 support and reports S3TC/RGTC capabilities to surface-texture
   residency planning. The Vulkan context smoke reports both families
   supported. A compressed-upload diagnostic accepted BC5 and a two-mip
   synthetic DXT1 DDS, ran production PBR draws, completed HDR/LDR readback and
   drained deferred release. The adapter is not identified, and the synthetic
   DXT1 contribution was not isolated. See
   [SDL_GPU BC texture capabilities](evidence/renderer/sdl-gpu-bc-texture-capabilities-20261101.md).
   Patch 2832 makes SDL_GPU window changes transactional: it validates a new
   claim before releasing the previous window binding, preserving the current
   context if the replacement claim fails. Native failure-injection coverage
   for a live window switch remains open.
   Patch 2834 enables SDL_GPU anisotropic samplers through the Vulkan driver's
   guaranteed 16× sampler limit. The selected in-game anisotropy level is part
   of the sampler-cache key and reaches both 2D and cubemap bindings. The
   Release build compiles this path; a texture-heavy runtime A/B still needs to
   confirm image quality and sampler creation on packaged SDL3/Vulkan drivers.
   Patch 2370 passt die PBR-Fragmentuniforms an SDL GPUs
   Vier-Block-Limit an: Der View-Vektor kommt aus dem Vertexshader und die
   UV-Selektoren liegen im PBR-Parameterblock. Der aktive PBR-Pfad benötigt so
   drei Fragmentuniformblöcke ohne Schatten und vier mit Schatten. Das beseitigt
   nur diese Shader-Ressourcengrenze; Spielshader-Bindung und Renderer-Ausführung
   sind weiterhin offen.
6. **Vulkan/SDL_GPU-Spike und Backend.** Der Produktionsshader-Audit erstellt
   und gibt alle Varianten aus 26 Shader-Bundles frei. Für `Basic_FVF` und
   `PBR` erhält er die Produktionsdeklaration von `FVFVertex`, für
   `Basic_Skinned` und `PBR_Skinned` jene von `DfmTangentVertex`. Der
   Produktions-PBR-Draw-Smoke nutzt ebenfalls das aus der echten
   `FVFVertex`-Deklaration abgeleitete GPU-Layout. Als nächstes echte VMesh- und
   DFM-Assets samt Materialbindung laden und zeichnen. Patch 2398 lädt jetzt
   einen vollständigen indizierten VMesh-Materialdraw, seine MAT-Diffuse-Textur
   und Surface-Normal/Roughness/Metallic aus dem aktiven NAP-Provider. Der
   `br_elite`-Lauf auf SDL_GPU/Vulkan verwendete 1.299 Draw-Indizes und änderte
   bei Surface-Maps 43.794 Pixel gegenüber der Off-Aufnahme. Die Aufnahme zeigt
   Diagnose- und Schattenpanels und ist kein Qualitätsnachweis für
   Schiffsoberflächen. Der Test nutzt nur einen Materialdraw und weiterhin
   synthetische Szenegeometrie. Siehe
   [NAP SDL_GPU Bretonia Elite A/B](evidence/renderer/br-elite-sdl-gpu-nap-20261019/README.md).
   Patch 2399 assembliert den CMP-Construct-Baum und wendet den authored
   Teiltransform auf den ausgewählten Diagnose-VMesh an. Patch 2400 ergänzt eine
   Parts-Auswahl, Patch 2401 normalisiert Quellformate mit Normalen und UV auf
   den SDL_GPU Position/Normal/UV0-Stream, Patch 2402 meldet Komponenten- und
   VMesh-Formate bei Auswahlfehlern und Patch 2403 erlaubt gezielte
   Surface-off-Zeichnungen ohne Surface-Zuordnung. Der erste Tail-Aufruf nutzte
   den UTF-Knotennamen `Part_br_tail_lod1`; die CMP-Objektbezeichnung lautet
   `br_tail_lod1`. Der erfolgreiche NAP-Lauf zeichnete diesen Nicht-Root-Part
   mit Construct-Position `(0.000, -0.543, 7.960)` und derselben Mesh-/Material-
   Zuordnung in Surface-off und Surface-on. Beide Läufe erreichten 4/4 Coverage-
   Probes; Surface-on lud BC5-Normal sowie BC4-Roughness und Metallic. Siehe
   [CMP-Part-Transform A/B](evidence/renderer/cmp-part-transform-20261019/README.md).
   Das bleibt ein Draw und ist kein vollständiger Schiffsnachweis. CMP-Transforms
   und sämtliche Materialien aller Komponenten, BC4/BC5, Cubemaps, Skinning,
   Renderziele und Präsentation müssen in realen Szenen zusammen geprüft werden.
   Patch 2426 ergänzt für den SDL_GPU-Diagnosepfad die Diffuse-Textursuche in
   Komponenten-TXM, CMP-TXM und zuletzt externer MAT/TXM. Der `br_elite`-Lauf
   mit externer MAT zeichnet den Tail-Teil und lädt seine Surface-Karten; ein
   Lauf ohne MAT löst diesen Asset-Satz nicht auf, weil seine Materialbibliothek
   extern liegt. Die eingebettete Suchreihenfolge ist damit noch nicht durch ein
   eingebettetes Asset zur Laufzeit bestätigt und bleibt Diagnosecode, kein
   Ersatz für die noch fehlende SDL_GPU-Spielrenderer-Ausführung. Siehe
   [CMP-Texturauflösung](evidence/renderer/sdl-gpu-cmp-texture-lookup-20261019.md).
   Erst nach erfolgreichem vollständigem Spike den gesamten
   Spiel- und Editorpfad portieren; OpenGL bleibt währenddessen die Vergleichs-
   und Rückfallreferenz. Der Audit auf Mesa/Vulkan Haswell ist wegen der
   eingeschränkten Treiberunterstützung kein GPU-Kompatibilitätsnachweis.
   Ein erneuter Pipeline-Audit lief am 19.10. mit `SDL_VIDEODRIVER=offscreen`
   ohne Desktop-Display durch und erstellte dieselben 3.495 Pipelines. SDL
   meldete, dass `VK_EXT_headless_surface` fehlt; der Pipeline-Audit braucht
   keine Swapchain. Das belegt weiterhin weder Szeneausgabe noch Pixelbild.
   Details und exakter Aufruf stehen im
   [SDL_GPU-Pipeline-Audit](evidence/renderer/sdl-gpu-production-pipeline-audit-20261019.md).
   Der SDL_GPU-Skinning-Readback validiert sein Coverage-Dreieck jetzt vor
   Geräte- und Ressourcenanlage; ein Regressionstest prüft fehlende und
   unvollständige Dreiecke. Das ist Diagnosepfad-Stabilität, keine DFM-Abnahme.
   Details:
   [SDL_GPU FVF/DFM-Pipeline-Audit](evidence/renderer/sdl-gpu-real-fvf-input-pipeline-20261019.md).
   Patch 2471 kapselt den SDL_GPU-Gerätebesitz und prüft den GPU-Leerlauf vor
   der Zerstörung. Patch 2472 verwendet denselben Besitzer auch im
   Produktionspipeline-Audit und garantiert die SDL-Fenster-/Video-Bereinigung
   bei Fehlern. Ein Release-Build sowie Shader- und Pipeline-Audits unter
   SDL-Offscreen/Vulkan bestanden am 20.10.; 26 Shader-Bundles kompilierten
   6.990 Stages, und 3.495 Produktionspipelines wurden erstellt und freigegeben.
   SDL meldete weiterhin fehlendes `VK_EXT_headless_surface` und
   unvollständige Haswell-Vulkan-Unterstützung. Der Spielrenderer verwendet
   weiterhin OpenGL; dies ist kein Nachweis für SDL_GPU-Szenenbild oder
   Plattformqualität. Details:
   [SDL_GPU Geräte-Lebenszyklus-Audit](evidence/renderer/sdl-gpu-device-lifecycle-20261020.md).
7. **Stabilität und Performance.** Feste Szenen und Kameras für Intro,
   Kampf, Nebel, Asteroidenfeld, Basis, Planet und DFM erfassen. CPU/GPU-Zeit,
   Drawcalls, Uploads, Speicher und Pipeline-Kompilierung mit identischen
   Optionen vergleichen. Der CLI-Modus `--render-profile-capture=on` exportiert
   dafür 300 Frames ohne sichtbares Debug-Overlay und führt die am ersten
   Profilframe aktiven Renderoptionen als JSON in jeder CSV-Zeile mit. Der Modus
   `--render-profile-capture=armed` aktiviert GPU-Timing, beginnt die 300 Frames
   aber erst nach F9. Für reproduzierbare Einzelspieler-Vergleiche hält F1 die
   Simulation auch bei aktivem UI-Tastaturfokus an; F9 startet erst danach. Die
   Chase-Kamera auslaufen lassen und den Pause-Menü-Zustand konstant halten;
   das Pausemenü bleibt Teil der Aufnahme und muss zwischen A/B-Läufen gleich
   bleiben. Shaderseitige Animationen hält der Modus nicht an. Das Profil enthält
   außerdem pro Frame die Anzahl transparenter Render-Commands sowie die bis zum
   Capture-Punkt ausgeführten VertexBuffer-Drawcalls. Live-Änderungen während
   einer Aufnahme müssen weiterhin getrennt protokolliert
   werden. `ProjectileRenderer.PrepareRender` prüft aktive Projektile jetzt
   direkt in der struct-basierten `Ids.GetAllocated()`-Iteration statt über
   LINQ-`Where`; damit entfallen Filteriterator und Boxing pro Frame. Der
   CPU-/FPS-Effekt muss in einer festen Kampfaufnahme gemessen werden.
   `VertexResourceAllocator.FreeList.TryAllocate` sucht den kleinsten passenden
   freien Indexbereich jetzt mit einer direkten Schleife; LINQ-Iterator,
   Zwischentupel und `MinBy`-Suche entfallen beim GPU-Pufferbezug. Die
   Auswahl bleibt Best-Fit. Der Effekt betrifft Pufferallokationen und muss
   unter hoher Mesh-/Effektlast gemessen werden. Die
   Profil-CSV schlüsselt transparente Befehle zusätzlich in
   Material-, Fade-, Override- und Billboard-Typen auf; diese Zähler zeigen
   eingereihte Arbeit und ersetzen keine GPU-Draw- oder Pixelkostenmessung.
   Die CSV führt jetzt außerdem `dropped_simulation_ticks_total` pro
   Frame; ein Anstieg markiert überlastete Samples. Ein aktueller NAP-only-
   Release-Lauf mit allen Renderoptionen an
   bestätigte den CLI-Export und lieferte 300 CPU-/GPU-Samples samt Optionssnapshot
   (FPS-Median 89,13; 32 verspätete Simulationstakte beim Introübergang). Auch
   dieser einzelne bewegte M01A-Lauf ist nur ein Diagnoseprofil, keine stabile
   Baseline. Zwei weitere Hi02-Profile mit vollständigem und identischem
   Optionssnapshot auf dem Release-Client 19edc4a erfassten jeweils 300 Frames;
   `--invulnerable=on` verhinderte einen vorzeitigen Spielertod. Die FPS-Mediane
   lagen bei 62,94 und 55,57, der Transparenzpass im Mittel bei 16,484 und
   14,486 ms. Die Läufe meldeten 86 und 147 verworfene Simulationstakte; Kamera,
   NPCs und Effekte bewegten sich weiter. Damit sind sie keine stabile Baseline
   und weisen keinen einzelnen Cache-/Rendereränderungen einen FPS-Gewinn zu.
   Der neue [Overload-Zähler-Lauf](evidence/renderer/profile-overload-counter-20261019/README.md)
   bestätigt die CSV-Spalte und markiert 472 verworfene Takte in 300 Frames.
   Die Passanalyse des 300-Frame-Hi02-Asteroidenprofils weist median 50,45 ms
   auf den Opaque- und 22,01 ms auf den Transparent-Pass aus. Die Mesa-Kennung
   `NVE7` ist die NVIDIA Quadro K1100M unter Nouveau. Die Zahlen lokalisieren weitere
   Profilierungsarbeit, sind aber keine Hardware-Baseline. Details und Grenzen:
   [Hi02 GPU-Pass-Analyse](evidence/renderer/asteroid-culling-runtime-20261020/gpu-pass-analysis.md).
   Patch 2475 ergänzt dazu Drawcall-Zähler für Systemobjekte, Asteroidenfelder,
   Nebel und transparente Commands. Ein neuer 300-Frame-Lauf meldet p50 36
   Drawcalls für opake Objekte, 3 für Asteroiden und 747,5 für den transparenten
   Pass. Diese Werte messen Aufrufmengen, keine gruppenspezifische GPU-Zeit;
   `NVE7` ist die Quadro K1100M unter Nouveau. Feste Kamera und wiederholte
   Ziel-GPU-Läufe stehen noch aus. Siehe
   [Drawcall-Aufschlüsselung](evidence/renderer/pass-drawcall-breakdown-20261020.md).
   Zwei vollständige Optionsprofile und ein Explorationslauf mit deaktivierten
   Surface-/PBR-Maps liefen am 19.10.2026 auf Release `19edc4a`, Intel HD 4600,
   1280×720 und derselben bewegten M01A-Mission. Die Vollprofile lagen im letzten
   150-Frame-Abschnitt bei 40,04 und 52,80 FPS Median, der Maps-aus-Lauf bei
   47,56 FPS. Die Streuung und die inkonsistente Rangfolge verhindern eine
   Zuordnung des Unterschieds zu den Maps; insgesamt gab es 355–467 verworfene
   Simulationstakte. Die Läufe bestätigen die kombinierte OpenGL-Ausführung,
   aber keine stabile Baseline oder RTX-5060-Prognose. Rohdaten und Grenzen:
   [Full-quality NAP profiles](evidence/renderer/full-quality-capture-20261019/README.md).
   Ein armed Full-Options-Lauf pausierte M01A mit F1, startete nach der
   Kamera-Beruhigung mit F9 und exportierte 300 Frames aus einem verifizierten
   NAP-only-Bestand. Mit eingeschalteten Schatten lagen FPS-p50/p95 bei
   40,59/64,77; GPU-p50: opaque 5,49 ms, transparent 1,21 ms, SSAO 1,08 ms,
   Schattenkarte 0,20 ms. Der Missions-Trigger blieb nach der Pause stehen,
   während der kumulative Overload-Zähler weiter von 1606 auf 1866 stieg.
   Das ist ein Diagnoseprofil, keine stabile Baseline; siehe
   [pausiertes Full-Options-Profil](evidence/renderer/paused-full-options-nap-profile-20261019/README.md).
   Vorheriges Profil und beide Wiederholungen samt Logs, CSVs und Manifest:
   [Hi02-Profile auf Intel HD 4600](evidence/renderer/full-quality-profile-repeats-20261019/README.md).
   Das ältere 03bfd87-Profil mit 37,04 FPS Median bleibt ein einzelner
   Diagnosepunkt, kein kontrollierter Vorherwert. Siehe auch
   [Release-Profil mit aktiven Renderoptionen](evidence/renderer/profile-capture-release-smoke-20261018/README.md)
   und [früheres Hi02-Profil](evidence/renderer/asteroid-field-intel-profile-20261019/README.md).
   Am 23.10. lief der Release-Client erstmals mit allen Renderoptionen auf
   OpenGL/NVIDIA RTX 5060 bei 1280×720. Drei bewegte Hi02-Aufnahmen schwankten
   zwischen 156,1 und 205,7 FPS p50 und sind keine Baseline. Ein vierter F1/F9-
   Capture hielt die Simulations-Tick-Zahl konstant; dort lagen Frameintervall-
   p50/p95 bei 1,20/1,84 ms, Opaque-GPU-p50 bei 0,033 ms und Transparent-GPU-
   p50 bei 0,113 ms. Das pausierte Profil enthält das Menü und laufende
   Shaderanimationen. Dieser Lauf bestätigt Hardware-GL und GPU-Timer auf der
   RTX, aber keine Bildqualität über Szenen hinweg. Vorher stürzte der Start am
   NVIDIA-String `4.3.0 NVIDIA …` ab, weil der Parser `3.0` als Minor-Version
   las; der Parser akzeptiert jetzt optionale Release-Komponenten. Profil,
   Screenshots, Manifest und Paket-Hashes:
   [RTX 5060 Hi02 Runtime-Profil](evidence/renderer/rtx5060-hi02-profile-20261023/README.md).
   Resize, Minimize/Restore, Kontextverlust, Shaderfehler
   und Ressourcenfreigabe wiederholt prüfen.
8. **Release-Abnahme.** Linux und Windows auf dokumentierten GPUs/Treibern
   vergleichen, Profile/Optionen beim Neustart und live prüfen, Fallbacks für
   fehlende Fähigkeiten validieren und NAP-only-Testpakete auf Herkunft,
   Manifest und Hashes prüfen. Ein self-contained Windows-x64-Client wurde am
   23.10.2026 unter Wine auf SDL3/OpenGL 4.6 (Mesa Intel Iris Xe) gestartet.
   Nach verifiziertem Mount des NAP-Snapshots erreichte er `UI: Interface
   loaded`, spawnt in Hi02 und erzeugte einen internen 1280×720-OpenGL-Readback.
   Das belegt den Windows-Apphost-, UI- und Szenenpfad unter Wine, aber keinen
   nativen Windows-Treiber oder eine visuelle Qualitätsabnahme; die dynamische
   Kampfaufnahme ist kein fixes A/B. Der vollständige MinGW-Cross-Build bleibt
   offen, da `x86_64-w64-mingw32-gcc-posix` und `g++-posix` fehlen. Befehle,
   NAP-Hashes, Bild und Laufzeitgrenzen:
   [Windows-x64 Wine runtime probe](evidence/renderer/windows-wine-runtime-20261023/README.md).

## Reihenfolge und Abschlusskriterien

| Schritt | Arbeit | Fertig, wenn |
|---|---|---|
| A | Farbvertrag und HDR-Eingänge | Alle Szenen-Shader verwenden dieselben dokumentierten Farbregeln; Material-, Alpha- und Clear-Fixtures bestehen und HDR/LDR-Referenzbilder sind vergleichbar. |
| B | IBL und Materialqualität | Metall, Lack und nichtmetallische Flächen auf Schiff, Basis, Planet und DFM visuell geprüft sind; Cubemap-Richtung, Roughness und GPU-Kosten dokumentiert sind. |
| C | Schatten und dynamische Effekte | Beleuchtungs- und Effektpfade eine kontrollierte Retail-Szenenmatrix bestehen und die Kostenbudgets bekannt sind. |
| D | Render-Graph und Lifecycle | Passverträge mit realen Backend-Operationen übereinstimmen; Pflichtausgaben werden von `SystemRenderPassExecution.End` zurückgewiesen, wenn sie fehlen, und optionale Attachments dürfen ausbleiben (Patch 2387; `EndRejectsMissingRequiredColorAttachmentWrite` und `EndAllowsMissingOptionalDepthAndStencilWrites`). Resize, Fehler und Wiederherstellung müssen weiterhin ohne Ressourcen- oder Zustandslecks ablaufen. |
| E | Vulkan/SDL_GPU | Der vollständige Client- und Editorpfad läuft mit denselben Kernmaterialien; GL/Vulkan-Bild- und Lifecycle-Vergleich ist dokumentiert. |
| F | Stabilität/Performance/Release | Linux-/Windows-Matrix, langfristige Profile, Fehlerpfade und NAP-only-Paketprüfung dokumentiert und reproduzierbar sind. |

Die fachliche Reihenfolge entspricht dem ausführlicheren
[Grafik-Umsetzungsplan](graphics-implementation-plan.md). Änderungen am Client
bleiben patch-only in `patches/`; nach jeder Änderung muss eine vollständige
Overlay-Rekonstruktion erfolgen. NAP-Container für Client-/Editor-Laufzeitprüfungen
werden ausschließlich aus Dateien unter `Data/NAP/` gebaut.

Patch `2340-backend-neutral-depth-function.patch` and `2341-neutralize-wrap-and-vertex-enums.patch` also passed a Release NAP-only startup smoke on OpenGL 4.5 / Mesa llvmpipe: the application loaded game data, initialized the interface, and rendered the main-menu scene. The 13 archive hashes and archive contents were checked against the active manifest; no loose `DATA` directory was present. Capture and runtime boundaries: [`backend enum NAP smoke`](evidence/renderer/neutral-enums-nap-smoke-20261018/README.md). This startup image does not replace a fixed-scene before/after GL capture.

## Aktueller Renderer-Fix (2026-10-18)

`DepthFunction` wurde im OpenGL-Backend bisher nur bei der Kontextinitialisierung
gesetzt. Spätere Anforderungen für `Less` und `LessEqual` erreichten deshalb den
GPU-Zustand nicht. Patch `2340-backend-neutral-depth-function.patch` ordnet die
Vergleiche backendneutralen Enum-Werten zu, mappt sie im OpenGL-Backend und
wendet Änderungen bei `ApplyState` an. Ergänzend löst er Vertexformate und
Textur-Wrap-Modi von GL-Konstanten und mappt diese erst im GL-Backend. Dreizehn
Regressionstests prüfen die Mappings und ungültige Enumwerte. Eine GL-Frame-
Capture-Abnahme folgt mit der Renderer-Szenenmatrix.

Der HDR-NAP-Lauf zeigte einen doppelten Letterbox-Versatz: Wenn SSAO in ein
Zwischenziel schreibt, muss dessen Viewport bei `(0,0)` beginnen. Der Aufrufer
übergibt für die THN-Szene einen Drawable-Offset von `(0,101)` bei einer
Zielgröße von `1280x517`; dieser Offset wurde fälschlich auch auf das lokale
SSAO-Ziel angewendet. Patch `2333-ssao-offscreen-local-viewport.patch` setzt den
offset auf Null für Zwischenziele und behält ihn für den direkten finalen
Drawable-Pass.

Der Client-Build und beide Offset-Regressionstests waren erfolgreich (0 Fehler;
der Build meldet bestehende Compilerwarnungen). Der erneute NAP-only-HDR-Lauf
wurde mit 13 frisch aus `Data/NAP/` gebauten und vollständig verifizierten
Archiven ausgeführt; das App-Verzeichnis enthielt kein loses `DATA` oder `data`.
Die Laufzeit erreichte `Finished loading game data`, `Interface loaded` und
`Entering system FP7_system`. Der Bildvergleich misst vor dem Fix sichtbare
Bildzeilen `202–516` und danach `101–617`; damit stimmen die Bildgrenzen mit dem
absichtlichen Letterbox-Viewport überein. Die Aufnahmen und Manifest-Provenienz
liegen unter [`SSAO intermediate viewport HDR regression`](evidence/renderer/ssao-intermediate-viewport-hdr-20261018/README.md).
Der Nachweis gilt für OpenGL/Mesa llvmpipe und ersetzt keine Abnahme auf weiteren
Treibern oder GPUs.

Patch `2345-opengl-texture-region-readback.patch` vervollständigt außerdem den
synchronen `Texture2D.GetData`-Vertrag: Mip-Level, optionale Rechtecke,
Zieloffset und Elementanzahl werden validiert und angewendet. Desktop-GL liest
die ausgewählte Mip-Ebene direkt mit `glGetTexImage`; GLES nutzt ein temporäres
FBO, stellt getrennte Read-/Draw-Framebufferbindungen, Pixel-Pack-Alignment
und PBO-Bindung wieder her und liest BGRA8 über RGBA mit nachfolgendem
Kanalaustausch. Komprimierte Formate werden gezielt abgewiesen, da dieser Pfad
sie nicht dekomprimiert. Patch `2346-gl-texture-readback-smoke.patch` ergänzt
einen separaten Runtime-Probe ohne Freelancer-Daten; er besteht auf Mesa/OpenGL
mit Intel HD 4600 für Mip 1, Teilrechteck, Offset/Count, Pixelwerte und
ungültige Argumente. Editor-Export und GLES-Abnahme bleiben offen.

Patch `2348-offset-soft-particle-viewport-uvs.patch` zieht bei der
Soft-Particle-Tiefenabtastung den tatsächlichen OpenGL-Viewportursprung ab.
`CurrentViewport.Y` ist oben-links-basiert; für den Backbuffer wird es anhand
der Drawable-Höhe in den unteren GL-Ursprung umgerechnet. Für lokale
Offscreen-Ziele bleibt der lokale Viewportursprung maßgeblich. Der GLSL-Dump
bestätigt, dass `SV_Position` als `gl_FragCoord` übersetzt wird. Overlay-Aufbau
bestand mit 965 Dateien; der Release-Build bestand mit 0 Fehlern und 131
Warnungen. Mit dem SHA-256-geprüften 13er-NAP-Manifest
`lancer-softparticle-20261018` lud der Release-Client auf Intel HD 4600 die
Spiel-Daten, stellte den Hi02-Spielstand wieder her und betrat das System.
Eine Bildabnahme der Depth-Kanten und eine kontrollierte Soft-Particle-ON/OFF-
Messung sind weiterhin offen. Ein erster OFF/ON-Smoke mit festem Kamera- und
Renderzustand zeichnet die angehängte `atmosphereburn.ale` nahe Atka auf und
zeigt eine lokale Änderung im Partikelrauch. Die Partikel- und
Weltpopulationen sind zwischen den Läufen nicht vollständig identisch; der
Vergleich allein kalibriert daher weder den Depth-Fade noch belegt er allgemeine
Partikel-/Beam-Abdeckung oder GPU-Kosten. Ein Distanz-Sweep mit 0,05, 2 und 20
zeigt zusätzlich eine zunehmende lokale Reaktion am Rauch-Schiff-Übergang;
Planetenkante und HUD bleiben weitgehend stabil. Die Sweep-Messung belegt die
Wirksamkeit des Reglers, aber keine genaue Fade-Kurve. Siehe [Atka
atmosphere-burn A/B]
(evidence/renderer/soft-particle-atka-burn-ab-20261026/README.md).

Patch `2358-guard-ambient-only-material-lighting.patch` behebt einen Crash beim
Zeichnen opaker Materialien mit aktivem Ambient-Licht und ausgeschalteter
Dynamikbeleuchtung: `Lighting` besitzt in diesem gültigen Pfad keine
`SourceLighting`-Referenz. `RenderMaterial.SetLights` überspringt deshalb die
Quelllichtschleife, wenn keine Quellbeleuchtung gesetzt ist. Ein NAP-only-Lauf
mit dynamischer Beleuchtung aus erreichte `FP7_system` und zeichnete die Szene
ohne diesen Crash.

Die Pause-Schaltflächen waren im ersten Lauf leer, obwohl die TTF-Dateien
vorhanden waren. Das Log meldete fehlende String-IDs und Resource-DLLs. Die DLLs
lagen im NAP unter `EXE/`, die erzeugte `librelancer.ini` forderte sie am
Paketstamm an. Patch `2359-librelancer-resource-dll-exe-fallback.patch` lässt
`FreelancerIni` bei dieser Konfiguration zusätzlich unter `EXE/` suchen. Der
NAP-only-Nachlauf zeigt alle fünf Pause-Beschriftungen; die vorher fehlenden
String-IDs und `Dll:`-Warnungen treten nicht mehr auf. Vorher-/Nachherbilder,
Manifest und Laufzeitgrenzen stehen unter
[`Resource-DLL UI smoke`](evidence/renderer/resource-dll-nap-smoke-20261018/README.md).

Patch `2361-render-effects-options-layout.patch` verkleinert die HDR-/Bloom-
Trefferflächen und ordnet alle Effektoptionen in den 450-Einheiten-Rahmen ein.
Der Release-NAP-Lauf zeigt alle Regler einschließlich des unteren Bloom-Kernels
innerhalb des Rahmens. Der Exposure-Thumb bewegte sich nach einem Scroll-Schritt
über dem Regler sichtbar, HDR blieb aktiv. Die Oberfläche zeigt keinen
numerischen EV-Wert; Bloom-Kalibrierung und GPU-Kosten bleiben offen. Die
Laufzeitbilder und Paketprüfungen stehen unter
[`Effects-Layout Live Smoke`](evidence/renderer/render-effects-options-layout-live-20261018/README.md).

Ein frischer Release-NAP-Lauf nach dem gemeldeten Absturz reproduzierte den
Ambient-only-Pfad mit ausgeschalteter Dynamikbeleuchtung und erreichte
`FP7_system`, ohne `RenderMaterial.SetLights`-Ausnahme. Derselbe Build zeigte
die Station bei aktiviertem Dynamiklicht beleuchtet; beim
Abschalten im Optionsmenü wurde sie nach der Rückkehr ins Spiel dunkel. Das
stützt die Diagnose, dass die frühere Intro-Dunkelheit mit deaktivierter
Dynamikbeleuchtung zusammenhing. Die Kamerapositionen der Startaufnahmen
weichen ab; sie sind keine pixelgenaue Lichtabnahme. NAP-Manifest, Build- und
Laufzeitnachweis sowie Bilder stehen unter
[`Intro lighting smoke`](evidence/renderer/dynamic-lighting-intro-smoke-20261018/README.md).


## SDL_GPU-Probe

`lancer --sdl-gpu-smoke` initialisiert SDL3, erstellt ein SDL_GPU-Gerät,
beansprucht ein Fenster ohne OpenGL-Flag und erwirbt ein Swapchain-Bild. Der
normale Shader-Build erzeugt ein SPIR-V-Vertex-/Fragmentpaar. Der Probe lädt
einen interleavten Vertexbuffer aus `FLOAT3`-Position mit Clip-Space-Tiefe und
`FLOAT2`-UV über
einen Transferbuffer hoch und richtet das Vertexlayout ein. Zusätzlich lädt er
einen bekannten 4×4-BC5-Block mit konstanten Normal-XY-Werten hoch, bindet
einen Nearest-Sampler und rekonstruiert die Z-Komponente im Fragmentshader.
Ein geprüftes D32-Depth-Target wird auf Swapchain-Größe angelegt und im Pass
mit `LESS` sowie Depth-Write verwendet. Ein zweiter Draw gleicher Tiefe bindet
eine andere BC5-Textur; die Pixelabnahme muss den ersten Draw behalten. Damit
weist derselbe Readback auch nach, dass Depth-Target, Depth-Test und Depth-Write
wirksam sind. Vor der Anlage wird die Formatfähigkeit des SDL_GPU-Geräts
abgefragt. Der Shadercompiler übergibt nun die aus SPIR-V
reflektierten Sampler-, Storage- und Uniformbuffer-Zahlen korrekt an SDL_GPU;
zuvor blieben diese Felder trotz vorhandener Reflektion auf null.

Nach dem Draw lädt ein Download-Transferbuffer den mittleren Swapchain-Pixel
zurück. Der Probe wartet auf das Fence und vergleicht den Pixel mit der
bekannten rekonstruierten Normalfarbe. Damit sind Shader-Pipeline, Vertexbuffer und -layout,
BC5-Textur-Upload, Samplerbindung, Fragment-Sampling, Normalrekonstruktion, Pixel-Readback und
Präsentation auf SDL_GPU praktisch geprüft. Der Probe enthält weiterhin keine
Freelancer-Spielshader, Skinning, Materialauflösung oder Spiel-/Editor-Szenen;
er ersetzt die SDL_GPU-Spike-Abnahme aus P5 nicht.

Am 18.10.2026 bestand der Release-Client den Probe auf Mesa/Vulkan mit Intel
Haswell sowie auf Lavapipe. Beide Läufe lieferten bei 640×360 den Mittelpunkt
`(204, 153, 226, 255)` innerhalb der UNORM-Toleranz. Mesa meldet
unvollständige Haswell-Vulkan-Unterstützung. Der konstante BC5-Block prüft den
komprimierten Formatpfad, aber keine Freelancer-Texturen, Tangentenbasis,
Freelancer-FVF-Layouts oder Bildqualität in einer Spielszene.

Der erweiterte Depth-Probe bestand am selben Tag erneut mit beiden Treibern.
Er prüft den Mittelpunkt nach zwei überlappenden, gleich tiefen Draws mit
unterschiedlichen BC5-Texturen; `(204, 153, 226, 255)` bestätigt, dass der
zweite Draw durch `LESS` abgewiesen und der erste Depth-Wert geschrieben wurde.
Der Release-Build bestand mit 0 Fehlern und 180 Warnungen. Das bleibt ein
SDL_GPU-API-Probe und kein Port des Freelancer-Rendergraphen.

Der folgende Probe-Schritt rendert den BC5-Draw in ein samplebares
`R16G16B16A16_FLOAT`-Farbziel. Der Fragmentshader schreibt RGB-Werte über 1;
ein zweiter Pass liest diese Werte zurück und wendet die ACES-Fitted-Kurve an,
bevor er in die SDR-Swapchain zeichnet. Das abschließende Pixel-Readback prüft
damit Ressourcenformat, Offscreen-Pass, Depth-Ziel, Textursampling, HDR-Werte
über 1, Tonemapping und Präsentation zusammen. Der Release-Smoke lief auf
Mesa/Vulkan Intel Haswell und Lavapipe bei 640×360; beide lieferten den für die
ACES-Abbildung erwarteten Mittelpunktpixel `(226, 214, 230, 255)` innerhalb
der Format-Toleranz.
Der Vertexbuffer verwendet jetzt den Freelancer-FVF3-Interleave
Position/Normal/UV (3/3/2 Floats); der Shader bildet daraus eine TBN-Basis und
wendet die BC5-Normalmap an. Der synthetische Meshdraw nutzt außerdem ein
16-Bit-Indexbuffer mit `first_index=1` und `vertex_offset=3`; davor liegen
absichtlich degenerierte Dummy-Vertices, sodass ein fehlender Base-Vertex-Offset
keine sichtbare Fläche erzeugt. Der 18.10.2026-Release-Lauf auf Mesa/Vulkan mit
Intel Haswell bestand mit Mittelpunktpixel `(226, 214, 230, 255)`. Das prüft den
Drawvertrag, aber keine echten VMesh-Assets, Produktionsshader, DFM-Skinning,
Materialauflösung oder Freelancer-Spiel-/Editor-Szenen. Haswell-Vulkan-
Unterstützung ist laut Mesa unvollständig. Befehls- und Buildnachweis:
[`SDL_GPU FVF3 normal-map smoke`](evidence/renderer/sdl-gpu-fvf3-normal-smoke-20261018.md).

Die Shader-Bundles enthalten jetzt für SPIR-V die kompaktierten SDL_GPU-
Bindungsnummern und zusätzlich die Zuordnung von den bisherigen Slots. Der
Compilerlauf über alle 41 in Projektdateien registrierten Shaderbeschreibungen
und ihre Varianten war erfolgreich. Im PBR-Bundle wurden 512 Permutationen
erzeugt; die SPIR-V-Bindungen und serialisierten Slotmaps stimmen überein.
Der Vulkan-Smoke liest das neue Format und besteht mit dem bekannten
RGBA16F-/Depth-/BC5-Readback. Er lädt außerdem die vom Client gewählte Variante
des eingebetteten Freelancer-PBR-Bundles, erstellt daraus eine SDL_GPU-Pipeline,
zeichnet ein FVF3-Dreieck und prüft einen ausgelesenen PBR-Pixel gegen die
erwartete lineare Materialfarbe. Der PBR-Pfad verwendet jetzt einen interpolierten
View-Vektor und bündelt UV-Selektoren im PBR-Parameterblock. Damit benötigen
seine Fragmentvarianten drei Uniformblöcke ohne Schatten und vier mit Schatten,
innerhalb des SDL_GPU-Limits. Das belegt weiterhin keine Ausführung der echten
Freelancer-Meshes oder -Materialdaten und keinen Renderer-Bindungspfad im
SDL_GPU-Spielrenderer. `SDL3GpuShaderProgramReader` now owns the versioned SPIR-V payload and slot-map reader used by the SDL_GPU probe; it checks descriptor remaps against compact SPIR-V bindings before shader creation. This gives a production backend the same validated shader input contract without claiming that the renderer is ported.

The new `--sdl-gpu-shader-bundle-audit` command read all embedded bundles in `AllShaders`: 25 bundles and 3,487 feature variants, all with version-2 slot maps and no legacy or empty entries. It validates payload parsing and slot-map consistency, not 3,487 device pipelines. The run is documented in [`SDL_GPU production shader bundle audit`](evidence/renderer/sdl-gpu-production-bundle-audit-20261018.md). A fresh Release run on Mesa/Vulkan Intel Haswell parsed both PBR variants and retained the expected BC5, PBR and shadow readback pixels; the run details are in [`SDL_GPU shader bundle reader smoke`](evidence/renderer/sdl-gpu-shader-reader-smoke-20261018.md). Details: [`SDL_GPU production PBR draw`](evidence/renderer/sdl-gpu-production-pbr-draw-20261018.md).

The `--sdl-gpu-shader-compile-audit` command now creates and releases both
shader stages for every nonempty production variant through SDL_GPU on the
active device. Mesa/Vulkan Intel Haswell accepted all 3,487 variants (6,974
shader stages). This confirms SPIR-V driver compilation and the declared
per-stage resource counts for the current embedded catalog. It does not create
graphics pipelines for every vertex layout or prove draw compatibility; those
contracts and the game renderer backend remain open. See
[`SDL_GPU production shader compile audit`](evidence/renderer/sdl-gpu-production-shader-compile-audit-20261018.md).

The `--sdl-gpu-production-pipeline-audit` command then created and released
3,487 SDL_GPU graphics pipelines across the same 25 production bundles. Vertex
attribute locations and 32-bit scalar/vector formats are reflected from SPIR-V;
the probe uses a synthetic packed input buffer description and an RGBA8 color
target. This confirms SDL_GPU pipeline creation for every current shader pair,
but does not draw with retail Freelancer vertex buffers, material textures,
depth targets or render-target formats. The separate PBR FVF3 smoke remains the
draw-level evidence. See
[`SDL_GPU production pipeline audit`](evidence/renderer/sdl-gpu-production-pipeline-audit-20261018.md).

Der 18.10.-Smoke lädt nun zusätzlich die Produktionspermutation
`PBR_VIEW_VECTOR | SHADOWMAP` (Featuremaske 768). Zwei Draws derselben
Permutation verwenden dieselbe synthetische Beleuchtung und Geometrie; nur der
Inhalt der samplebaren D32-Tiefenkarte wechselt zwischen 0,6 und 0,4 bei
Empfängertiefe 0,5. Der Shader berücksichtigt nun, ob das Backend OpenGLs
`[-1,1]`-Clipbereich oder Vulkan/SDL_GPU's `0..1`-Clipbereich verwendet. Der Pixel
wechselt von `(54, 33, 9, 255)` zu `(0, 0, 0, 255)`. Das weist nach, dass der
Shader auf Vulkan tatsächlich die Tiefenkarte für die Lichttransmission
samplet. Der Spielrenderer besitzt weiterhin seinen separaten OpenGL-
Schattenpass; eine SDL_GPU-Ausführung des Spiel-Rendergraphs, echte Assets,
Skinned Meshes und Szenen bleiben offen. Eine NAP-only-OpenGL-Abnahme des
unveränderten Depth-Mappings ist nach der gemeinsamen Shaderänderung noch
erforderlich. Details und Grenzen stehen im
genannten Produktions-PBR-Nachweis.

## Backend-Grenzen

Der Screenshotpfad ist von SDL2/SDL3 nach `RenderContext.ReadBackbuffer`
verlagert. Das Render-Backend besitzt damit Format und Zugriff des Backbuffers;
die Plattformebene ruft keine OpenGL-Read-Funktionen mehr auf. OpenGL liest
BGRA8 aus dem Default-Framebuffer. Read-Framebuffer, Default-Framebuffer-Lesequelle,
Pixel-Pack-Puffer und Pack-Alignment werden nach dem Zugriff wiederhergestellt;
dadurch bleibt der CPU-Zielpuffer unabhängig vom vorherigen GPU-Readbackzustand dicht gepackt. Das Null-Backend liefert für Headless-Aufrufe einen
definierten leeren Pixelbereich. Der Vertrag ist eine Grundlage für weitere
Backends, aber noch kein Vulkan-/SDL_GPU-Nachweis. Screenshot-Readback ist
synchron und sollte bei häufigen Aufnahmen später über einen asynchronen
Readback-Pfad ergänzt werden.


## Dynamische Asteroiden-Effekte

`particle_effect` aus `Asteroidarch.ini` wird nun geparst, über `Effects.ini`
aufgelöst und als `ParticleEffectRenderer` an dynamische Asteroiden angehängt.
Der Renderer verwendet die normale Renderoption für Partikeleffekte und
übernimmt die konfigurierte Effektlichtkurve. Parser-Regressionen decken die
Badlands-/Lava-Namen sowie das optionale Fehlen des Eintrags ab. Der fokussierte
Testlauf besteht (3/3), der Release-Client-Build besteht (0 Warnungen, 0 Fehler).
Ein NAP-only Release-Start lädt Daten und UI bis `FP7_system`; dabei tritt keine `particle_effect`-Parsewarnung mehr auf. FP7 zeigt keine dynamischen Asteroiden, daher steht der sichtbare Effekt-Laufzeittest noch aus. Details:
[`Dynamic asteroid effects`](evidence/renderer/dynamic-asteroid-effects-20261018/README.md).

## Vollständiger NAP-only-Spielstart mit Renderer-Optionen (2026-10-19)

Ein Release-Lauf mit 13 aus `Data/NAP/` gepackten und verifizierten NAPs lud
Spieldaten und UI, initialisierte 53 Systeme und betrat `FP7_system`; die
M01A-Intro-Trigger liefen weiter. HDR, Normalmaps, ergänzende PBR-Maps,
Umgebungs-Cubemaps, diffuse IBL, dynamische Lichter, Schatten, Bloom und Soft
Particles waren gleichzeitig eingeschaltet. Es gab keine Crashmeldung und
keine `RenderMaterial.SetLights`-Ausnahme. Das belegt den Start des kombinierten
Optionssatzes mit vollständigen Paketdaten, jedoch keine Einzelwirkung oder
visuelle Qualität der Effekte. Ein späterer Frame-Capture zeigt Station, Schiffe,
Nebel, Sterne und Explosion in der M01A-Intro-Szene; er ist kein Ein/Aus-A/B und
belegt keine FPS. NAP-Manifest, Paketverifikation, Bild und Laufzeitgrenzen stehen unter [`Vollständiger NAP-only-Renderer-Lauf`](evidence/renderer/nap-full-runtime-20261019/README.md).

Ein SDL3-NAP-Lauf mit dem aktuellen self-contained Client bestätigte am
23.10.2026 außerdem den vollständigen Hi02-Spielpfad auf der RTX 5060: Der
verifizierte 13-Paket-Snapshot lud alle 53 Systeme, der lokale Client betrat
Hi02 und las einen 1280×720-Space-Frame zurück. `--invulnerable=on` hielt den
Testcharakter während des Starts am Leben. Die Aufnahme zeigt HUD, Schiff,
Nebel und Kampf-/Projektil-Effekte. Sie ist kein fester Kamera-A/B und misst
weder die Einzelwirkung der Renderoptionen noch Retail-Treue oder FPS. Log,
Manifest-Prüfung und Capture stehen unter
[Hi02 SDL3 NAP runtime auf RTX 5060](evidence/renderer/hi02-rtx5060-sdl3-nap-runtime-20261023.md).

Patch 2524 ergänzt den Live-Schalter für Legacy Environment Maps im Performance-
Panel; Patch 2526 verschiebt die SSAO-Regler, damit Checkbox und Radius nicht
überlappen. Der SDL3-Release-Lauf auf der RTX 5060 zeigt den getrennten
Schalter. Ein Klick über `Game.ApplySettings` änderte und speicherte den Wert
sofort. Ein pausierter Off/On/Repeat-Lauf in der Cityscape-Raumansicht änderte
im linken Szenenstreifen 0,00745 % der Pixel; wiederholte Off-Aufnahmen änderten
0,01287 %. Die Szene enthält kein isoliertes PBR-Schiff mit bekannter Envmap-MAT
und ist deshalb keine Feature-Abnahme. Ein fester Kamera-Vergleich an einem
geeigneten PBR-Schiff bleibt offen. Siehe
[Legacy environment maps live option](evidence/renderer/legacy-environment-maps-live-ui-20261023/README.md).

Ein NAP-only Same-session-A/B im LancerEdit-ModelViewer lädt LI-Elite und
`envcube_sun` aus dem aktiven NAP-Setup und schaltet Legacy-Environment-Maps
im selben Fenster zwischen ON und OFF. Im festen Modellcrop (430×215 Pixel)
änderten sich 32.908/92.450 Pixel (35,60 %; RGB-RMSE 12,1657; RGB-MAE
5,9153). ON-Wiederholung und Hintergrundkontrollen waren pixelidentisch.
Damit ist die Live-Wirkung des ModelViewer-Schalters auf dem RTX-5060-
OpenGL-4.3-Pfad bestätigt; Retail-Kalibrierung und Ingame-Qualität bleiben
gesonderte offene Abnahmen. Siehe
[Legacy environment-map ModelViewer A/B](evidence/renderer/legacy-environment-map-modelviewer-ab-20261023/README.md).

Ein zusätzlicher NAP-only-Lauf mit HDR, Normalmaps und Surface-PBR-Maps aktiv
und Bloom, SSAO sowie Schatten deaktiviert startete am 19.10. auf Mesa OpenGL
4.6 / Intel HD 4600 über den nativen Wayland-Treiber und betrat Hi02. Der
Test-Save steht in `Data/NAP/.runtime-test-stage/illum-detail-hdr-20261019/`.
Ein Folgeabgleich am 19.10. bestätigte alle Größen, SHA-256-Werte und
Inhaltsversionen der 14 Archive; `planet-hdr-profile.nap` ist Version 5 und
passt zum Stage-Manifest. Die aktuelle Release-Ausgabe unter
`src/lancer/bin/Release/net10.0` enthält dagegen noch ein älteres Manifest mit
`asteroid-profile` Version 4. `NexusPackageFileProvider.LoadActive` liest das
Manifest neben dem gestarteten Apphost (`AppContext.BaseDirectory`); der
`freelancer_path`-Wert und der Logpfad bestimmen diesen Paketordner nicht. Der
Stacktrace allein nennt den Apphost-Pfad nicht, daher bleibt die konkrete
Herkunft des ursprünglichen Fehlstarts unbestätigt. Ein kontrollierter Start
von `application/lancer` mit gesetztem .NET-10-Runtimepfad meldete keinen
Paketfehler, blieb aber nach `SDL: Using SDL3` vor OpenGL- und Spieldatenstart
stehen. Er belegt keine Materialdarstellung. Patch 2453 ergänzt Manifest-ID,
Snapshot- und Paketpfad zur Versionsfehlermeldung; der Test deckt diese Angaben
ab. Der Xwayland-Displaypfad hing bei einfachen X11-Abfragen; Wayland umging
zuvor dieses Problem. Der erste geladene Spawn verwendete die in `newplayer.fl` gespeicherte
Rotation nicht: `NetCharacter` setzte `Quaternion.Identity`, `SaveWriter` ließ
das Euler-Feld aus. Patch 2435 erhält die Rotation beim Laden und Speichern.
Der NAP-only-Hi02-Capture zeigt Cella Dor mit HDR, Normalmaps und Surface-PBR;
die Szene und Laufzeitgrenzen stehen unter
[`Hi02-Planetenansicht`](evidence/renderer/hi02-save-orientation-20261019/README.md).
Ein HDR-aus-Wiederholungslauf lud die Spieldaten, erreichte aber vor Timeout
nicht `UI: Interface loaded`; ein valider HDR-A/B steht deshalb noch aus.

## DetailMap-PBR-Abdeckung (2026-10-19)

`DetailMapMaterial` übergibt MAT-Metallic-/Roughness-Faktoren und -Sampler sowie ergänzende Surface-PBR-Bindungen an den vorhandenen PBR-Materialpfad, wenn Beleuchtung aktiv ist. Die diffuse Detailtextur bleibt als PBR-Detail-Layer gebunden; Kachelrate, UV-Spiegelung und MAT-`Ac` als Faktor der ambienten Lichtbeiträge werden übernommen. Ein MAT-`NmSampler` wählt jetzt ebenfalls diesen PBR-Pfad, damit die Normaltextur bei aktivem Licht tatsächlich gebunden wird; ohne Beleuchtung bleibt der PBR-Pfad aus. Ein Regressionstest deckt diese Auswahlbedingung ab. Ohne aktive MAT-Normal-, Metallic- oder Roughness-Daten verwendet das Material weiterhin den bisherigen DetailMap-Shader. Der Release-Build und das SDL_GPU-Produktionspipeline-Audit waren erfolgreich (3495 Pipelines). Der Offscreen-Vulkan-Draw-Smoke konnte das Fenster wegen der fehlenden Erweiterung `VK_EXT_headless_surface` nicht übernehmen. Eine visuelle Laufzeitabnahme dieser Änderung steht daher noch aus.

`DetailMapPbrRoutingTests` prüft jetzt dieselbe MAT-Normalmap-Auswahlbedingung
für `DetailMapMaterial`, `Masked2DetailMapMaterial`, `IllumDetailMapMaterial`
und `DetailMap2Dm1Msk2PassMaterial`: beleuchtet führt der MAT-Sampler in den
PBR-Pfad, unbeleuchtet bleibt der Legacy-Pfad aktiv. Das bestätigt die
Routing-Entscheidung, aber nicht den tatsächlichen GPU-Sampler-Draw.

Ein neuer NAP-only-Spielstart mit dem aktualisierten Release-Client, dem geprüften
14-Paket-Manifest und dem Hi02-Testsave blieb am 19.10.2026 unmittelbar nach
`SDL: Using SDL3` stehen. Der Log enthält weder OpenGL-Initialisierung noch
Spiel- oder Capture-Frames; der gestartete Prozess wurde beendet. Dieser Versuch
lief über `WAYLAND_DISPLAY=wayland-0` und belegt keine Materialdarstellung.

## Masked2DetailMap-PBR-Abdeckung (2026-10-19)

`Masked2DetailMapMaterial` verwendet bei aktiver Surface-Normal-, Metallic-
oder Roughness-Zuordnung jetzt den PBR-Pfad. Er erhält die Legacy-Auswahl der
beiden Detailkarten anhand des Diffuse-Alpha, beide Kachelraten, UV-Spiegelung
und MAT-`Ac`. Der zweite Detail-Sampler nutzt Slot 9; die gemeinsame
RenderContext-Texturslotkapazität und der SDL_GPU-Diagnosebinder berücksichtigen
diesen Slot. Ohne PBR-Eingaben bleibt der Legacy-Shader aktiv. Release-Build
bestanden (0 Fehler, 168 Warnungen); der Produktionspipeline-Audit erstellte
und gab 3495 Pipelines frei. Visuelle Laufzeit- und Materialabnahme bleibt
offen, da der aktuelle Displaystart vor OpenGL-Initialisierung hängen bleibt.

## IllumDetailMap-PBR-Abdeckung (2026-10-19)

`IllumDetailMapMaterial` führt MAT-Normal-, Metallic- und Roughness-Maps,
Faktoren sowie Surface-Bindings an den PBR-Pfad weiter. Die erste Detailkarte
moduliert weiterhin die diffuse Textur. Die zweite wird wie im Legacy-Shader
mit der unveränderten Diffuse-Textur kombiniert und ihr Alpha mischt das
unbeleuchtete Illum-Ergebnis über das PBR-Lichtresultat. UV0, beide Kachelraten,
UV-Spiegelung und `Ac` bleiben erhalten. Ohne PBR-Daten läuft der Legacy-Shader.
Das Diffuse-Alpha bleibt hier eine Glow-Mischmaske; die automatische DXT1-
Schnittmaske und die sonst übliche PBR-Vertexfarbe sind für diesen PBR-Pfad
deaktiviert, wie im Legacy-Illum-Shader.
Die gemeinsamen PBR-Featureflags werden als Bitmaske dekodiert, damit diffuse
IBL bei aktivierten Detail-Features eingeschaltet bleibt. Der Release-Build
bestätigt die Shader- und C#-Kompilierung; eine visuelle Abnahme der
Illum-Mischung steht noch aus.

## DetailMap2Dm1Msk2Pass-PBR-Abdeckung (2026-10-19)

`DetailMap2Dm1Msk2PassMaterial` führt jetzt bei MAT- oder Surface-PBR-Daten
seine Normal-, Metallic- und Roughness-Zuordnungen in den PBR-Pfad. Der
`Dm1`-Detail-Layer bleibt wie im Legacy-Shader durch `Dt.a < 0.99` maskiert;
UV0, Kachelrate, UV-Spiegelung und `Ac` bleiben erhalten. Das Diffuse-Alpha
wird dabei als Materialmaske und nicht als DXT1-Schnittkante behandelt,
Vertexfarben bleiben wie im Legacy-Shader unberücksichtigt, und die Ausgabe
bleibt deckend. Ohne PBR-Daten bleibt der Legacy-Shader aktiv. Der Release-Build
bestand mit 119 vorhandenen Warnungen und 0 Fehlern; die Overlay-Prüfung
rekonstruierte 1.115 Dateien. Visuelle Laufzeitabnahme ist offen.

## LOD-Fade im PBR-Pfad (2026-10-20)

Asteroidenfelder übergeben LOD-Überblendungen über `RenderCmdType.MaterialFade`.
Der Legacy-Shader wertet `FadeRange` anhand der View-Distanz aus, der PBR-Shader
ließ diesen Alpha-Fade bisher aus. `PBRParameters` trägt `FadeRange` jetzt in
einem 160-Byte-Uniformblock; `PBR.frag.hlsl` verwendet dieselbe View-Distanz-
Überblendung. Der CommandBuffer setzt den Fade-Zustand nun für jeden Draw neu
und löscht Fade-Bereichswerte bei normalen Materialbefehlen, damit ein Fade nicht
auf nachfolgende Draws durchschlägt. Die Shaderpermutationen wurden beim
gezielten Testbuild kompiliert; Layout-, Fade-Zustands- und Materialrouten-Tests
bestanden zusammen (22/22). Eine visuelle Abnahme in einem Asteroidenfeld und
GPU-Kostenmessung stehen noch aus.

## NAP-only Hi02-Lauf unter Xvfb (2026-10-20)

Der frühere Hänger vor OpenGL kam nicht vom NAP-Manifest: GDB zeigte den
Hauptthread in `gtk_init_check()` bei einer blockierten GDK-Wayland-Roundtrip-
Abfrage des nativen GTK-Dialogs. Ein temporäres Xvfb `:99` mit Mesa llvmpipe
und den Umgebungswerten `SDL_VIDEODRIVER=x11`, `GDK_BACKEND=x11`,
`GTK_USE_PORTAL=0` (Wayland-Variablen entfernt) umging den Desktop-Hänger. Der
Release-Client `19edc4a-git (20261019)` lud das aktive Manifest
`illum-detail-hdr-qa-20261019` mit 14 passenden NAP-Archivversionen, erreichte
`UI: Interface loaded` und spawnt im Hi02-System.

Zwei 640x480-Aufnahmen mit Normalmaps, Surface-PBR und HDR jeweils an/aus
liegen unter [Hi02 PBR/HDR llvmpipe Laufzeitbelegen](evidence/renderer/hi02-pbr-hdr-llvmpipe-20261020/README.md).
Sie stammen aus getrennten laufenden Gefechtsframes und sind keine kontrollierte
Pixel-A/B-Abnahme. Ein 300-Frame-Profil lief unter llvmpipe nach 180 Sekunden
ins Zeitlimit; es entstand keine CSV. Daraus folgen keine FPS- oder GPU-Kosten-
Aussagen. Die Release-Laufzeit und Bildausgabe sind damit belegt, während
Materialkalibrierung und Hardware-Performance weiter offen bleiben.

## Nebel im PBR-Pfad (2026-10-20)

Der PBR-Fragmentshader berechnete zuvor Beleuchtung, IBL und Emission, gab die
Farbe aber ohne den Fog-Schritt des Legacy-Pfads aus. `PBR.frag.hlsl` wendet
`ApplyFogLinear` jetzt nach allen linearen Farbbeiträgen und vor HDR-Tonemapping
bzw. LDR-Ausgabe an. Der lineare PBR-Pfad decodiert die Fog-Farbe in HDR und
LDR; der Legacy-Pfad behält seine bisherige Farbbehandlung. Beide verwenden
denselben XYZ-Viewdistanzfaktor; der homogene `w`-Anteil fließt nicht als
scheinbarer Abstand in Nebel und Material-Fades ein. Alpha und Depth-only-Ausgaben bleiben
unverändert. PBR-, Legacy-FVF- und Legacy-Skinned-Shaderfamilien kompilieren
in allen definierten Varianten. Eine feste
Nebelszene mit Material-A/B sowie Retail- und Hardwarevergleich bleibt für die
visuelle Kalibrierung offen. Quellenprüfung und Grenzen:
[`PBR-Nebelfarbpfad`](evidence/renderer/pbr-nebula-fog-20261020.md).

## Synthetischer PBR-Spotlight-GPU-Probe

`lancer --sdl-gpu-pbr-spotlight-smoke` rendert denselben Frontseiten-Draw zweimal
mit dem Produktions-PBR-Shader: einmal innerhalb des Spotkegels und einmal
außerhalb. Der Readback prüft, dass beide Pixel opak sind und der ausgerichtete
Spot sichtbar mehr Licht beiträgt. Damit wird die Vorzeichenkorrektur aus Patch
2488 im echten GPU-Shaderpfad abgenommen. Der synthetische Probe prüft keine
Freelancer-Lichtdaten, Materialbindung oder Lichtpriorisierung in einer Szene.
Der Release-Client und der Probe liefen am 20.10.2026 auf SDL_GPU/Vulkan mit
Mesa Intel Haswell. Der ausgerichtete Spotpixel ergab Luma 241, der umgekehrte
Spotpixel Luma 0; beide waren opak und lagen auf dem Dreieck. Der Treiber meldet
unvollständige Haswell-Vulkan-Unterstützung. Diese Messung belegt die
Kegelantwort auf diesem Treiber, nicht allgemeine PBR-Farbkalibrierung oder
Leistung. Das Vergleichsbild liegt in der
[`Spotlight-GPU-Probe`](evidence/renderer/pbr-spotlight-gpu-smoke-20261020/README.md).

Die Reflektion des kompilierten SPIR-V zeigte für `PBRParameters` den Offset 80
für `PBRPadding`, 96 für `DetailMapParameters`, 112 für `AmbientScale`, 128/144
für die UV-Selektoren sowie 160/168 für Fade-Bereich und Padding; die Blockgröße
beträgt 176 Byte. Der synthetische GPU-Probe verwendete zuvor eine 160-Byte-
Payload und schrieb `AmbientScale` bei Offset 96. Nach Anpassung auf 176 Byte und
den reflektierten Offsets besteht der normale PBR-Farbvergleich
`(200, 150, 0, 255)` sowie der Schattenvergleich (sichtbar `(127, 100, 52, 255)`,
verdeckt `(0, 0, 0, 255)`). Der Release-Build lief ohne Fehler. Der C#-
`BasicMaterial.PBRParameters`-Block verwendete dieselbe frühere Packung und wird
mit Patch 2490 auf die bestätigten Offsets korrigiert. Der synthetische Probe
allein ist kein Nachweis für reale Materialbindung oder die Darstellung einer
Freelancer-Szene.

## PBR-Uniformlayout an SPIR-V angeglichen (2026-10-20)

Die SPIR-V-Reflection des kompilierten `PBRParameters`-Blocks zeigte
`PBRPadding` bei Byte 80, `DetailMapParameters` bei 96, `AmbientScale` bei 112,
die UV-Selektoren bei 128/144 und den Fade-Bereich bei 160; die Blockgröße ist
176 Byte. `BasicMaterial.PBRParameters` verwendete zuvor `Pack=1`, legte das
`float3`-Padding aber bereits bei Byte 68 ab. Dadurch lagen alle folgenden
Felder zu früh; insbesondere las der PBR-Shader den Ambient-Multiplikator als
Null. Die korrigierte C#-Struktur fügt die expliziten Registerlücken ein und
eine Layoutprüfung deckt die reflektierten Offsets ab. Der SDL_GPU-Probe nutzt
dasselbe 176-Byte-Layout. Release-Build und Standard-PBR-/Schattenprobe
bestanden; der Materialpixel war `(200, 150, 0, 255)`, der verdeckte
Schattenpixel `(0, 0, 0, 255)`. Das belegt die synthetische Uniform- und
Shaderstrecke auf Mesa Haswell Vulkan. Reale Materialien, alle Grafik-Backends
und eine Freelancer-Laufzeitszene bleiben gesondert visuell abzunehmen.

## NAP-Nebelvisualisierung in PBR und Legacy (2026-10-20)

Der Release-Client startete unter SDL3-Offscreen mit Mesa OpenGL 4.3
(`NVE7`), lud das geprüfte NAP-Manifest `illum-detail-hdr-qa-20261019`,
initialisierte die UI und betrat Hi02. Zwei 640x480-Readbacks zeigen die
Planet-/Nebelszene: einmal mit Normalmaps, Surface-PBR-Maps, Environment-Maps,
diffuse IBL und HDR aktiv, einmal mit PBR-Maps und Environment-Reflexionen
deaktiviert. Bloom, SSAO, Schatten, Partikeleffekte und dynamische Beleuchtung
waren in beiden Läufen aus. Der NAP-Only-Start erzeugte in beiden Fällen ein
Bild ohne Renderer-Ausnahme.

Die Läufe starteten getrennt und renderten nach jeweils 120 geladenen
Weltraumframes; Kamera, Schüsse und Partikel bewegten sich zwischen den
Aufnahmen. Das Vergleichsbild belegt daher den sichtbaren Nebelhintergrund und
die Renderbarkeit beider Materialpfade, aber keinen pixelgenauen Fog-A/B oder
eine kalibrierte Fog-Interpolation. Eine pausierte, fest ausgerichtete
Nebelszene sowie Retail- und RTX-Hardwarevergleiche bleiben offen. Manifest,
Logs, Startparameter und Aufnahmen liegen unter
[`PBR-Nebel-Laufzeitbeleg`](evidence/renderer/pbr-fog-ab-20261020/README.md).

## NAP-Manifestfehler beim Hi02-Wiederholungslauf (2026-10-20)

Der gemeldete Startabbruch endet in `NexusPackageFileProvider.LoadActive` mit
`Active NAP package version does not match: asteroid-profile`. Der Provider liest
`packages/active.json` relativ zum gestarteten Apphost und vergleicht für jedes
NAP die Manifestversion mit der internen Archivversion. Der Logausschnitt nennt
keine erwartete und tatsächliche Versionsnummer oder den aufgelösten
Paketpfad; daraus allein lässt sich der konkrete alte Archivsatz nicht
rekonstruieren.

Der Provider lädt `packages/active.json` relativ zu
`AppContext.BaseDirectory` des gestarteten Apphosts. Der im Fehlermeldungspfad
genannte `xdg-state/Librelancer/logs`-Ordner identifiziert deshalb nicht den
Paketstamm. Am 2026-10-20 enthielt das konkrete Manifest unter
`Data/NAP/.runtime-test-stage/illum-detail-hdr-20261019/application/` 14 Pakete
ohne `asteroid-profile`; auch das Manifest im Release-Apphost-Verzeichnis war
bytegleich. Drei separat gefundene NAP-Stages mit `asteroid-profile` deklarierten
Version 4; `nexus-pack inspect` meldete für jedes Archiv ebenfalls Content-Version
4. Der auf der Festplatte am gemeldeten XDG-Pfad liegende Log wurde am
2026-10-20 um 01:02 aktualisiert und endet in einem laufenden Hi02-Spiel ohne
diese Exception. Diese Artefakte reproduzieren den gemeldeten Abbruch daher
nicht und identifizieren sein Apphost-Verzeichnis nicht.

Patch 2487 ergänzt `nexus-pack verify-active <application-dir>`, das denselben
Provider wie der Client aufruft und Manifest, Größe, Hash, Archivversion,
Paketkonflikte und Pfadgrenzen vor einem Start prüft. Damit wurde ein separater
Fehler im 15-Paket-Snapshot
`asteroid-profile-current-20261020/application` sichtbar: `asteroid-profile`
und `planet-hdr-profile` beanspruchen beide `EXE/newplayer.fl`, ohne einander
zu überschreiben. Beide Pakete sind Version 4 beziehungsweise 5 korrekt
deklariert; der Start scheitert dort an der Kollisionsregel. Der 14-Paket-
Snapshot `asteroid-renderer-current-20261020/application` besteht den
Vorabcheck. Der gemeldete Versionsfehler selbst bleibt mit den vorhandenen
Artefakten unaufgelöst. Für eine eindeutige Wiederholung werden der vollständige
Exception-Text mit erwarteter und gelesener Version sowie der Pfad des
gestarteten Apphosts benötigt. Ein erfolgreicher Start mit einem anderen
Manifest belegt nur dessen Paketprüfung und Datenladung, keine
Renderer-Bildqualität.

## Hi02 Normalmap-Laufpaar (2026-10-20)

Ein Hi02-Laufpaar mit demselben Save und denselben Renderoptionen bis auf
`--render-normal-maps` liegt unter
[`Hi02 Normalmap-Laufpaar`](evidence/renderer/hi02-normalmaps-run-ab-20261020/README.md).
Beide Starts erreichten Hi02. Die Aufnahmen stammen aus getrennten, laufenden
Frames; Planet, Nebel und Effekte bewegen sich. Sie belegen daher keine
Normalmap-Wirkung. Der Save verwendet `ge_fighter` (Starflier); eine passende
Surface-Map-Bindung des Materials wurde in diesem Lauf nicht nachgewiesen.
Ein visueller Ingame-Abnahmelauf mit nachweislich gemapptem Material und fester
Kamera bleibt offen.



## Hi02-Asteroidenlauf nach den Culling-Änderungen (2026-10-20)

Der Release-Apphost mit Patches 2467/2468 lud einen frischen 14er-NAP-Snapshot,
erreichte Hi02 und exportierte 300 Profilframes. Das `asteroid-profile`-Paket
war Version 4; Manifestversion, Archivversion, Größe und SHA-256 stimmten.
Der Snapshot wurde ausschließlich aus Archiven unter `Data/NAP/` aufgebaut;
der App-Stamm enthielt kein loses `DATA`/`data`. Die Laufzeitbelege stehen
unter [Hi02 asteroid-profile runtime check](evidence/renderer/asteroid-culling-runtime-20261020/README.md).

## Transparente Drawcalls nach Quelle (2026-10-20)

Das Frame-Profil ordnet transparente Drawcalls jetzt den Szenenobjekten samt
Beams, Asteroiden, Nebeln, Effekten, Billboards oder sonstigen Quellen zu.
Material- und Fade-Commands tragen die Gruppe beim Einreihen; Billboards werden
beim tatsächlichen Flush gezählt. Dadurch zählt das Profil ausgeführte
VertexBuffer-Drawcalls statt nur die Zahl vorbereiteter Transparenz-Commands.
Die Gruppen werden pro Frame zurückgesetzt und nur bei aktivierter GPU-
Zeitmessung aufgezeichnet.

Die Kategorie `other` enthält Commands ohne bekannte Gruppe und die Differenz
zwischen den Einzelmessungen und der transparenten Gesamtzahl. So bleibt die
Gruppensumme vollständig, auch wenn ein Renderer Drawcalls außerhalb eines
einzelnen Material-Commands absetzt. Ein NAP-only Release-Lauf mit 300 Frames
bestätigte die Gruppensumme in jedem Frame. Bei 640×480 unter Mesa OpenGL 4.3
(`NVE7`, Quadro K1100M/Nouveau) lagen die transparenten Drawcalls bei
p50/p95/p99 bei 794/1064/1119.
Davon entfielen 696/990/1039 auf Szenenobjekte, 22/22/22 auf Asteroiden,
52/53/53 auf Nebel, 0/0/0 auf Effekte, 9/18/20 auf Billboards und 9/25/27
auf `other`. Die absoluten Zahlen stammen von der Quadro K1100M unter Nouveau
und sind keine RTX-Leistungsbasis. Laufzeitlog, Profil-CSV und das geprüfte aktive
Manifest liegen unter [Transparente Drawcalls nach Quelle](evidence/renderer/transparent-drawcall-sources-20261020/README.md).

## Projektil- und Zusatzrenderer im Transparenzpass (2026-10-20)

Patch 2477 unterteilt den Objektzähler in `ModelRenderer`, Zusatzrenderer und
gebündelte `BeamsBuffer`-Geometrie. Die Zusatzrenderer werden nach Charakteren,
Projektileffekten, eigenständigen Partikeleffekt-Renderern, Sonnen,
Light-Equipment, Traktorstrahlen und Gate-Tunneln gezählt. Alle Typprüfungen
laufen nur während einer aktiven GPU-Profilaufnahme.

Im geprüften 300-Frame-Hi02-Lauf entfielen bei p50/p95/p99 8/12/26 Drawcalls
auf Modelle, 597,5/1009/1078 auf Zusatzrenderer und 1/1/1 auf gebündelte Beams.
Innerhalb der Zusatzrenderer lagen die Projektile samt ihren
`ParticleEffectInstance.Draw()`-Commands bei 532,5/968/1032 und eigenständige
Partikeleffekt-Renderer bei 50/128/153. Objekt-Untergruppen sowie die Summe
aller transparenten Gruppen stimmten in jedem Frame. Das grenzt den größten
Drawcall-Anteil auf Projektil-Effekt-Commands ein; deren GPU-Zeit und eine
visuell korrekte Reduktion der Drawcalls sind noch nicht gemessen.
Profil, Manifest und Laufzeitlog stehen unter
[Transparente Objekt-Subgruppen](evidence/renderer/transparent-object-subgroups-20261020/README.md).

Unter SDL3-Offscreen meldete Mesa OpenGL 4.3 den Renderer `NVE7` (Quadro K1100M
mit Nouveau). Bei 640×480
und aktiven Renderoptionen lagen p50/p95/p99 für Update plus Draw bei
132,107/140,873/156,307 ms; der kumulative Overload-Zähler erreichte 2.861
Takte. SDL3-Offscreen nutzt hier die Quadro K1100M; der Standard-X-Desktop
verwendet die Intel HD 4600. Diese Werte
belegen den Profil-Export und den Renderpfad, aber weder eine belastbare
Hardware-Baseline noch einen isolierten Leistungsgewinn der Culling-Patches.
Der Screenshot zeigt die Szene, löst einzelne Asteroiden jedoch nicht klar auf.


## Transparenter PBR-Produktionsshader (2026-10-20)

Patch 2492 ergänzt einen SDL_GPU-Pixel-Smoke für den tatsächlichen PBR-
Fragmentshader. Zwei identische Dreiecke werden mit `Oc` 1,0 und 0,5 über
demselben schwarzen Ziel gerendert; die Pipeline nutzt `SRC_ALPHA` und
`ONE_MINUS_SRC_ALPHA`. Auf Mesa Vulkan/Haswell lagen die Readback-Lumas bei
241 und 120; die komponierten Zielalphas waren jeweils 255. Das bestätigt
Shader-Alpha und Source-over-Blending im synthetischen Draw. Es prüft weder
Freelancer-Materialflag-Wiring noch transparente Sortierung, additive
Materialien oder eine vollständige Ingame-Szene. Siehe
[`PBR-Alpha-Blending-Smoke`](evidence/renderer/pbr-transparent-alpha-gpu-smoke-20261020/README.md).

Die Materialklassifizierung berücksichtigt `Oc < 1` und einen reduzierten
`OpacityMultiplier` zusätzlich zum `Ot`-Typflag. Der Scan aller 110
`Data/NAP/Material/*.mat`-Dateien fand 23 Materialien mit partieller Opazität;
alle 23 verwenden `Ot`. Fünf dieser Retail-Materialien kombinieren `Oc < 1`
mit einer eingebetteten DXT1-Diffusetextur. Der frühere DXT1-Sonderfall konnte
ihre Alpha-Sortierung unterdrücken, obwohl Material-Opacity Source-over-Blending
benötigt. Patch 2492 sortiert diese Materialien anhand von `Oc` in den
Transparent-Pass ein. Vier `BasicMaterialTransparencyTests` decken fraktionale
Opazität, den opaken Grenzwert, den Laufzeitmultiplikator und das fehlende
MAT-Opacity-Flag ab. Die konkrete Retail-Inventur ist dokumentiert; die
Sortierreihenfolge in repräsentativen Spielszenen bleibt abzunehmen. Details:
[`Retail MAT opacity scan`](evidence/renderer/material-opacity-asset-scan-20261020.md).

Die Legacy-Fallbacks von `DetailMapMaterial`, `Masked2DetailMapMaterial`,
`DetailMap2Dm1Msk2PassMaterial` und `IllumDetailMapMaterial` übernehmen jetzt
`OpacityMultiplier` in den Shader-Alpha-Kanal und aktivieren Source-over-
Blending bei Werten unter 1; ihre `IsTransparent`-Overrides reihen Fades
ebenfalls in den Transparent-Pass ein. `AtmosphereMaterial` multipliziert die
Objektopazität mit seiner MAT-Alpha-Stärke; `NebulaMaterial` skaliert bei seinem
additiven Pfad die Materialfarbe. `BasicMaterial`, `NomadMaterial` und die
PBR-Unterpfade verarbeiten die Objektopazität bereits. Der Release-Build
kompiliert diese C#/HLSL-Änderungen. Zusammen prüfen vier
`BasicMaterialTransparencyTests` den MAT-/Laufzeit-Opacity-Pfad sowie zwei
`DetailMapOpacityPassTests` den transparenten Pass bei 50 % und den opaken
Pass bei 100 % für alle vier Detail-Map-Materialien; gemeinsam bestanden sie
6/6. Ein NAP-only-A/B im Ku06-System rendert `Ku06_01` aus
`solar_mat_co_base.mat` einmal mit Retail-`Oc=0,6` und einmal mit einem
QA-Overlay, das ausschließlich `metal_deck_g.Oc` auf 1,0 setzt. Im zentralen
Materialbereich unterscheiden sich 27,94 % der Pixel um mehr als drei
RGB-Stufen; ein wiederholter Baseline-Lauf unterscheidet dort nur 0,52 %.
Damit ist die sichtbare Wirkung der MAT-Opazität im Live-OpenGL-Pfad bestätigt.
Ein zusätzlicher NVIDIA-RTX-5060-Lauf mit gleicher Szene und geprüftem
`Oc=1`-Overlay zeigt im Materialkern nur 0,60 % Pixeländerung; die wiederholte
Retail-Aufnahme weicht um 0,93 % ab. Der Hardware-A/B ist damit nicht
entscheidbar und bestätigt den sichtbaren Effekt dort nicht. Der deutliche
Software-A/B gilt ausschließlich für Mesa llvmpipe. Allgemeine
Transparenzsortierung und Hardwarewirkung bleiben offen. Siehe
[NAP co-base opacity A/B](evidence/renderer/retail-transparent-co-base-ku06-20261023/README.md).

Ein gezielter Folgecapture wählt statt der kleinen Türflächen den `Root`-Teil
und dessen `detailmap_ast_rock02`-Material. Auf der RTX 5060 bleibt die große
Rockfläche mit einem QA-Overlay (`Dc=magenta`, `Oc=0,6`) sichtbar, während sie
gegenüber dem Retail-Bild deutlich abgedunkelt ist und der Hintergrund
durchscheint. Im festen Materialbereich änderten sich 99,78 % der Pixel über
drei RGB-Stufen; zwei Overlay-Wiederholungen lagen bei 10,25 %, überwiegend
mit geringer Blaukanal-Abweichung. Damit ist MAT-Opazität für diesen großen
Root-Draw auch auf NVIDIA bestätigt. Allgemeine Sortierreihenfolge bleibt
außerhalb dieses Material-/Szenenbefunds. Siehe
[Ku06 co-base Root alpha auf RTX 5060](evidence/renderer/co-base-rock02-rtx5060-alpha-20261023/README.md).

## Retail PBR Alpha-Cutout Readback (2026-10-23)

The SDL_GPU NAP VMesh diagnostic now follows the production `alpha_mask*`
material rule and requires a real transparent PBR sample to be discarded, as
well as visible geometry coverage. Both `alpha_mask_small_station_a` and
`alpha_mask_small_station_b` from the Li01 station passed using the active NAP
snapshot; each retained 1/4 visible geometry probes. This verifies real Retail
DXT1 alpha sampling and the PBR cutout path. The separate in-game Li01 shadow
A/B remains within capture variance, so scene-level caster-to-receiver shadow
acceptance is still open. Details and retained NAP QA artifacts:
[`Li01 alpha-mask PBR readback`](evidence/renderer/li01-shadow-runtime-alpha-caster-rtx5060-20261023.md).

## Alpha-Cutout-Schatten: Li01-Part- und LOD-Inventur (2026-10-23)

Der einmalige `station_small`-Laufzeitdiagnoseeintrag erfasst jetzt alle aktiven
Modellteile, deren Schatten-LOD, `Switch2`-Grenzen, Frustum-Ergebnis und die
Diffuse-Materialien aller verfügbaren LODs. Damit lässt sich die frühere
Einzelteilbeobachtung erweitern: Im bisherigen Li01-Log stammten beide
Alpha-Test-Draws des aktiven Schattenpasses von `shipyard_a.3db/Root`; für den
bei LOD 1 sichtbaren Stations-`cntrl_twr_lod1` war keine Stationsquelle dabei.
Das beweist noch nicht, dass andere Stationsteile oder deren LODs Alpha-Masken
vermissen. Der neue Diagnosecode kompiliert und 1082 Tests bestehen; ein neuer
NAP-Lauf mit dem vollständigen Teil-/LOD-Inventar steht aus. Siehe
[Li01-Part-/LOD-Inventur](evidence/renderer/li01-shadow-runtime-alpha-caster-rtx5060-20261023.md).

### Laufzeitbefund: Stationsmaterialien pro LOD

Der Li01-NAP-Lauf erfasste mit dem gebauten Client alle Teile und LOD-Materialien
von `station_small_b_lod.cmp`. Der aktive Schattenpass meldete weiterhin nur
`shipyard_a.3db/Root` als Alpha-Caster. Im Stationsmodell liegt
`alpha_mask_small_station_b` beim Kontrollturm erst in LOD 2 (der bei Distanz
1211 bereits gewählt ist); bei `ring_lod1` und `Root` erscheint die Maske erst
in LOD 2, obwohl beide bei Distanzen 938 bzw. 983 LOD 1 wählen. Türen und
Polyteile besitzen keine Alpha-Masken. Das erklärt das Fehlen der
Stations-Alpha-Draws im gemessenen Pass auf Asset-/LOD-Ebene. Eine Änderung auf
höhere Schatten-LODs ist noch nicht belegt: sichtbare Low-LOD-Geometrie und ein
fester Receiver-Vergleich müssen erst abgeglichen werden. Vollständiges Log und
Bild: [Li01-LOD-Inventur](evidence/renderer/li01-shadow-runtime-alpha-caster-rtx5060-20261023.md).

### Li01-Fernpose erreicht Alpha-LODs im Schattenpass

`lod_multiplier=1.3` verschiebt die 1000er-`Switch2`-Grenze effektiv auf 1300.
Ein nur in `Data/NAP/QA` veränderter Save-Stand setzt den Spieler 450 Einheiten
weiter nach außen. Damit wählen `cntrl_twr_lod1`, `ring_lod1` und `Root` LOD 2;
der Li01-Schattenpass meldet sechs Alpha-Test-Draws aus allen drei Stations-
teilen und dem Shipyard. Die Cutout-Caster werden also im Produktionspfad
übergeben. Ein Drei-zu-drei-Livebildvergleich über Medianbilder zeigt im
Stationsbereich nur 1,2695 RGB-Stufen MAE, im Crossbar-Bereich 0,4519; Dach und
Turm bleiben wegen Verkehr und HUD-Target-Markern verrauscht. Die sichtbare
Receiver-Wirkung ist damit weiter nicht bestätigt. Belege und Läufe:
[Li01-Fernpose-LOD-2-A/B](evidence/renderer/li01-shadow-runtime-alpha-caster-rtx5060-20261023.md).

### Schattenkartenauflösung: Li01-Depth-Readback

Ein optionaler OpenGL-Readback exportiert die echte SystemRenderer-Depth-Map
und ihre Light-View-Projection. Der Li01-Lauf auf dem verifizierten NAP-Stand
enthielt sechs Alpha-Cutout-Draws, aber in der 1024²-Karte waren nur 312
Texel beschrieben. Die Projektion deckte ungefähr 64.879 × 36.945
Welteinheiten ab, also 63,36 × 36,08 Welteinheiten pro Texel. Damit ist die
Patch 2541 verteilt die Auflösung auf eine 1024×2048-Tiefenatlas mit einer
5.000-Einheiten-Nahkaskade und einer 50.000-Einheiten-Fernkaskade. Im
verifizierten Li01-NAP-Release enthielt die Nahkachel 8.818 belegte Texel und
die Fernkachel 312; die Nahprojektion ist je Achse etwa 8,8× feiner. OpenGL
verlangt für Scissor-Y die umgekehrte Kachelposition gegenüber dem Viewport.
`./build.sh Test` besteht 1083/1083 und `BuildEngine` ist erfolgreich.
Die sichtbare Receiver-Verbesserung muss weiterhin mit einem kontrollierten
gleichpositionierten ON/OFF-Test abgenommen werden. Messdaten und Rohkarte:
[Li01 Shadow-Depth-Readback](evidence/renderer/li01-shadow-runtime-alpha-caster-rtx5060-20261023.md).
Patch 2542 verbreitert den PCF-Clamp auf 1,5 Atlas-Texel für das vollständige
3×3-Kernel-Footprint; zuvor konnte ein Tap am inneren Kachelrand die benachbarte
Kaskade lesen. Shadervertragstest und Iris-Xe-Lauf bestehen; kontrollierter
Receiver-A/B-Lauf bleibt offen.
Patch 2543 aktualisiert außerdem den SDL_GPU-Alpha-Shadow-Smoke auf den
160-Byte-Kaskadenblock und eine 16×32-Zweikachel-Depth-Atlas-Fixture.
Der nach Patch 2543 aktualisierte SDL_GPU-Smoke verwendet den 160-Byte-
Kaskadenblock und besteht den Vulkan-Lauf mit einer 16×32-D32-Atlas-Fixture;
1084 Tests und BuildEngine sind erfolgreich. Der kontrollierte sichtbare
Li01-Receiver-A/B bleibt für die Retail-Szenenabnahme offen.

## Atmosphäreneffekt beim Planetenanflug (2026-10-25)

Retail prüft den Atmosphärenkontext des Schiffs und sucht dort den angehängten
Effekt `atmosphere_burn`; die NAP-Daten enthalten Partikel und Buffeting-Sound.
Der Client startet denselben vorhandenen AttachedEffect beim Eintritt in die
Atmosphärenreichweite und entfernt ihn beim Austritt. Der Release-Build ist
erfolgreich (0 Fehler, 119 Warnungen). Die ersten internen Screenshot-Readbacks
waren schwarz; ein gleichzeitiger X11-Capture zeigte das gerenderte Spielbild.
Die Capture-Pause hatte Renderzeit vor dem ersten ALE-Partikel eingefroren.
Ein verifizierter NAP-Live-A/B zeigt nach acht Sekunden eine gelb-orange
Partikelspur hinter dem Schiff, die im vorherigen Client-Build fehlt. Das
Capture-Log bestätigt den Atmosphärenstatus, den angehängten ALE-Pfad und einen
geladenen Emitter. Retail-Flag-Gating, `burn_color`, Shader-Fade und direkter
Retail-Laufzeitvergleich bleiben offen. Details und Reproduktion:
[Atmosphere-burn-Laufzeitprüfung](evidence/renderer/retail-atmosphere-burn-20261025.md).

Die referenzierte Particle-Textur `planetflare.txm` weicht zwischen Retail
(64×64, ein MIP) und NAP (256×256, drei Mips) ab. NAP-MIP2 hat Retail-Maße,
sein RGBA-MAE gegen Retail-MIP0 beträgt aber (25,21,11,1) auf 0..255. Drei
kontrollierte NAP-Varianten mit Retail-Pixeln bei gleicher 3-MIP-Kette, originalen
NAP-Pixeln mit 3 Mips und NAP-MIP0 allein wurden erfolgreich geladen und
aufgenommen. Der Render-Capture hält jetzt auch die Kamera fest; im ausgewählten
Plumen-Crop sind zwei Retail-Textur-Wiederholungen pixelidentisch. Retail-Pixel
gegen NAP-Pixel (gleiche drei MIPs) ergeben dort RGB-MAE 1,03; NAP drei MIPs
gegen nur MIP0 ergeben 0,32. Das ist ein begrenzter Client-Assetvergleich und
keine Messung der Retail-Filterung oder vollständige Paritätsabnahme. Der
NAP-Inhalt bleibt unverändert; der direkte Retail-Laufzeitvergleich ist offen.
Details:
[Retail-planetflare-Overlay](evidence/renderer/retail-planetflare-texture-overlay-20261025.md).


Der ergänzende `server.dll`-Audit findet Retail-Zonenabfragen (`InZones`,
`InZone`) und den Property-Zugriff, aber keinen daraus ableitbaren Verbraucher
der Schadenswerte. Die Überlappungsregel bleibt daher offen; der Exportbefund
beweist nicht, dass Retail keinen Zonenschaden anwendet.


## Vollständiger Retail-NAP-Start auf dem aktuellen Release (2026-10-31)

Ein Retail-Datenbestand wurde unter `Data/NAP/QA` staged, daraus ein NAP-Archiv
erstellt und vor dem Start zusammen mit seinem aktiven Manifest vollständig
verifiziert. Der Release-Client lud Spieldaten und UI, führte M01A-Trigger aus
und rief das FP7-Intro auf. Der Lauf nutzte SDL2/OpenGL 4.5 auf Mesa llvmpipe;
der sichtbare Frame belegt einen funktionierenden Renderpfad, aber keine
Hardware-GPU-Abnahme oder Retail-Bildparität. Die gepackten Eingaben lagen
ausschließlich unter `Data/NAP/`; der große Staging-Baum wurde nach dem Packen
entfernt. Details und Hashes: [Retail-NAP-Renderer-Laufzeitsmoke](evidence/renderer/retail-nap-renderer-runtime-smoke-20261031.md).


## SDL_GPU uniform binding bridge (2026-10-31)

Patch 2746 adds a resolver from each shader stage’s original uniform-buffer binding to its compact SDL_GPU push slot. The production PBR probe uses it to validate the vertex/fragment descriptor-set contract, slot uniqueness and contiguity, and SDL_GPU’s four-slot limit, then pushes each payload by its original HLSL binding. Shader catalog parsing remains available for shaders that exceed this backend limit. This makes the metadata usable by a future live adapter; the current game renderer remains OpenGL and the SDL_GPU smoke still packs diagnostic payloads explicitly. See [SDL_GPU render-context contract audit](evidence/renderer/sdl-gpu-render-context-contract-audit-20261031.md).


Patch 2747 now drives production PBR diagnostic uniform pushes from the reflected binding maps. The standard, shadowed and `DEPTH_ONLY` variants all pass the SDL_GPU Vulkan draw/readback smoke.


Patch 2748 adds version-3 uniform-block size metadata to compiled SDL_GPU shader payloads. The compiler emits set, original binding and 16-byte-aligned block size; the reader checks each record against the compact descriptor map. A clean shader rebuild and the all-bundle audit validated metadata for 3,496 variants. This supplies the sizes needed for a generic `SetUniformBlock` adapter; it does not yet cache or push the live renderer’s blocks. See [SDL_GPU uniform-block metadata smoke](evidence/renderer/sdl-gpu-uniform-block-metadata-smoke-20261031.md).


Patch 2749 adds `SDL3GpuUniformBlockSet`, a size-aware cache that mirrors `IShader.SetUniformBlock` semantics for reflected SDL_GPU bindings and pushes all declared blocks at draw time. The production PBR standard, shadow and `DEPTH_ONLY` probes now use it and retain their Vulkan readback results. The live `IShader` adapter and stateful per-shader cache remain to be connected.


Patch 2750 adds the first SDL_GPU `IShader` implementation. It owns both stage shader handles, implements uniform-block queries/tags/updates, pushes cached blocks to the active command buffer, and retires the shader handles through the existing queue. The PBR diagnostic uses this class for standard, shadow and alpha-caster variants. Live `RenderContext` backend selection, pipeline binding, broader shader resource binding and draws remain open.


Patch 2751 extracts SDL_GPU graphics-pipeline creation and queue-fenced ownership from the diagnostic path into `SDL3GpuGraphicsPipeline`. Patch 2752 adds translation for blend factors, color writes, depth compare/write, culling, wireframe and polygon offset into the immutable SDL_GPU descriptor. Patch 2753 adds a render-thread pipeline cache keyed by shaders, target format, translated state and vertex-layout contents. Patch 2754 adds an RAII pass encoder for pass lifetime, dynamic viewport/scissor, pipeline/resource binding and draw commands. Patch 2755 adds reflected original-binding lookup for fragment samplers; the PBR diagnostic now supplies resource handles by their original shader bindings. Patch 2756 records each descriptor resource kind in shader bundle format 4, compacts colliding source bindings by type, and resolves sampled-image and storage resource bindings from reflection. A clean Release build regenerated 3,519 shader programs, and the all-bundle audit confirmed compact descriptor bindings and category-local slots for every v5 payload. Patch 2757 also keys immutable pipelines by primitive topology and translates triangle lists/strips, line lists/strips and points. Patch 2758 owns swapchain-image and command-buffer acquisition through submit or cancellation in `SDL3GpuFrame`. Patch 2759 keeps the compact SPIR-V descriptor binding separate from the SDL bind-function slot, so storage buffers and textures bind from their own slot zero. Patch 2760 resolves paired separate-sampler resources as SDL sampler bindings and includes them in the production PBR map. Patch 2761 supplies valid SDL blend factors when blending is disabled, including the renderer's opaque mode; a missing image on a minimized window cancels the acquired command buffer cleanly. Unpaired separate-image resources still need explicit binding support; live `IRenderContext` state/resource application and frame/target lifetime remain open. See [SDL_GPU pipeline-owner smoke](evidence/renderer/sdl-gpu-pipeline-owner-smoke-20261031.md).


### SDL_GPU Vulkan sampler/pipeline checkpoint (2026-10-31)

Patches 2765-2768 convert paired sampled texture/sampler declarations in the
copy, smoke, PBR, material, atmosphere, particle, nebula, bloom, SSAO and tonemap
shaders to SDL-compatible combined descriptors. A Vulkan fixture smoke passes
copy readback and PBR HDR/LDR checks. The production pipeline audit also created
and released all 3,496 variants in the 27 `LibreLancer` game shader bundles.
Patch 2770 extends the audit to the 11 `LibreLancer.Base` bundles: 3,516 total
pipelines create and release. The descriptor inventory exposes 24 separate
images and 12 separate samplers in SMAA's three bundles; these still lack a
resource-binding route and were not submitted as draws. The default HDR-copy
center expectation still disagrees with its readback, and no live SDL_GPU
`IRenderContext` is wired into `RenderContext`. Retail/NAP visual parity remains
unverified for this backend.
Evidence: [combined sampler audit](evidence/renderer/sdl-gpu-combined-sampler-20261031.md)
and [pipeline owner smoke](evidence/renderer/sdl-gpu-pipeline-owner-smoke-20261031.md).
Patch 2800 implements the engine `IRenderContext` contract on top of the
SDL_GPU frame/session primitives, including state, camera, resource factories,
window presentation, fences, and deferred resource retirement. The context is
not selected by `SDL3Game`; readback and GPU timer queries are still unsupported,
so this closes the backend contract gap without claiming live game rendering.
SDL documents acquired swapchain textures as write-only, which rules out direct
backbuffer downloads. The needed bridge is an owned final-color target
that receives screen rendering, is blitted to the swapchain for presentation,
and remains readable for screenshots before its frame fence retires it.
Patch 2801 adds that owned BGRA8 presentation target and its resize-aware color
and depth cache to the `IRenderContext` path. Screen draws now target the owned
surface; submit blits it to the acquired swapchain image, and screenshot capture
reads the owned texture after submission. The direct `SDL3GpuFrameSession`
diagnostic path remains available. Release build succeeds, but pixel parity,
swapchain-format behavior, and screenshot channel order have not had a native
SDL_GPU window smoke. `SDL3Game` still selects OpenGL; opt-in backend selection
and full live-client pass/asset validation remain open.
Patch 2802 adds `--renderer-backend=sdl-gpu-vulkan` as an experimental launcher
selection. It creates a Vulkan-capable SDL window, selects the SDL_GPU context,
and logs then falls back to OpenGL if window/device initialization fails or the
runtime only has SDL2. This makes the SDL_GPU renderer reachable in the live
client, but it is not yet visually or functionally accepted: retail asset
coverage, post-processing, shader parity, screenshot output, and multiplayer UI
rendering still need a native Vulkan run. OpenGL remains the default.
Patch 2803 records a fresh synthetic `--sdl-gpu-msaa-smoke` on the Steam Runtime
SDL3 Vulkan driver: the 4x resolve pixels matched, the resolved texture blitted
to an acquired swapchain frame, and deferred resource retirement completed.
This rechecks the diagnostic GPU path only; it does not exercise the new live
`SDL3GpuRenderContext`. `Data/NAP` currently contains QA reports but no `.nap`
archives, so an asset-backed client launch was not performed.
Patch 2804 fixes SDL_GPU uploads of uncompressed DDS data supplied as raw byte
arrays, including the embedded SMAA textures required during `RenderContext`
startup. It also applies the assembled `RenderContext` state before each
`DrawList2D` geometry submission, so SDL_GPU receives its selected shader and
pipeline state. The asset-free `--sdl-gpu-context-smoke` selects Vulkan through
`GameConfiguration`, initializes the real shared `RenderContext`, draws a green
rectangle and a sampled four-quadrant texture over an opaque magenta clear,
captures pixels through the engine callback, resizes the window, and repeats
the pixel checks. Center/corner and red/green/blue/white quadrant pixels were
exact at 96×64 and 128×80. Patch 2808 extends coverage to 2D texture upload, UV
interpolation and sampler binding. Patch 2809 also draws one system-font glyph
through Blurg's generated glyph atlas. Readback found 53 changed glyph pixels at
96×64 and 130 after resize; this count depends on the host font, which maps
Arial to Arimo through fontconfig here. Together the smokes cover context
startup, dynamic geometry, textured and text draws, presentation-target
replacement and screenshot channel order on Steam Runtime SDL3/Vulkan. Retail
assets, full rich-text formatting, post-processing and other Vulkan drivers
remain unverified.

Patch 2805 corrects the SDL_GPU HDR-copy smoke's overlapping readback layout:
the RGBA16F center now occupies bytes 40–47 and the RGBA8 fixture starts at 48.
Patch 2806 adds a clear-only source control to isolate RGBA16F sampling from
geometry. The A/B exposed that `SDLGPUSmoke.vert.hlsl` read UV at location 2,
while the Freelancer FVF layout places `Texture1` at location 3. Patch 2807
corrects the input location. The normal Vulkan smoke now reads the expected
HDR-copy center `(226,214,230,255)`; the clear-only and fixture controls also
pass. See [HDR copy probe](evidence/renderer/sdl-gpu-hdr-copy-probe-20261101.md)
and [HDR target clear/draw A/B](evidence/renderer/sdl-gpu-hdr-copy-ab-20261101.md).
Patch 2808 extends the live context smoke with a four-quadrant texture drawn
through `Renderer2D`. Exact red, green, blue, and white probes pass at initial
and resized window dimensions, verifying the live texture upload, UV and
sampler path in addition to the solid-color draw. Patch 2809 verifies a system-
font glyph through Blurg's generated glyph atlas. Patch 2810 replaces that
single glyph with two `RichTextTextNode` spans: regular white text followed by
bold italic lime text. Screenshot readback detects both the text region and
the second span's color at 96×64 and after resize to 128×80. Patch 2811 runs
that fixture through live SMAA edge detection, blend-weight calculation and
neighborhood blending. It applies the selected render target and graphics state
before each fullscreen postprocess draw, and flips the SMAA source UV vertically
so offscreen content lands at the expected screen coordinates. The 96×64 LDR
frame checks SMAA and a scene-color draw. After resize, the 128×80 frame checks
HDR scene geometry through Bloom, ACES tone mapping, SSAO and SMAA. Patch 2813
adds three scissored depth planes and requires a near-plane edge pixel to darken
relative to an interior pixel on the same plane; the Vulkan readback red
channels are 10 and 40. This proves that the SSAO shader responds to neighboring
geometry depth in the synthetic fixture, but does not calibrate its visual
result on retail meshes. The backend-neutral `ClearDepth(float)` also runs in
the OpenGL scissored target path. Retail material parity, SSAO tuning on game
geometry, full retail UI layout, other Vulkan drivers and NAP-backed client
parity remain open. See [live context presentation
smoke](evidence/renderer/sdl-gpu-context-presentation-smoke-20261101.md).
Patch 2814 extends that live SDL3/Vulkan smoke to minimize the actual window,
issue a clear/readback while minimized, restore it, resize to 128×80, then repeat
the HDR/Bloom/SSAO/SMAA assertions. This host kept the swapchain drawable at
96×64 while minimized; a hidden-window test separately exercises the
no-swapchain-image branch. Patch 2815 runs the same minimize/clear/readback/
restore sequence through SDL2/OpenGL before the resize matrix; both backends
reported a minimized flag while their drawables remained valid and both passed
their post-restore rendering checks. Cross-platform and Windows minimize
semantics remain unverified.
See [minimize/restore smoke](evidence/renderer/sdl-gpu-window-minimize-smoke-20261101.md).

### SDL3 renderer migration checkpoint (2026-11-01)

SDL3 is already selected by `GameConfiguration.SDL()` whenever its native
library is discoverable. The SDL3/OpenGL lifecycle smoke now passes on Mesa
Intel Iris Xe for window minimize/restore, target resize, LDR MSAA resolve and
HDR ACES output. The SDL3/Vulkan live context smoke also passes its textured
Renderer2D, rich-text, window lifecycle and HDR/Bloom/SSAO/SMAA checks.
The same engine context now passes in SDL's offscreen video driver with
Vulkan/Lavapipe: the 96×64 UI/text readback and resized 128×80 HDR/Bloom/SSAO/
SMAA frame both pass, including an SSAO edge/interior red-channel comparison
of 10/40. The optional
`LANCER_SDL_GPU_CONTEXT_SKIP_MINIMIZE=1` mode skips only window minimize/restore,
which the offscreen driver does not support; resize and renderer checks remain
active. See [offscreen SDL_GPU context smoke](evidence/renderer/sdl-gpu-context-offscreen-20261101.md).
A separate synthetic X11 comparison passed the SDL3/OpenGL context on Mesa
25.2.8/Intel Iris Xe and the SDL3/Vulkan context with the default loader. Their
initial center and four quadrant pixels matched exactly; the resized Vulkan
HDR/Bloom/SSAO/SMAA readback also passed. The default Vulkan log does not name
its adapter, so this is not a same-GPU quality A/B. Explicit NVIDIA and Intel
Vulkan ICD runs passed their first frame but timed out waiting for resize; the
NVIDIA ICD result needs investigation. The offscreen OpenGL run also failed its
resized fixture, while the same OpenGL smoke passed on X11. All raw logs and
command limits are in [SDL3 render-context X11 comparison](evidence/renderer/sdl3-context-backend-x11-20261101/README.md).
A fresh Release-apphost repetition on 2026-11-01 used the same offscreen
Vulkan/Lavapipe path and exited successfully. Its captured log confirms SDL3
selection, Vulkan renderer creation, the 96×64 solid/textured and glyph readback,
and the resized 128×80 HDR/Bloom/SSAO/SMAA result (SSAO edge/interior red values
10/40). The run again skipped minimize/restore by explicit flag and used only
synthetic fixtures; it is not a Retail-NAP scene or hardware-GPU parity result.
See [repeat log](evidence/renderer/sdl-gpu-context-offscreen-repeat-20261101.log).

The migration remains open. Native SDL3 discovery is environment-dependent and
currently falls back to SDL2 when the library is unavailable. BuildLL now pins
and builds SDL 3.2.0 for Linux x64, places `libSDL3.so.0` in the package's `x64`
directory, and the Linux loader prefers that bundled copy before checking the
system. This first Linux bundle enables X11, OpenGL, Vulkan/SDL_GPU and offscreen
video; Wayland and non-x64 Linux bundles remain open. The existing Windows
x64 release already carries SDL 3.2.0 as `lib/x64/SDL3.dll`; the resolver now
checks that assembly-relative package path as well as the apphost-relative path.
The packaged DLL matches the official SDL 3.2.0 Windows x64 archive. Runtime
startup on Windows and macOS package availability still need direct checks. A focused SDL3/OpenGL
Renderer2D comparison now passes its solid and four-quadrant texture probes plus
regular and bold-italic rich text at 96×64 and after resize to 128×80. The
initial apparent failure was a probe-coordinate error: OpenGL returns
bottom-up `ReadPixels` rows, while SDL_GPU readback is top-down. The probe now
normalizes those coordinates. Retail-scene visual parity and cross-platform
runtime packaging remain open. See [SDL3 OpenGL lifecycle checkpoint]
(evidence/renderer/sdl3-opengl-renderer-lifecycle-20261101.md).

### SDL3 data and audio feasibility (2026-11-01)

This feasibility section records the initial API audit; its first migration
recommendations have since been implemented. Focused active bindings now expose
SDL3 IOStream, filesystem path metadata and directory creation, while the client
VFS continues to expose seekable .NET `Stream` providers for loose folders, ZIP,
LRPK and NAP overlays. Those container providers retain their own parsing and
overlay semantics. Client, editor and package consumers select SDLIOStream for
synchronous path-backed files when SDL3 is available, with managed-stream
fallbacks for tools and headless operation. The synthetic benchmark found near
parity for large sequential reads and slower random seeks, so this migration is
for platform integration rather than a claimed performance gain. Exact coverage
and exceptions are listed in
[`SDL3 data/audio feasibility`](evidence/renderer/sdl3-data-audio-feasibility-20261101.md).

Audio is a larger port. `AudioManager` now routes supported one-shot and looping
effects plus streamed music through SDL3 when the selected backend is `auto` or
`sdl3`; OpenAL remains the fallback for unsupported formats and explicit
`openal` selection. SDL3 implements spatial gain/pan, cone attenuation, Doppler,
streaming and device recovery. Priority-based SDL3 voice replacement now follows
the OpenAL source policy. Runtime comparison in the actual game remains open for
loop continuity, playlist changes, source priority, device change/loss and
audible output. An isolated audio
output smoke now opens the default device, binds a 48 kHz float stereo stream,
queues a synthetic 440 Hz tone and releases the stream/device. This checks the
SDL3 device lifecycle and stream-input path, not audible quality or production
mixing. A follow-up smoke feeds chunked PCM from the existing Freelancer Ogg
decoder into the same SDL3 stream without first buffering the whole decoded
track. Playback resumes after the first chunk; the remainder is decoded and
queued in 13 frame-aligned chunks under backpressure. The embedded Vorbis
fixture drained to zero on the bundled Linux SDL3 runtime with the dummy output
driver. A separate loop smoke rewinds the decoder twice and sends all three
passes into one stream: 300,996 bytes in 39 chunks, identical PCM digest per
pass, and zero bytes queued after drain. This verifies queue continuity and
decoder replay, not audible loop-edge quality. A two-source test binds
44.1-kHz float and 22.05-kHz signed-16 tones to one 48-kHz stereo device and
measures both 440-Hz and 660-Hz components in SDL's postmix buffer; both queues
drain to zero. This confirms SDL's automatic multi-stream software mix under
the dummy driver, but not the production AudioManager path, physical output,
device recovery or OpenAL parity. The follow-up mixer run sets SDL source A to
gain 0.50 and source B to 0.00, reads the gains back, and confirms the active
440-Hz tone remains while the muted 660-Hz tone drops to near zero in postmix
(3,292,147 versus 34 power). This verifies stream-level gain/mute controls;
AudioManager routes category and source gains through SDL3, while in-game audible
parity and device-recovery acceptance remain open. The source audit is
recorded in [SDL3 data/audio feasibility]
(evidence/renderer/sdl3-data-audio-feasibility-20261101.md).

### Linux SDL3 bundle build (2026-11-01)

BuildLL downloads the pinned SDL 3.2.0 source archive, verifies its SHA-256,
builds its shared Linux x64 library with X11 and both OpenGL/Vulkan support, and
copies the real versioned library bytes to `bin/natives/x64/libSDL3.so.0`.
The published package includes SDL's license. At runtime, `DllMap` prefers this
package-local library and retains the system SDL3 fallback for development
layouts. The build requires X11 and Xext development packages; optional
Wayland support is not part of this first bundle. See [Linux SDL3 bundle build]
(evidence/renderer/sdl3-linux-bundle-20261101.md).


### SDL3 Daten-, Audio- und Rendererstatus (2026-11-01)

Die frühere SDL3-Daten-/Audio-Einschätzung wurde nach Prüfung der aktiven
Aufrufer präzisiert: SDL_IOStream wird bereits von den loose-directory
VFS-Providern einschließlich DATA-Overlay genutzt. ZIP/LRPK behalten ihre
Parser und öffnen deren Quelldateien ebenfalls über SDL_IOStream; NAP behält
seinen Containerpfad. Auch dateibasierte `SoundData.LoadFile`-, INI-,
Ressourcen-DLL-, Asteroiden-INI- und StateGraph-Zugriffe nutzen nun SDL_IOStream
mit .NET-Fallback. Die SDL3-
Audio-Smokes belegen Decoder-Feed, Loop-Replay, Mehrquellenmix und Stream-Gain
unter dem Dummy-Treiber; der produktive `AudioManager` nutzt SDL3 für
unterstützte Effekte und Musik, mit OpenAL als Fallback. Die SDL3-
Stimmenbegrenzung
wendet nun Prioritäten an. Echte Spielabnahme und hörbarer Backendvergleich
stehen aus. Details: [SDL3
Daten-/Audio-Machbarkeit](evidence/renderer/sdl3-data-audio-feasibility-20261101.md).

Der SDL_GPU/Vulkan-Pfad ist inzwischen ein auswählbarer `IRenderContext` und
Live-Smokes decken Präsentation, Readback, UI/Text, Resize und mehrere
Postprocess-Pässe ab. Damit sind die zuvor chronologisch als offen
beschriebenen Context-/Backend-Integrationsschritte erledigt; der alte
Patchverlauf oben bleibt als Historie erhalten. Die Renderer-Abnahme bleibt
offen für Retail-Szenen und Feature-Parität sowie zusätzliche Zielplattformen
und GPU-Treiber. Patch 2855 ergänzt einen abschaltbaren Frame-Draw-Trace
(`LANCER_SDL_GPU_TRACE_DRAWS=1`) mit Renderziel, Shaderpaar, Draw-Aufrufen und
Vertexzahlen. Der Trace zeigte, dass die SDL3-Vertexbuffer-Zeichenaufrufe den
aktuellen Renderzustand nicht angewendet hatten; anders als der OpenGL-Pfad
banden sie daher weiter den vorherigen Shader. Patch 2856 wendet den Zustand
direkt vor allen vier SDL3-Zeichenvarianten an. Im verifizierten NAP-Menülauf
werden seitdem Basic-, Detailmap-, Atmosphären-, Nebel- und Partikelshader
gezeichnet; fehlende optionale Partikel-Tiefentexturen werden nur bei
deaktiviertem Soft-Particle-Zweig durch die Partikeltextur ersetzt. Der
Menühintergrund zeigt Planet, Stern, Nebel und Sterne. Ein anschließender
`--new-game --invulnerable=on --pause-after-space-load`-Lauf hat Hi02 betreten;
der SDL3/Vulkan-Trace erfasst dort bis zu 1.098 Draws und mehr als 20
Shadervarianten. Der deterministische Capture meldet `fade active=False`; die
Desktop-Aufnahme zeigt den beleuchteten Planeten, das Spielerschiff, HUD, Nebel
und Verkehr. Der Lauf blieb bis zum manuellen Beenden ohne SDL3-Rendererfehler.
Die frühere OpenGL-Gegenprobe scheiterte in Hi02 an
`GL_INVALID_OPERATION in glDrawElements`; Patch 2873 korrigiert das fehlende
Sampler-Mapping für kombinierte SampledImage-Ressourcen, und der anschließende
OpenGL-Lauf erreichte Hi02 ohne diesen Fehler. Patch 2876 ergänzt die lokalen
Shadercompiler- und DXC-Dateien als inkrementelle Shader-Target-Eingaben. Das
verhindert veraltete Base-Bundles, die zuvor beim SDL_GPU/Vulkan-Start wegen
fehlender Uniformblock-Metadaten abbrachen. Ein erneuter NAP-only SDL_GPU-Lauf
erreicht Hi02 und erzeugt einen festen 1920×1080-Capture. Patch 2877 korrigiert
dessen PNG-Zeilenorientierung: GL-Readback ist bottom-up, SDL_GPU-Readback
top-down. Die vorherige gemeinsame Flip-Regel hatte nur SDL_GPU-Screenshots
vertikal gespiegelt. Beleg und Einschränkungen:
[SDL_GPU Material-State Runtime-Fix](evidence/renderer/sdlgpu-material-state-runtime-fix-20261101.md)
und [NAP Hi02 Readback](evidence/renderer/sdl-gpu-nap-hi02-readback-20261101.md).
Der Capture ist kein pixelgenauer OpenGL/Vulkan-Qualitätsvergleich. Weitere
Retail-Szenen und zusätzliche GPU-Treiber sind noch abzunehmen.

### SDL_GPU HUD gauge fill and identity-camera depth (2026-11-04)

Gauge fill models were invisible on SDL3/Vulkan but drawn on OpenGL. The SDL3
pipeline enables depth clipping to z in [0,1], while the GL path clips to [-1,1].
The identity camera used by unprojected UI 3D models passed negative NDC depth
through, so the gauge fills were discarded. Patch `2959` remaps z to [0,1] in the
SDL3 identity camera only. A standalone `DcDtOcOt` probe (`--sdl-gpu-material-probe`,
patch `2958`) reproduces the difference at z=-0.5 and matches after the fix. Hi02
captures on Intel Iris Xe and NVIDIA RTX 5060 show the gauges, matching OpenGL.
Evidence: [sdl-gpu-hdr-smaa-control-20261104.md](evidence/renderer/sdl-gpu-hdr-smaa-control-20261104.md).

Verified: Hi02 and FP7_system (a second Retail space scene, no mission) on SDL3/Vulkan and
OpenGL show no non-HUD difference beyond a mean of 0.28 channel levels. Still not verified:
other scenes, AMD and older GPU generations. The diagnostic traces (`LANCER_SDL_GPU_TRACE_SCISSOR`,
`LANCER_UI_TRACE_DISPLAYMODEL`, `LANCER_TRACE_GRADIENT_TEXTURES`, `LANCER_PROBE_Z`) remain gated
by environment variables until the change is committed.
