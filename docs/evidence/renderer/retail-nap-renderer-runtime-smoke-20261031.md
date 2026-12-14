# Retail-NAP-Renderer-Laufzeitsmoke (2026-10-31)

## Aufbau und Herkunft

Der NAP-Eingabebaum wurde vor dem Packen unter
`Data/NAP/QA/renderer-runtime-retail/DATA` zusammengestellt. Er enthielt den
Retail-DATA-Bestand sowie `EXE/freelancer.ini`, `EXE/dacom.ini` und
`EXE/newplayer.fl`. Das Archiv wurde ausschließlich aus diesem NAP-eigenen
Eingabebaum erzeugt. Anschließend wurden alle 8.371 Archiveinträge und das
aktive Manifest geprüft. Die Anwendung lag separat unter `/tmp`; neben ihr
gab es kein loses `DATA`- oder `data`-Verzeichnis. Bootstrap-Dateien aus
`EXE` stammten ebenfalls aus dem NAP-Eingabebaum.

- Archiv: 537.975.426 Byte, SHA-256
  `01422b56ec85b6f1f1cb7a1a204baf860fe5d11eac1dbab7d02582ed2a48b63f`
- Paket-ID: `227ee3df-3387-650a-8394-dd2e92282d65`, Inhaltsversion 1
- Aktives Manifest: `renderer-retail-20261031-v2`, SHA-256
  `09d6a43923ee9790589f4d3a8c04a29c24ba79af61bfc951708bd678d6ef66ca`
- Release-Client `lancer.dll` SHA-256:
  `cdb219a57aedcd2e764922c92a04486eb8408e44e83087a42ab6455e59c773d3`

Die aktive Momentaufnahme wurde vor dem Start gegen Paketpfade, Größen und
Hashes verifiziert. Der Release-Build umfasste 22 Projekte, 0 Fehler und 120
Warnungen.

## Laufzeitbeobachtung

Der Client startete auf SDL2/OpenGL 4.5 mit Mesa 25.2.8 llvmpipe in einem
1280×720-Xephyr-Display mit `--new-game --invulnerable=on`. Das Log erreicht
`Finished loading game data` und `Interface loaded`; anschließend werden
M01A-Trigger ausgeführt und `missions\m01a\m01a_fp7_01.thn` aufgerufen. Im
sauberen Lauf wurden kein Engine-Absturz und keine Exception beobachtet.

Der aufgenommene FP7-Liveframe ist
[fp7-live-frame.png](../../../Data/NAP/QA/renderer-runtime-retail-20261031/fp7-live-frame.png)
(SHA-256 `d016f7196bb96bbfc5386ae72c8a388f97eb9fcfcedaa33e87d73b1533d90b4a`).
Laufzeitlog, Manifest, Prüfsummen, Inventarliste und Zusammenfassung liegen im
selben [QA-Verzeichnis](../../../Data/NAP/QA/renderer-runtime-retail-20261031/).

## Grenze

Das ist ein Start- und Render-Smoke mit Software-OpenGL. Er bestätigt weder
Hardware-GPU-Verhalten noch Bildqualität oder Parität mit Retail. Der Frame ist
kein kontrollierter Vergleich mit identischer Retail-Kamera.
