# BeamBolt `flash_size`-Untersuchung (2026-10-20)

Die Retail-Referenz `/home/masterbee/Dokumente/FL/EXE/Freelancer.exe`
(SHA-256 `ea4cb797acb1a31a7841f67200fb022a056af4df7b2f7216f8ae6424cb6d1fe9`)
wurde mit REA/Ghidra 12.1.4 statisch untersucht. Der Befund ist
Referenzimplementierung, kein Laufzeitvergleich.

Der BeamBolt-INI-Parser (`FUN_0042e4a0`) speichert `flash_size` am Offset
`+0x78` des Beam-Datensatzes. Die Beam-Geometriefunktion (`FUN_004fb1e0`)
liest diesen Wert nur, wenn ihr zweiter Parameter exakt `0` ist. In diesem
Zweig ersetzt `flash_size` die lokale Kernbreite; die lokale Breite des Kopfes
wird anschließend als `max(head_width, flash_size)` gewählt. Bei einem von
null verschiedenen zweiten Parameter verwendet dieselbe Stelle `core_width`.
Die Funktion zieht die so gewählte Breite von `tip_length` und `tail_length`
ab und multipliziert diese Längen mit dem zweiten Parameter. Auch
`core_length` wird mit diesem Parameter skaliert.

Damit ist der Wert kein zusätzlicher Effekt oder Licht, sondern Teil der
anfänglichen Beam-Geometrie. Die Aufrufstelle und die Bedeutung/Einheit des
zweiten Parameters sind in dieser Analyse noch nicht ausreichend geklärt.
Der Client übergibt momentan die zurückgelegte Projektilstrecke als
`maxTrailLen` und kürzt damit Core und Tail auf Weltlängen. Das ist nicht
nachweislich dieselbe Größe wie der Retail-Parameter. `flash_size` pauschal
auf `HeadWidth` oder `maxTrailLen` abzubilden wäre daher spekulativ.

Eine erneute Ghidra-Prüfung bestätigt einen direkten Retail-Aufruf von
`0x4fa21f` nach `FUN_004fb1e0` bei `0x4fb1e0`. Die Aufrufinstruktion liegt
außerhalb einer von Ghidra erkannten Funktion; der Aufrufer und die Belegung
des zweiten Parameters bleiben deshalb unaufgelöst. Die Referenzbeziehung
belegt keinen Laufzeitwert.

**Status:** Der bestehende TODO in `BeamsBuffer.AddBeamBolt` bleibt offen.
Vor einer Geometrieänderung muss der Retail-Aufrufpfad oder ein kontrollierter
Sichtvergleich für einen BeamBolt mit deutlich abweichendem `flash_size` und
`head_width` ermittelt werden. Ein solcher Laufzeitvergleich wurde hier nicht
durchgeführt.

## Erneute Aufrufspur (2026-10-31)

Eine frische REA/Ghidra-12.1.4-Analyse derselben Retail-EXE bestätigt, dass
`0x4fa21f` die einzige statische Referenz auf `FUN_004fb1e0` ist
(`ev_f6b69e69f39d5863484551c3ad61474829d4b7ace4cc22db99a256dd14198e41`).
Ghidra ordnet den Aufruf keinem Funktionskörper zu; `0x4fa1c0`, `0x4fa200` und
`0x4fa21f` liegen laut Containment-Abfrage außerhalb erkannter Prozeduren.

Der unmittelbar beobachtete Aufrufaufbau lautet: `MOV ECX,[ESP+8]` bei
`0x4fa20e`, `MOV EDX,[ESP+4]` bei `0x4fa212`, danach `PUSH ECX`, `PUSH EDX`,
`LEA EAX,[ESP+0x14]`, `PUSH EAX`, `MOV ECX,EBX` und der direkte `CALL` bei
`0x4fa21f`. Die Instruktionsbelege sind `ev_e12604c33d43559b7779244734622dc2b07f459e43c5cb18643e0470eee5ad17`,
`ev_c07efa8f51790b215f02fb97397568fa88114160359eeac2c6daa8191185a47b`,
`ev_c4407764661871f53d0af04f6aa65062d1b04e9214657ad9c8aa843b8dbaf477`,
`ev_781520f835a5f4a0b39d4a007014a182953607c7605d3f87560659aa2a26457b`,
`ev_b7a6ca22b53a1852bfca309ec3a13c669832a8197244d9c80321caf092e76509`,
`ev_d33dfff1cac23dffb248c7da472afe2c86e71de2f5cb3828284e98e8b02c7730`,
`ev_a9557378d6cdc0fa7a0d0c24111bc2631f16c930010113b1df0073130bc3afed` und
`ev_de41c6605df8129ca50069652f68b693a44a8536afb8f384e076957a858604ae`.
Die Instruktionen zeigen die geladenen Werte und Register, aber ohne
Funktionsgrenze oder vorgelagerten Laufzeitkontext kann daraus nicht bestimmt
werden, welcher Wert Ghidras `param_2` erreicht oder ob er null ist. Die
Geometrie-TODOs und der kontrollierte Sichtvergleich bleiben daher offen.


## Aufrufparameter weiter zurückverfolgt (2026-10-31)

Die Retail-Funktion `FUN_004fb1e0` hat die Ghidra-Signatur
`undefined4 FUN_004fb1e0(int param_1, float param_2)`
(Evidence `ev_ae0dd685126279a8d0bfda6b49e09120c61570cd77f2eea499d6a21bd6414fc0`).
Ihr zweiter Parameter steuert den beschriebenen Zweig: Nur bei `param_2 == 0.0`
verwendet sie `flash_size`; sonst verwendet sie `core_width`. Die Geometrie-
Längen werden mit `param_2` skaliert.

Der einzige direkte Call bleibt `0x4fa21f`; Ghidra findet dafür keine
zugehörige Prozedur (`ev_915a4a60048d10994c803a348303060e5688671f3a70a13301043c049fd596ff`).
Die umgebenden Retail-Instruktionen zeigen nun die Herkunft des Arguments:
bei `0x4fa1a1` wird `[EBX+0x78]` geladen, bei `0x4fa1a4` durch `[EBX+0x80]`
geteilt und das Ergebnis bei `0x4fa1aa` in den lokalen Stackwert `[ESP+4]`
geschrieben (Evidence `ev_f9eebbc79f8c4e12137f8ae7ae34a779090ec7677acf13cd7ddf87f8d17aae53`,
`ev_ca4005231eeff70c2f9b273a75c9413b56b0cb93a6aa5945f8390e23197e2ea4`,
`ev_6234e09333b10fa850486af9e6ded8dd078fa1ac0a952052f3a49e7cd70f321f`).
Im Call-Block wird dieser lokale Wert nach `EDX` geladen (`0x4fa212`), als
zweiter Stackparameter weitergereicht und der direkte Call ausgeführt
(`0x4fa20e`, `0x4fa212`, `0x4fa21f`; Evidence-IDs siehe vorherigen Abschnitt).
Die Methode selbst ist nicht als Prozedur erkannt; `0x4fa0a0` wird lediglich
über einen Dateneintrag bei `0x5d9dc8` referenziert
(`ev_cc42bf1336d458219c5962d2237d9dc7130c3ad0dca23cafb7dfb79e810a678b`).

Damit ist die Weitergabe genauer eingegrenzt: Retail übergibt an dieser Stelle
einen Quotienten zweier Objektfelder, nicht unmittelbar eine Weltlänge wie
`maxTrailLen`. Die Namen und Bedeutung der Felder, der vollständige
Kontrollfluss vor dem Ausschnitt und der tatsächliche Laufzeitwert bleiben
unbekannt. Der Befund beweist daher weder, dass der Quotient für gültige
BeamBolts null werden kann, noch dass `flash_size` im normalen Pfad wirkt. Eine
Geometrieänderung wäre weiterhin spekulativ; der kontrollierte Sichtvergleich
bleibt offen.
