# Hi02 Renderer-Lauf auf llvmpipe (2026-10-20)

Diese Aufnahmen stammen aus zwei gestarteten Release-Client-Läufen in derselben Hi02-Szene. Sie dokumentieren, dass der korrigierte NAP-Stage und der OpenGL-Spielrenderer unter Xvfb starten und ein Bild ausgeben.

| Aufnahme | Renderoptionen |
|---|---|
| `options-on.png` | `surface_normal_maps`, `surface_pbr_maps`, `pbr_environment_maps`, `surface_generated_tangents` und `render_hdr` aktiv |
| `options-off.png` | Dieselben fünf Optionen über Startparameter deaktiviert |

Beide Läufe verwendeten denselben Hi02-Save, 640x360 als Client-Auflösung, 640x480 Frame-Readback und dasselbe aktive NAP-Manifest `illum-detail-hdr-qa-20261019` mit 14 Paketen. Vor dem Start wurden die Inhaltsversionen der Archive gegen `active.json` abgeglichen; alle passten. Die Paketarchive stammen aus `Data/NAP/`. Der Client war Release `19edc4a-git (20261019)`.

## Aussagegrenzen

Die Bilder sind keine kontrollierte Pixel-A/B-Messung: Sie wurden in getrennten Läufen nach jeweils 120 nicht-Cutscene-Spaceframes aufgenommen. NPCs, Schüsse, Partikel und Beleuchtung ändern sich währenddessen. Die Unterschiede in der Planetendarstellung sind deshalb ein visueller Hinweis, aber kein Beleg für die isolierte Wirkung oder Qualität einzelner Maps. Die Nebel- und Waffenbilder zeigen zugleich, dass der normale Spielrenderer die Szene ausgibt.

Die Umgebung war Xvfb `:99` und Mesa llvmpipe (OpenGL 4.5, Software-Rendering). Der ursprüngliche Hänger lag in `gtk_init_check()` beim Wayland-Display-Roundtrip eines nativen GTK-Dialogs, bevor GL initialisiert wurde. Für den erfolgreichen Start wurden `SDL_VIDEODRIVER=x11`, `GDK_BACKEND=x11`, `GTK_USE_PORTAL=0` gesetzt und Wayland-Variablen entfernt.

Ein 300-Frame-Profil wurde versucht, aber wegen der starken llvmpipe-Überlastung nach 180 Sekunden abgebrochen. Es entstand keine CSV; diese Läufe liefern daher keine FPS- oder GPU-Kostenwerte. Das NAP-only-Laden bis `UI: Interface loaded`, der Eintritt in Hi02 und beide 640x480-Bilder wurden bestätigt.
