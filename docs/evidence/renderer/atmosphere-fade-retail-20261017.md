# AtmosphereMaterial Fade: Retail-Daten- und Binärprüfung (2026-10-17)

## Retail-MAT

`/home/masterbee/Dokumente/FL/DATA/SOLAR/PLANETS/PLANET_EARTH/planet_earth.mat`
enthält den UTF-Knoten `Material library/planet_earth_atmosphere` mit:

| MAT-Feld | Wert |
|---|---:|
| `Type` | `AtmosphereMaterial` |
| `Fade` | `1.1` |
| `Alpha` | `0.6` |
| `Scale` | `1.025` |

Die Werte wurden mit `UtfFile.parseFile` und `Material.FromNode` gelesen,
nachdem der Harness wie der Spieldatenpfad eine globale `MaterialMap`
initialisiert hatte. Ohne diese Initialisierung wirft `Material.FromNode` bei
`MaterialMap.Instance.Get(...)` eine NullReferenceException; `MatFile` fängt
den Fehler pro Material ab und liefert anschließend eine leere Materialliste.
Der erste Harnesslauf ohne `MaterialMap` war daher kein Befund zur Retail-Datei.

Das bestätigt den MAT-Eingabewert. Es zeigt nicht, wie `shading.dll` ihn
verwendet.

Der gleiche Parserlauf über alle 239 `*.mat`-Dateien unter
`../Data/NAP/Material/` fand 78 Atmosphärenmaterialien in 78 Planeten-MATs. Alle
78 setzen `Fade=1.1` und verwenden die Textur `atmosphere`. `Alpha` variiert:
36 Materialien setzen `0.6`, 34 setzen `0.7`, vier `0.3`, zwei `0.4` und zwei
`0.5`. `Scale` ist bei 48 Materialien `1.025` und bei 30 `1.03`. Die
Verteilung bestätigt, dass `Fade` in diesem Retaildatenbestand konstant ist;
sie belegt weiterhin keine konkrete Shaderwirkung.

## Binärspur

- `shading.dll`, SHA-256
  `3c590a134b2f0bb4d6aecfbbca59dba58733017127705b25af535c2c7bfbc15d`.
- Ghidra 12.1.4, vorhandenes `FreelancerRetail`-Projekt, `-noanalysis`.
- Die untersuchten Material-VTable-Funktionen und der Render-/Bindepfad
  enthalten keine eindeutige Zuordnung des MAT-Felds `Fade` zu einer
  Shaderoperation oder Uniform.
- String-Xref-Suche in `flmaterials.dll` fand weder `AtmosphereMaterial` noch
  `Fade`.

Das ist kein Beweis, dass die Retail-Engine den Wert ignoriert: Feldzugriff und
Shaderberechnung können ohne symbolische Namen oder über generische
Materialdaten laufen. `Atmosphere.frag.hlsl` im Client verwendet den
übertragenen `Fade`-Parameter derzeit nicht. Eine Kurve wie `pow`, `lerp` oder
eine Alpha-Skalierung wäre mit den vorliegenden Belegen geraten und wird nicht
als Retail-Verhalten umgesetzt.

## Nächster belastbarer Schritt

Die Werte `Fade` und `Alpha` müssen in einer kontrollierten Planetenansicht
gegen den Retail-Client oder eine aus dem Originalshader rekonstruierte
Parameterwirkung verglichen werden. Danach kann die Shaderänderung mit einem
reproduzierbaren Bildvergleich abgesichert werden.

Die unveränderten Ghidra-Auszüge und Metadaten liegen außerhalb des Git-Repos
unter `/home/masterbee/Dokumente/FL/reverse-engineering/librelancer/exports/`.

## Follow-up Ghidra inspection (2026-10-18)

The targeted `shading.dll` string references for `Fade` resolve to registered
`Fade 1D Texture` properties: texture name, wrap mode, and U/V address modes.
The associated material setup binds the 1D texture resource and configures its
sampler. These references do not identify a scalar MAT `Fade` uniform or its
shader equation. The inspection therefore narrows the earlier string search
but still does not establish how retail uses the MAT value `Fade=1.1`.

The function and instruction exports, with `shading.dll` hash metadata, are
stored under `/home/masterbee/Dokumente/FL/reverse-engineering/librelancer/exports/2026-10-18-atmosphere/`.

## Follow-up property-table trace (2026-10-19)

Ghidra 12.1.4 inspected the `AtmosphereMaterial` vtable property-table
initializer at `shading.dll:0x06eb25c0` and the render-state setup routine at
`0x06eb2b40` (vtable slot 12). The property table registers a scalar property
with key `Fade` and display label `Fade Off`, separately from the Fade 1D
texture name and sampler settings. This confirms the scalar and texture controls
are distinct.

The render-state routine binds the material constant block beginning at object
offset `0x20` and the texture/sampler state, but the decompilation does not
identify which constant carries `Fade` or how the retail shader uses it. Keep
the shader unchanged until that mapping or a controlled Retail/LibreLancer
planet comparison establishes the behavior. The new exports and metadata are
under `/home/masterbee/Dokumente/FL/reverse-engineering/librelancer/exports/2026-10-19-atmosphere/`;
the investigation note is
`/home/masterbee/Dokumente/FL/reverse-engineering/librelancer/notes/2026-10-19-atmosphere-fade-followup.md`.

## Follow-up binary-format check (2026-10-20)

A byte scan of the exact `shading.dll` identified by the SHA-256 above found no
`DXBC` or `DXIL` container signature. That DLL therefore does not contain a
directly extractable DXBC/DXIL shader for this material. This does not rule out
shader code in another module or a fixed-function/material-constant path. The
checked out LibreLancer upstream source at `af16981cc` still carries the same
unimplemented `Fade` TODO, so it supplies no independent behavior reference.
The local `Atmosphere.frag.hlsl` remains unchanged; no formula is inferred from
this binary scan.

## Main-executable registration trace (2026-10-20)

A read-only Ghidra 12.1.4 analysis of `/home/masterbee/Dokumente/FL/EXE/Freelancer.exe`
(SHA-256 `ea4cb797acb1a31a7841f67200fb022a056af4df7b2f7216f8ae6424cb6d1fe9`)
found the string `AtmosphereMaterialConfig` at VA `0x5e6f88`. Its only reported
reference is the instruction at `0x5b41c8`, which stores that string pointer at
`[EAX+4]`. Ghidra did not assign the instruction to a procedure. This supports
a material-configuration registration label, but does not reveal the scalar
`Fade` value's transfer, constant-buffer offset, or render equation.

A byte scan of `Freelancer.exe`, `shading.dll`, `flmaterials.dll`, `rendcomp.dll`,
`alchemy.dll`, `common.dll`, `engbase.dll`, `thorn.dll`, and `deformable2.dll`
found no `DXBC`, `DXIL`, or `SPIR-V` signatures. `Freelancer.exe` also contains
a `Fade` string, and `alchemy.dll` contains one, but their code paths have not
been established. These scans do not rule out embedded or encoded shader data.
The MAT scalar's behavior remains unknown; `Atmosphere.frag.hlsl` is unchanged.

## Follow-up class-registration trace (2026-10-24)

A fresh REA/Ghidra 12.1.4 analysis of the same Retail `shading.dll` confirms
that `FUN_06eb1000` constructs and registers the distinct class name
`AtmosphereMaterial` (Evidence
`ev_e8a6bac0d7b74279baee458e94cbbfb1fd6028f7e0141c2f55e621c72aca98d6`). The
material factory `FUN_06ecf440` calls this constructor among other material
registrations (Evidence
`ev_206784713ae8462b5d262fcc0d3176dbcdc783380ba5030906d8ba733448df39`). Its
render-state routine `FUN_06eb2b40` binds a material constant block, texture and
sampler state (Evidence
`ev_6dd444a1c53733aa5d6ac515d2c189c03acfc0046da27ea9745889caef29ae53`), but
does not expose the `Fade` scalar's constant offset or shader equation.

The five `Fade`-related strings are each stored through a separate global slot
by an instruction in code Ghidra did not classify into a function:
`Fade Off` at `0x6eb27fb` writes the pointer to `0x6ed7e70`; Fade 1D Texture V
Address Mode at `0x6eb27b0` writes `0x6ed7e24`; U Address Mode at `0x6eb2764`
writes `0x6ed7dd8`; Wrap Mode at `0x6eb2718` writes `0x6ed7d8c`; and Name at
`0x6eb26d0` writes `0x6ed7d40`. Exact-instruction Evidence IDs are
`ev_5187e43b8b77fff83336bc381d185292f537c91c0e936796befbe34855e639bf`,
`ev_74002b20058599dc762eaca6df850b2da1434fa45752a85ce021c4cf4d9a117f`,
`ev_de98eb56fd36995d53e5893fb2be167372f3fd1d0f2132c2929747d6ccab647b`,
`ev_0a77a9602a868ddf023d08a57f0c459212d9bed7b59f4b96e0e13d105e08fb0f`, and
`ev_4658b139f2b055da8b5cd5840a681f3133ff0a75f3db2fca5af09601d9a06683`.
Xref queries for those five slots returned only their respective initializer
writes. This confirms separate registered settings, not their runtime
consumption. The complete bounded trace is preserved in
`Data/NAP/QA/atmosphere-parity-20261024/atmosphere-material-registration-rea.json`;
the `Atmosphere` literal trace is Evidence
`ev_84d3dc726ccccd406c8db3c9716d2f048c937c79944bfe4aaf9b2df613ed3a4f`.

## Follow-up render-state trace (2026-10-24)

A fresh Ghidra 12.1.4 analysis of the same `shading.dll` (`target-3c590a134b2f.dll`)
inspected `FUN_06eb2b40`, the AtmosphereMaterial render-state routine (Evidence
`ev_278a4d2bbde556bf58051a335177a4281128bcf291aaf84a16db50699a1e36c3`). When
the material is enabled, it binds a constant block from object offset `+0x20`,
the diffuse texture and sampler, and device parameters at slots 0, 11, 13, and
14. This confirms the material has a multi-constant render path, but the
indirect constant-buffer binder does not reveal which member corresponds to
`Fade`.

The `Fade Off` descriptor global at `0x6ed7e70` has only its initializer as a
static xref (Evidence
`ev_6557ea487f38e7d5031b4d4a8356839273ec0a69155556d6dcb9c776b5c6d31c`). This
is consistent with generic property-table dispatch; it does not expose the
setter or runtime consumer. Ghidra's function signature also reports a stale
PDB reference with unknown identity, so recovered names and types may be
missing.

The observations are retained in
`/home/masterbee/Dokumente/FL/reverse-engineering/librelancer/snapshots/atmosphere-fade-followup-20261024.gpr`.
The scalar's transfer and shader effect remain unknown. Keep `Fade` out of the
shader equation until a setter/constant mapping or controlled Retail comparison
provides that evidence.

The shared property-value helper `FUN_06eb28f0` handles descriptor type `2` by
copying one 32-bit value into the descriptor payload (Evidence
`ev_fa9449be7f18327ea51f9eb67209fea2b763c631c064bf9802185d85c5a6a9da`). Its
caller `FUN_06eb4dc0` manages several typed values in one property record. This
confirms scalar storage in the generic property machinery, but does not map a
parsed `Fade` value to a concrete AtmosphereMaterial object offset or shader
constant.
## Follow-up scalar-default trace (2026-10-25)

A fresh byte read from the same Retail `shading.dll` (SHA-256
`3c590a134b2f0bb4d6aecfbbca59dba58733017127705b25af535c2c7bfbc15d`) covers
the default constants referenced by the AtmosphereMaterial property-table
initializer at `0x06eb25c0` (Evidence
`ev_c23cb46821a2ae181cc4b2832d4f558035640655ac8c131dcb88626d0a79f962`). The
scalar descriptor labeled `Fade Off` points to `0x06ed11c4`, whose stored
float is `1.0`. The adjacent `Alpha` and `Scale` descriptors point to
`0x06ed11c8` and `0x06ed11cc`, storing `0.75` and `1.025` respectively. The
Fade descriptor's other two typed values point at negative and positive
`FLT_MAX`; their meaning as range bounds is plausible from the layout but is
not confirmed by the generic descriptor helper.

The Retail Earth MAT sets `Fade=1.1`, overriding this default. This confirms
that the scalar property has a nonzero default and is distinct from the Fade
1D texture settings. It still does not show the parsed value's transfer to a
shader constant or any shader equation. The current `Atmosphere.frag.hlsl`
continues to declare but not use its `Fade` uniform; no formula should be
inferred from the default alone. The MCP Ghidra provider failed during that
follow-up, but a separate REA CLI Ghidra trace later that day recovered the
generic property setter described below.

## Follow-up generic property setter trace (2026-10-25)

REA CLI with Ghidra 12.1.4 decompiled Retail `shading.dll` procedure
`FUN_06eb23c0` (Evidence
`ev_f19ad64a042e8f0948a40d520ba14cf8e3768bfc40631ec3a5a919f886027004`). The
routine first asks a virtual method at object vtable offset `+0x70` for a
property destination. For descriptor type `2`, its generic switch copies the
single 32-bit value at `param_2[1]` to that destination. After this copy, it
checks property names `Dc` and `Oc` for additional derived-state updates; there
is no explicit `Fade` name branch in this routine. This is evidence for a
candidate generic scalar-write path, not proof that the parsed `Fade` reaches
this routine or identifying the destination returned for that property.

The separately traced `FUN_06eb28f0` copies type-2 values into a generic
property descriptor payload (Evidence
`ev_e830939b48c8265d65814dd72a400b289afa728b17dcdaece178e6332f9eae7d`). It
covers descriptor storage, not the missing descriptor-to-material field map.
Retail `FUN_06eb2b40` passes a pointer at object offset `+0x20` to a virtual
constant-block binder at vtable offset `+0xac` (Evidence
`ev_27e4a684919cbed9812d22284b60586a17d60dbf7b9bba9208f4a8a4192dd127`). The
available traces do not establish whether the `Fade` destination lies in that
block, nor its byte offset or shader meaning. The Retail Fade equation and
controlled Retail-versus-Client approach comparison remain open; do not infer
a shader formula from the scalar default or generic setter alone.

## AtmosphereMaterial VTable-Slots: statischer Widerspruch (2026-10-25)

`FUN_06eb1000` allokiert ein 12-Byte-Objekt, setzt dessen VTable auf
`0x06ed11e0`, versieht es mit dem Namen `AtmosphereMaterial` und registriert es
bei DACOM. Das belegt die VTable des Registrierungsobjekts; allein daraus folgt
nicht, dass jede zur Laufzeit beschriebene Materialinstanz dieselbe VTable
trägt.

Der `.rdata`-Scan des Retail-Binaries findet 13 statische VTable-Einträge für
`FUN_06eb23c0`. Bei allen dreizehn steht im vorangehenden Slot `+0x70` der
Zeiger `FUN_06eb2090`; für die registrierte VTable liegt der Setter bei
`+0x78`. Die Rohdaten und der vollständige Objdump stammen aus
`shading.dll` (SHA-256
`3c590a134b2f0bb4d6aecfbbca59dba58733017127705b25af535c2c7bfbc15d`, Objdump-
Bundle Evidence
`ev_69ea037074c95441563b9c003092ab842fad85e9b7dc18d03c55f21b7dd17741`).

Das steht in Spannung zum Aufrufvertrag: `FUN_06eb23c0` verwendet den
Rückgabewert des virtuellen `+0x70`-Aufrufs als Zeiger und schreibt bei
bekannten Property-Typen an diese Adresse. Der ausführbare Code ab
`0x06eb2090` durchläuft Einträge ab `this+0x18` (Anzahl `this+0x1c`, Schritt
`0x2c`), aktualisiert Zustandsbytes bei `this+0x64`/`this+0x65` und zeigt
Rückkehrpfade mit `EAX=0` oder `EAX=1`. Ghidras Standardanalyse erkennt an
`0x06eb2090` keine Funktionsgrenze. In einer separaten Headless-Analyse mit
Ghidra 12.1.4 wurde die Adresse temporär als Funktion angelegt; der erkannte
Körper reicht bis `0x06eb22ad` und dekompiliert als `void`. Die Parameter und
das durch den Alloca-Helfer clobberte `ECX` bleiben dabei unzuverlässig. Der
maschinelle Rückgabepfad und der dekompilierte `void`-Typ erklären somit nicht,
warum der Setter den EAX-Wert als Adresse dereferenziert. Diese Kombination
bleibt ungeklärt; sie rechtfertigt nicht, `FUN_06eb2090` als
Fade-Feldresolver zu benennen.

Offen bleiben die korrekte Funktionsgrenze und Signatur dieses Slots, die
Laufzeit-VTable des von `FUN_06eb23c0` bearbeiteten Objekts, der konkrete
Fade-Feldoffset und die Shaderwirkung. Die Widerlegung des Widerspruchs muss
vor einer aus dem Setter abgeleiteten Fade-Implementierung erfolgen.

## Follow-up render-state recheck (2026-10-31)

A fresh read-only REA/Ghidra 12.1.4 analysis of the same `shading.dll` hash
reconfirmed `FUN_06eb2b40` as a 247-byte function body (`0x06eb2b40` through
`0x06eb2c36`). Its decompilation checks the enabled flag, passes the object
pointer at `+0x20` to the virtual constant-block binder at vtable offset
`+0xac`, then binds the diffuse texture/sampler and material state. This
reproduces the prior render-state observation; it does not expose the constant
layout or a `Fade` field offset. The `Fade Off` string still has only its
initializer xref, an instruction outside a Ghidra-classified function. This is
consistent with the prior descriptor-table finding and yields no runtime
consumer.

Evidence IDs for this recheck are
`ev_043984bcaccd64c2127d39893d88bc7217c57f66693ecb38013de0efdfbadef0`
(function dossier) and
`ev_b85f8f27469516e80b849c83ca5fb855760bdfccbad1dc21c0fbc377de94e9fa`
(string xref). The analysis remains limited by targetless indirect calls,
generic property dispatch, and missing original shader code. No source change
to `Atmosphere.frag.hlsl` is justified by this recheck; the Retail scalar
transfer and equation, and controlled Retail image comparison, remain open.
