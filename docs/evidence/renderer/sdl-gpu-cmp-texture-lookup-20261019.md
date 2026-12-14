# SDL_GPU CMP-Diffuse-Texturauflösung (2026-10-19)

Der NAP-gestützte CMP-Diagnosepfad sucht die zum MAT-Material gehörende
Diffuse-Textur in dieser Reihenfolge: Texturbibliothek des gewählten CMP-Teils,
CMP-Texturbibliothek, anschließend die externe MAT/TXM-Texturbibliothek. Ein
exakter Schlüssel hat Vorrang. Bei Fallbacks werden zuerst vollständige
Schlüssel, danach nur eindeutige Dateibasisnamen ohne Berücksichtigung der
Groß-/Kleinschreibung verglichen. Mehrdeutige Treffer liefern keine Textur,
statt beliebig einen Eintrag zu wählen. Die Diagnose gibt die
gefundene Quelle (`component`, `cmp`, `external` oder `none`) aus.

## Laufzeitnachweis und Grenze

Der NAP-only SDL_GPU/Vulkan-Lauf für `br_elite.cmp`, Teil `br_tail_lod1`, mit
der externen `br_playerships.mat` war erfolgreich. Diffuse DDS sowie Normal-,
Roughness- und Metallic-Surface-Texturen wurden in den Produktions-PBR-Draw
hochgeladen; die 4/4 Coverage-Proben trafen Geometrie. Die Surface-Maps wurden
über den aktiven NAP-Snapshot geladen.

Ein zweiter Lauf ohne externe MAT-Datei konnte für `br_elite` keinen
indizierten VMesh-Draw auflösen. Die Materialbibliothek dieses Assets liegt
extern; deshalb belegt dieser Lauf die eingebettete Texturauflösung nicht.

Zur Suche nach einem geeigneten Fixture wurden zusätzlich alle elf CMPs des
verifizierten 23-Einträge-NAP-Pakets `cmp-multisubmesh-qa` ohne externe MAT
geöffnet. Alle elf Root-Meshes wurden gezeichnet, aber bei allen blieb das MAT-Material
unaufgelöst. Das Paket bietet daher keinen
Laufzeitbeleg für eingebettete MAT/TXM-Daten. Der neue Suchpfad für Texturen aus
CMP-Komponenten und CMP-TXM ist implementiert, aber mit einem Asset mit
eingebetteter Materialbibliothek noch nicht zur Laufzeit bestätigt. Die
Einzelteil-Draws sind keine vollständige CMP-Montage oder Ingame-Abnahme. Der
verwendete Intel Haswell Vulkan-Treiber meldet unvollständige Unterstützung.

Ausführliche Ausgangsdaten und Paketprovenienz: [NAP SDL_GPU CMP-Part A/B](cmp-part-transform-20261019/README.md)
und [Bretonia Elite Material-Surface-Smoke](br-elite-sdl-gpu-nap-20261019/README.md).
