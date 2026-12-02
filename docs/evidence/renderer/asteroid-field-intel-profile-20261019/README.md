# Hi02 Asteroidenfeld-Profil auf Intel HD 4600 (2026-10-19)

## Lauf

Der Release-Client 03bfd87-git (20261017) lief unter OpenGL 4.6 / Mesa
23.2.1 auf Intel HD Graphics 4600 bei 1280×720 im Fenstermodus. VSync und das
Debug-Overlay waren aus. Die Renderoptionen für Normalmaps, Surface-PBR,
Umgebungs- und diffuse IBL, HDR, Bloom, Schatten, SSAO, Soft Particles,
Partikeleffekte und dynamische Lichter waren aktiv. Der CSV-Optionssnapshot
enthält alle Werte.

Startparameter:

    --new-game --invulnerable=on --render-profile-capture=on
    --render-normal-maps=on --render-surface-pbr-maps=on
    --render-pbr-environment-maps=on --render-pbr-diffuse-ibl=on
    --render-generated-tangents=on --render-surface-profile=full

--invulnerable=on wurde verwendet, damit Schiffsschaden den Szenenlauf nicht
vorzeitig beendet. Der Schalter betrifft nur den lokalen Spieler des eingebetteten
Einzelspieler-Servers; Gateway-/Clusterbetrieb weist ihn zurück. Die Option ist
ein Testhilfsmittel und kein Multiplayer-Sicherheitsmechanismus.

Der NAP-Startspielstand stammt aus Data/NAP; geändert wurden nur system, pos
und rotate, und der StoryInfo-Abschnitt wurde entfernt, damit Mission 01a nicht
startet. Der Spieler startet in Hi02 bei (-4690, 0, 16000), 4036 m vom
Mittelpunkt des Tenereife-Debrisfelds. Dessen Zone hat 3000 m Radius und die
Asteroidendatei konfiguriert 500 Billboards. Das Feld ist aus dem Spielbereich
sichtbar; dieser Startpunkt misst keine maximale Innenlast.

Alle 13 Basisarchive und das QA-Overlay wurden mit nexus-pack verify geprüft.
Größen und SHA-256 stimmen mit nap-active.json überein. Das Overlay
asteroid-profile.nap sowie sämtliche Eingabedateien wurden ausschließlich aus
Data/NAP/ gepackt. Die aktiven NAPs wurden in einem isolierten App-Klon geladen;
darin gab es kein loses DATA-Verzeichnis.

Der Loglauf erreichte Finished loading game data, UI: Interface loaded,
Entering system Hi02 und Profile: Saved 300 frames. Der Screenshot zeigt
den aktiven Spielraum mit sichtbaren Asteroiden; eine feste Kamerafahrt wurde
nicht verwendet. Während der Aufnahme wurden insgesamt sechs verspätete
Simulationstakte gemeldet.

## Messwerte

| Kennzahl | p50 | p95 | p99 |
|---|---:|---:|---:|
| CPU Update + Draw | 21,252 ms | 56,279 ms | 94,668 ms |
| Frameintervall | 27,055 ms | 63,251 ms | 95,005 ms |
| FPS | 37,04 | 56,58 (p95) | 63,26 (p99) |

FPS-Werte sind die jeweiligen oberen Verteilungsperzentile; für die niedrige
FPS-Seite gelten p05 = 15,81 und p01 = 10,53.

Mittlere asynchrone GPU-Passzeiten (298–299 verfügbare Samples):

| Pass | Mittel |
|---|---:|
| Transparenz | 22,067 ms |
| Opak | 3,103 ms |
| SSAO | 2,602 ms |
| Schattenkarte | 0,625 ms |
| Bloom-Extraktion | 0,515 ms |
| Tone Mapping | 0,712 ms |

GPU-Passproben sind asynchron und teils älter als der aktuelle CPU-Frame. Sie
werden nicht zu einer Gesamt-GPU-Zeit addiert. Der transparente Pass ist in
dieser Aufnahme der größte gemessene Pass. Das ist ein Hinweis für die nächste
Profilrunde, aber noch keine isolierte Ursache oder Optimierungsmessung.

## Grenzen

Dies ist eine einzelne Diagnoseaufnahme bei aktiviertem Qualitätsumfang, keine
stabile FPS-Baseline und kein Vergleich gegen Legacy-Optionen. Es wurde kein
wiederholter A/B-Lauf mit festgehaltener Simulationszeit gemacht. Die Messung
enthält lokale Spielsimulation, NPC-Aktivität und Effekte. Sie ist deshalb nicht
mit dem früheren FP7-Introprofil oder einem späteren RTX-5060-Profil direkt
vergleichbar. Für Optimierungsentscheidungen sind Wiederholungen mit gleicher
Kamera und separaten Feature-A/B-Läufen erforderlich.
