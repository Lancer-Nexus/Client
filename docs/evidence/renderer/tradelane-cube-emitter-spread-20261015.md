# Tradelane-Effekt: ALE-Emission und Cube-Emitter (15.10.2026)

## ALE-Befund

`Data/NAP/Effects/fx/misc/gf_tradelaneinship01.ale` wurde mit LibreLancers eigenem `AleFile`-Parser ausgelesen. Die Datei enthält 15 Referenzen im Haupteffekt `tradelaneinship01`, acht Verbindungen und insgesamt drei Effekte. Die Referenzen verwenden `FxRectAppearance`, `FxConeEmitter`, `FxAirField`, `FxCubeEmitter` und `FxParticleAppearance`; diese Klassen sind im `ParticleLibrary.NodeFromAle` registriert. Der CRC `ee223b51` bezeichnet den erwarteten Attachment-Knoten (`CRC_ATTACHMENT_NODE`), nicht eine fehlende Effektklasse.

Der Effekt `tradelanedonutshooter` enthält einen `FxCubeEmitter`, der über `FxParticleAppearance.LifeName` den Effekt `tradelaneship01donut` für seine Partikel startet. Die NAP-Emitterdaten setzen `CubeEmitter_MinSpread=0` und `CubeEmitter_MaxSpread=15` (Grad), neben einem Druckwert von 10. Die Zufallskomponente des Spread-Winkels ist damit für diese Originalressource relevant.

## Eingrenzte Clientabweichung

`FxCubeEmitter.SetParticle` verwendete bisher `RandomInCone`, dessen Implementierung sofort `Vector3.UnitY` zurückgab. Dadurch wurden die NAP-Min-/MaxSpread-Werte ignoriert. Außerdem setzte der Würfelemittor keine Partikelnormale; diese wird im allgemeinen Partikelpfad nachträglich aus der Geschwindigkeit angenähert. Bei diesem ALE-Effekt muss die Streurichtung der lokalen Emissionsachse entsprechen, damit nachfolgende Air-Field-Interaktionen dieselbe Partikelausrichtung wie im Original erhalten.

Patch 2102 ersetzt die konstante Richtung durch eine gleichmäßig flächenverteilte Streuung im Kegel um lokale `+Z`, mit Winkel zwischen MinSpread und MaxSpread. Er weist die Richtung vor dem Transform außerdem als Partikelnormale zu. Der Node-Transform überführt Richtung und Position anschließend in denselben Effekt-Raum. Die Kugelkappenverteilung nutzt `z ∈ [cos(maxSpread), cos(minSpread)]`, sodass sie den ALE-Winkelbereich um `+Y` ohne zusätzliche Halbierung einhält. Eine Retail-/Client-Bildabnahme der kompletten Trade-Lane-Sequenz bleibt offen.

## Upstream-Abgleich

Der abgeglichene Upstream-Stand `c113747` (11.10.2026) enthält weiterhin `return Vector3.UnitY` in `FxCubeEmitter.RandomInCone`; die alten zufälligen Zeilen sind auskommentiert. Er liefert daher für diesen Cube-Emitter keine brauchbare Referenz für den Retaileffekt. Der aktive Cone-Emitter im selben Upstream-Stand berechnet dagegen den Spread um `+Y` mit `UnitX` als Kippachse und zufälligem Azimut. Patch 2102 übernimmt diese konsistente ALE-Konvention für den Trade-Lane-Cube-Emitter.

## Prüfumfang

- NAP-INI- und ALE-Dateivorkommen sowie die konkreten Emissionswerte wurden direkt gelesen.
- Die betreffende ALE-Datei enthält drei Effekte; `tradelanedonutshooter_Cube.emt` ist ein `FxCubeEmitter`, Width/Height/Depth jeweils 5, MinSpread 0° und MaxSpread 15°.
- Der korrigierte Debug-Build von `LibreLancer.csproj` endete mit 0 Fehlern und 120 Warnungen aus dem bestehenden Bestand.
- Der Patch lässt sich rückwärts gegen den angewendeten Emitter-Overlay prüfen und ist syntaktisch gültig.
- Ein synchroner visueller Eintritts-/Fahrt-/Austrittvergleich mit Freelancer wurde noch nicht aufgenommen; die visuelle Gleichheit bleibt offen.
