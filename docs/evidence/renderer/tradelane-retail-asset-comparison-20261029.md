# Tradeline-Effekt: Retail-/NAP-Assetvergleich (29.10.2026)

## Retail-Auswahl

Die Retail-Definition `DATA/FX/effects.ini` weist
`basic_tl_player_travel` den Typ `EFT_LANE_SHIP_TRAVEL` und den sichtbaren
Effekt `tradelaneinship01` zu. `DATA/FX/MISC/misc_ale.ini` bindet diesen an
`fx\\misc\\gf_tradelaneinship01.ale` und lädt `sarma.txm`,
`planetflare.txm` sowie `kioncannon.txm`.

Die Retail-ALE ist byteidentisch mit der für den Client ausgewählten Datei:

| Datei | Retail-SHA-256 | NAP-SHA-256 |
|---|---|---|
| `gf_tradelaneinship01.ale` | `5a300cfc74fa495871437d4b8e9daa0f94464303a47a64dd495030f324de37c0` | `5a300cfc74fa495871437d4b8e9daa0f94464303a47a64dd495030f324de37c0` |

## Texturbibliotheken

Alle drei TXM-Dateien unterscheiden sich byteweise zwischen Retail und NAP:

| TXM | Retail-SHA-256 | NAP-SHA-256 | Sprite-Befund |
|---|---|---|---|
| `planetflare.txm` | `34f56a02d85ed3966c1021430f476788156af2cc943f7a86cf5ec3bc716c3c65` | `51c419e54350867cf0a27edb31b270d92b30a009ec1c5b2369a83e114e4b6eb7` | Retail-Top-Mip 64×64, NAP 256×256; `planetflare/planetflare` weicht sichtbar ab. |
| `sarma.txm` | `793a48d9883d5baca7a5e2f27d99dd210945086f95df2306624fad9e5a63390a` | `71779c6f312d6083b836ff7089fda4f1e81f1fd67925e9622dea11bf80b8085c` | Retail-Top-Mip 64×64, NAP 256×256; `sarma/small-flare` weicht sichtbar ab. |
| `kioncannon.txm` | `e037cead521d82e65697d90b04025addd96560840f12865234066f5e34b486cb` | `701997572d4bd140c44ab1f320e3b2d66de9a4ce0d2214c2a7278d84cb7b6765` | Die untersuchten Sprites `kioncanlongspark` und `kioncanring` sind visuell deutlich näher beieinander. |

Bei größenangepasstem Spritevergleich beträgt die RGBA-MAE für
`planetflare/planetflare` 26,43 / 22,24 / 11,16 / 1,57 und für
`sarma/small-flare` 27,53 / 27,61 / 28,56 / 7,67 (je Kanal, 0–255).
Die Abweichung betrifft damit vorwiegend RGB-Farbe und Leuchtform. Das passt
als mögliche Erklärung zur überstrahlten Ansicht, beweist aber keine Ursache.

## Eingrenzung

Die ALE-Parität schließt eine abweichende Effektdatei aus. Die
Texturbibliotheken bleiben konkrete Kandidaten; Renderzustand, Blendverhalten,
Sortierung, Auflösung/LOD, Partikelanordnung und sRGB/HDR-Farbbehandlung sind
dadurch nicht ausgeschlossen. Es gab in diesem Abgleich keinen kontrollierten
Retail-/Client-Lauf derselben Tradeline-Szene. Daher weder Retail-TXM in die
kanonischen NAP-Assets übernehmen noch den Renderer anhand dieses
Assetvergleichs ändern.

Ein isoliertes Retail-TXM-Overlay wurde aus ausschließlich unter
`Data/NAP/QA/tradelane-retail-textures-20261029/source/` liegenden Dateien
gepackt. `nexus-pack verify` bestätigte drei Einträge; das Archiv hat SHA-256
`efde60478631e8b447076519433c16b59e9602fe77097626794034ed2098ba81`.
Dateiliste, Retail-Quellpfade und Hashes stehen in der dortigen
[`README.md`](../../../Data/NAP/QA/tradelane-retail-textures-20261029/README.md).
Das Overlay wurde in das QA-Manifest `tradelane-retail-txms-20261029` mit
Material-Override aufgenommen; Manifest und Archiv wurden vor dem Start
verifiziert.

Der Client startete mit diesem Overlay und einer lokalen Retail-Datenbasis bis
in den LI01-Raum. Ein Frame-Capture liegt unter
`Data/NAP/QA/tradelane-retail-textures-20261029/runtime/captures/`. Er zeigt
keinen Tradeline-Eintritt und belegt deshalb weder die gewünschte
Ringdarstellung noch einen Effektunterschied. Der vorbereitete
Standalone-Spielstand reproduziert den behaupteten Ring-146-Zustand nicht
zuverlässig. Der kontrollierte Retail-/Client-Bildvergleich bleibt offen;
Rendereränderungen sind durch diesen Lauf nicht begründet.
