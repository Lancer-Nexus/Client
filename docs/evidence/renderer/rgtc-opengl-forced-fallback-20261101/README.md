# Erzwungener OpenGL-RGTC-Fallback — 2026-11-01

Der Debug-Client wurde mit `librelancer_norgtc=1` gestartet. Der Override
meldet RGTC für diesen Prozess als nicht verfügbar, obwohl der Mesa Intel Iris
Xe OpenGL-4.6-Treiber die Kompression normalerweise anbietet. Der Lauf prüfte
damit gezielt den Fallbackpfad, nicht ein Gerät ohne physische RGTC-Unterstützung.

Der Smoke erstellte ein synthetisches 5×3-ATI2/BC5-DDS im Speicher, lud es über
`ImageLib.DDS.FromStream`, zeichnete die resultierende Textur mit Renderer2D und
las den Backbuffer aus. Alle 15 BGRA-Pixel stimmen exakt mit einer unabhängigen
Aufrufreferenz der CPU-Funktion `Rgtc.Decompress` überein. Es wurden keine
NAP-Daten verwendet.

Aufruf:

```sh
librelancer_norgtc=1 SDL_VIDEODRIVER=x11 \
  src/lancer/bin/Debug/net10.0/lancer --gl-rgtc-fallback-smoke
```

Build: 22 Projekte, 0 Fehler, 153 Warnungen. Der gefilterte Laufzeitlog hat
SHA-256 `7adbf4a25a0fd882b348817698bf3d9189ccfb2182ff5fb79d60cfe89dff096a` und liegt in [runtime.log](runtime.log).
