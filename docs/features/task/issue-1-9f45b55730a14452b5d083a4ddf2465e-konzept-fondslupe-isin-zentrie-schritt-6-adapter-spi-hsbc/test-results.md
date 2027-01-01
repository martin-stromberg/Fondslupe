# Testergebnisse — Schritt 6

Ausführungsdatum: 2026-12-31, lokale Entwicklungsmaschine, vollständig netzunabhängige automatisierte Tests.

## Gesamtergebnis

| Prüfung | Ergebnis |
|---|---|
| `dotnet test Fondslupe.slnx` (Release) | **233/233 bestanden**, 0 Fehler, 0 übersprungen |
| Coverage (XPlat Code Coverage, cobertura) | **line-rate 0,9117** — deutlich über dem 50-%-Gate |
| `npm run test:release` | **33/33 bestanden** (nach `npm ci` im frischen Worktree — Umgebungsvoraussetzung, kein Defekt) |
| `dotnet format Fondslupe.slnx --verify-no-changes` | **sauber** |

## Neue Tests in diesem Schritt (29)

| Testdatei | Tests | Inhalt |
|---|---|---|
| `HsbcHoldingsAdapterTests` | 12 | Selbstbeschreibung, explizite Supports-Entscheidung, Golden-Fixture-Vollnormalisierung (1290 Positionen, Stichtag, Provenienz, SHA-256, exakte Gewichte, Feldleere), Mutationen (OLE-Magie, abgeschnitten, JSON-Bytes, geänderte Spalten, leere Tabelle, fehlender Stichtag), HTTP-Fehlerstatus, Timeout ohne Retry, unbekannte ISIN vor jedem Netzaufruf |
| `IssuerAdapterResolverTests` | 4 | Einzeltreffer, kein Treffer ohne Schätzung, fail-closed bei Mehrdeutigkeit, Selbstbeschreibungsliste |
| `IssuerAdapterRetrievalServiceTests` | 9 | Erfolgsimport mit Provenienz und Protokoll gegen reale SQLite-Datei, veralteter Stichtag zum Aufzeichnungsdatum (`reference-date-too-old`), unveränderter Bestand nach verworfenem Reimport, unbekannter Emittent ohne Gateway-Aufruf, ungültige ISIN, Timeout ohne Persistenz/Retry, geänderte Spalten, leere Tabelle, Duplikat ohne zweites Snapshot |
| `AdapterArchitectureTests` | 2 | Scan aller Adapterquellen auf Netzclient-/Socket-/Prozessmuster; genau eine Gateway-Implementierungsdatei |
| `AdapterHostWireabilityTests` | 2 | Produktiv-DI-Komposition (`WebApplicationFactory<Program>`): headless Ausführung mit Fixture-Gateway-Double und kontrollierter Zeit importiert 1290 Positionen; Produktiv registriert `HttpIssuerEgressGateway` als einzige Gateway-Implementierung |

## Betriebsnachweise / Fehler-Injektionen (alle lokal, testdouble-/fixture-basiert)

| Injektion | Ergebnis |
|---|---|
| HTTP-Timeout | `egress-timeout`, kein Snapshot, exakt ein Abruf, kein Retry |
| HTTP-Fehlerstatus (403) | `http-error-status` mit Statuscode im Text, exakt ein Abruf |
| Ungültiges XLS / JSON-artige Bytes | `invalid-format`, keine Positionen |
| Abgeschnittene Datei (50 %) | kontrollierte `AdapterException`, keine Teilpositionen |
| Geänderte Spalten | `changed-columns`, keine Teilschätzung |
| Leere Tabelle | `empty-table` |
| Fehlender Stichtag | `missing-reference-date` |
| Alter Stichtag (Fixture bei 2026-12-31) | Validierung `reference-date-too-old`, kein Import |
| Unbekannte ISIN/Emittent | `unsupported` persistiert, null Gateway-Aufrufe |
| Ungültige ISIN | Ablehnung vor Erkennung/Netz |
| Mehrdeutige Adapterkonfiguration | fail-closed `InvalidOperationException` beziehungsweise kontrolliertes `AdapterFailed` |
| Verworfener Reimport nach validem Snapshot | Bestand unverändert (append-only-Stabilität) |
| Exakter Duplikat-Reimport | kein zweites Snapshot |

## Reale lokale End-to-End-Abnahme

Die Kopf-Ausführungskette wurde gegen die **echte Produktiv-DI-Komposition** (`WebApplicationFactory<Program>`)
mit isolierter echter SQLite-Datei, kontrollierter Zeit und Fixture-Gateway-Testdouble ausgeführt:
Auflösung des Services, ein einzelner headless Abruf, Pflichtvalidierung und append-only-Persistenz von
1290 Positionen samt Stichtag/Quelle — ohne UI und ohne Netz.

## Bewusste Grenzen

- Kein automatisierter Test nutzt das reale HSBC-Netz; die Live-Verifikation ist externer Restpunkt (pending-verification.md).
- Gateway-Serialisierung/Größenbegrenzung sind strukturell implementiert und review-geprüft, nicht behavioral getestet (Begründung review.md).

---

## Korrektur-Durchlauf 1 (2026-12-31, nach Abnahme Abweichungen 2/3/4)

| Prüfung | Ergebnis |
|---|---|
| `dotnet test Fondslupe.slnx` (Release, XPlat Code Coverage), **zwei aufeinanderfolgende Läufe im selben Arbeitsbaum** | **270/270 bestanden** je Lauf, 0 Fehler — der frühere Zweitlauf-Fehlschlag (Hygiene-Artefakte unter `TestResults/`) ist behoben |
| `npm run test:release` | **33/33 bestanden** |
| `dotnet format Fondslupe.slnx --verify-no-changes` | **sauber** |

### Neue Tests des Korrekturdurchlaufs (37 netto)

| Testdatei | Tests | Inhalt |
|---|---|---|
| `HsbcHoldingsAdapterTests` | +12 | Zehn-Fälle-Theorie `TypeCorruptedKeyCells_ProduceControlledInvalidFormatErrorWithoutPositions` (numerische ISIN = Prüfer-Mutation, numerischer Name/Währung/Land, leerer Name/Währung, Text-Stichtag, Text-Gewicht, Luhn-falsche ISIN, lowercase-ISIN — jeweils Ein-Zell-Mutation der Golden-Fixture, erwartet `invalid-format` bei exakt einem Abruf), `TypeCorruptedIsinCell_DoesNotSilentlyDropTheIsin` (exakte Prüfer-Probe), Positivanker `GoldenFixture_StillImportsWithEmptyIsinAndCountryRowsIntact` |
| `AdapterArchitectureTests`/`AdapterEgressScan` | +25 | Rekursiver Scan mit erweiterter Fragmentliste; 22 Schmuggelvarianten-Theorie (vollqualifizierte/using-Clients, WebClient, Tcp/UdpClient, roher Socket, WebRequest, DNS, Namespace-Importe, curl/wget-Prozess, whitespace-obfuskiertes `Process . Start`, `Type.GetType`/`Assembly.Load`/`Activator`/Reflection, Zweit-Gateway-Instanz) müssen erkannt werden; Positivanker legitimer Adapterform; Nicht-Vakuum-Anker auf realer Adapterquelle; rekursiver Ein-Gateway-Beweis |
| `RepositoryHygieneTests` | +1 | `TrackedFileEnumeration_CoversCommittedStateAndSkipsIgnoredArtifacts` — Enumerationsnachweis committed/committbar, `TestResults/`-Ausschluss |

### Fehler-Injektionen des Korrekturdurchlaufs (fixture-basiert, netzunabhängig)

| Injektion | Ergebnis |
|---|---|
| Numerisch typisierte erste ISIN-Zelle (Prüfer-Mutation) | `invalid-format`, kein Import, exakt ein Abruf — vorher stiller Datenverlust (`Isin = null`) |
| Textuelle Positions-ISIN mit falscher Luhn-Prüfziffer | `invalid-format` — vorher ungeprüft importiert |
| Lowercase-Positions-ISIN | `invalid-format` (keine stille Konvertierung) |
| Numerisch typisierte Name-/Währungs-/Länderzelle | `invalid-format` |
| Entleerte Name-/Währungszelle | `invalid-format` |
| Text typisierter Stichtag | `invalid-format` — entleerter Stichtag bleibt `missing-reference-date` |
| Text typisiertes Gewicht | `invalid-format` |
| Legitime Leere (105 ISIN-/100 Land-leere Zeilen der Golden-Fixture) | weiterhin importiert, Leere bleibt erhalten — kein Überrejecting |

---

## Korrektur-Durchlauf 2 (2026-12-31, nach Abnahme-Durchlauf-2 Abweichungen 1/2 + autorisierter Fixture-Zusatz)

| Prüfung | Ergebnis |
|---|---|
| `dotnet test` (vollständig, Debug) | **288/288 bestanden**, 0 Fehler |
| `npm run test:release` | bestanden (fail 0) |
| `dotnet format --verify-no-changes` | **sauber** |

### Neue Tests des zweiten Korrekturdurchlaufs (18 netto)

| Testdatei | Tests | Inhalt |
|---|---|---|
| `HsbcHoldingsAdapterTests` | +10 | Sechs-Fälle-Theorie `ErrorAndBooleanCells_ProduceControlledInvalidFormatErrorWithoutPositions` (echte `#N/A`-Fehlerzellen in optionaler ISIN-/Länderzelle, Name, Gewicht und Stichtag plus boolesche ISIN-Zelle — jeweils verifizierte Ein-Zell-Mutation), Drei-Fälle-Theorie `FormulaCells_ProduceControlledInvalidFormatErrorWithoutPositions` (unberechnete xlwt-Formel = exakte Prüfer-Probe, Formel mit korrektem Text-Cache, Formel mit korrektem Zahl-Cache), Nicht-Vakuum-Beweis `CachedValueFormula_IsRejectedDespiteCellwiseIdenticalValues` (zellweise identische Werte — nur der Recordscan kann verwerfen) |
| `AdapterMetadataScanTests` | +8 | Produktiv-Adapterscan sauber + Nicht-Vakuum-Anker auf `HsbcHoldingsAdapter`; assemblyweite Backstops (kein P/Invoke in `Fondslupe.Web.dll`, exakt eine `IIssuerEgressGateway`-Implementierung); vier Detektionsnachweise gegen die **kompilierte** exakte Prüfer-Probe (cross-file globaler Alias + HTTP-Direktinstanziierung, komponierter Prozessstart, WinHTTP-P/Invoke, Reflection-Kette `Type.GetType`+`Activator.CreateInstance`); Negativkontrolle legitime Adapterform |

### Fehler-Injektionen des zweiten Korrekturdurchlaufs

| Injektion | Ergebnis |
|---|---|
| `#N/A`-Fehlerzelle (BIFF BOOLERR, Fehlercode 42) in optionaler ISIN-Zelle — Prüfer-Probe | `invalid-format`, kein Import — vorher erfolgreicher Import mit `Isin = null` |
| `#N/A`-Fehlerzelle in optionaler Länderzelle | `invalid-format` — vorher `Country = null` importiert |
| `#N/A` in Name/Gewicht/Stichtag, boolesche ISIN-Zelle | `invalid-format` |
| Unberechnete Formel in ISIN-Zelle (xlwt) — Prüfer-Probe | `invalid-format` — vorher erfolgreicher Import mit `Isin = null` |
| Formel mit **korrektem** gecachtem Text `US0378331005` in ISIN-Zelle | `invalid-format` — zellweise 0 Differenzen zum Original, nur über FORMULA-Recordscan erkennbar |
| Formel mit korrektem gecachtem Gewicht `5.95402` | `invalid-format` |
| Positivanker: Golden-Fixture (bereinigt) | weiterhin 1290 Positionen, 105 leere ISIN-/100 leere Länderzellen bleiben legitimes `null` — verifiziert echte Leerzellen (xlrd ctype 0 = `XL_CELL_EMPTY`, keine Records), keine Fehler-/Formelzellen; die Originaldatei enthält nachweislich **0 FORMULA- und 0 BOOLERR-Records** |

### Scan-Detektionsnachweise (Metadatenebene, kompilierte Proben)

| Probe (kompiliert, niemals ausgeführt) | Erkennung |
|---|---|
| HTTP-Client hinter cross-file globalem Alias (`global using` in separater Datei) | erkannt als `System.Net`-Referenz — der Alias existiert in den Metadaten nicht mehr |
| Komponierter Prozessstart (`new Process` + `ProcessStartInfo` + zeichenweise zusammengesetztes Kommando) | erkannt als `System.Diagnostics.Process`-Referenz |
| WinHTTP-P/Invoke (`DllImport`) | erkannt am Methodenattribut `IsPInvokeImpl` |
| Reflection-Kette `Type.GetType` + `Activator.CreateInstance` | beide Methodenreferenzen erkannt |
| Legitime Adapterform (nur Gateway-Interface) | sauber — kein Überrejecting |

---

## Korrektur-Durchlauf 3 (2026-12-31, finale Abnahme Abweichungen 1/2/3 + Architekturprüfung)

| Prüfung | Ergebnis |
|---|---|---|
| `dotnet test` (vollständig, Debug) | **304/304 bestanden**, 0 Fehler, 0 übersprungen |
| `npm run test:release` | **33/33 bestanden** |
| `dotnet format --verify-no-changes` | **sauber**, Exit 0 |
| `git diff --check` | **sauber**, Exit 0 |
| `dotnet list package --vulnerable --include-transitive` | keine anfälligen Pakete gemeldet |

### Neue Tests des dritten Korrekturdurchlaufs (16 netto)

| Testdatei | Tests | Inhalt |
|---|---|---|
| `HsbcHoldingsAdapterTests` | +9 | Exakte OLE-Duplikatprobe verwirft fail-closed; Nicht-Stream-Workbook-Objekt verwirft fail-closed; Verzeichnis ohne führende Root verwirft fail-closed; nicht null-terminierter Workbook-Verzeichnisname verwirft fail-closed; zyklische Mini-FAT verwirft fail-closed; exakte 4608-Byte-DIFAT-Self-loop-Amplifikationsprobe mit harter Laufzeit- (`<2s`) und Allokationsgrenze (`<16MiB`); über deklarierte Länge fortgesetzte beziehungsweise vorzeitig endende Workbook-Ketten verwerfen fail-closed; eine OLE-Signatur am Anfang des extrahierten Workbook-Streams verhindert den Wiedereintritt in die Compound-Autoerkennung |
| `AdapterArchitectureTests` | +1 | Direkter Parsergrenzen-Regressionstest: der Adapter muss `ExtractValidatedWorkbookStream(body)` in `new MemoryStream(workbookBytes, ...)` und `CreateBinaryReader` verwenden und darf weder `CreateReader(stream)` noch `new MemoryStream(body, ...)` enthalten — verhindert die sonst behaviorally unsichtbare Rueckkehr des toleranten OLE-Zweitparsers |
| `AdapterMetadataScanTests` | +6 | Assemblyweite Erkennung eines HTTP-Hilfstyps außerhalb des Adapter-Namespace, `NativeLibrary` ohne `DllImport`, `HttpClient` als generischem Argument (assemblyweit und direkt), nicht enumerate-abhängiger `Ping`-Netzfähigkeit sowie `HttpClient` in einem `typeof()`-Attributargument |

### Unabhängige Probe-Verifikation des dritten Korrekturdurchlaufs

| Nachweis | Ergebnis |
|---|---|
| Generator-Reproduzierbarkeit | `generate-ole-structure-probes.py` erzeugt die committed OLE-Duplikatprobe byteidentisch erneut |
| OLE-Duplikatprobe | SHA-256 `7a7db8c8d72d206c556772a699fce0710672f132f308c04f983c20edf67c3d57`; einziger baumsichtbarer Workbook-Stream 212992 Bytes, xlrd 1297×8, Apple-Zeile unverändert, genau ein FORMULA-Record bei Stream-Offset 57337 (Container-Rohoffset 57849); zweiter verwaister Workbook-Verzeichniseintrag zeigt auf neutralen 4096-Byte-Stream |
| DIFAT-Amplifikationsprobe | kontrolliertes `invalid-format` mit früher physikalischer Diagnose; gefilterter OLE-Regressionslauf etwa 40 ms statt Milliarden FAT-Einträgen |
| Produktiv-Metadatenscan | Produktiv-Assembly scannt sauber; legitime passive `IPAddress`/`AddressFamily`-Wertnutzung bleibt bestehen, während HTTP-/Ping-/NativeLibrary-/Generika-/Attributproben erkannt werden |

---

## Korrektur-Durchlauf 4 (2026-12-31, finale Befunde BIFF-Offsets / OLE-64-bit / Reflection-Bypass)

| Prüfung | Ergebnis |
|---|---|
| `dotnet test` (vollständig, Debug) | **319/319 bestanden**, 0 Fehler, 0 übersprungen |
| `npm run test:release` | **33/33 bestanden** |
| `dotnet format --verify-no-changes` | **sauber**, Exit 0 |
| Generator-Reproduktion OLE-Proben | byteidentisch; SHA-256 unverändert beziehungsweise exakt erwartet |

### Neue Tests des vierten Korrekturdurchlaufs (15 netto gegenüber Durchlauf 3)

| Testdatei | Tests | Inhalt |
|---|---|---|
| `HsbcHoldingsAdapterTests` | +13 | Exakte BIFF-Offset-Prüferprobe mit Hashanker; hidden/very-hidden Worksheets; chart/macro/module Substreams; invalid BOUNDSHEET type; nested BOF; gezielt begehbare Overlap-Insel; Gap-Kontrolle ohne Formelopcodes; Nicht-BIFF8-Version; FILEPASS; exakte OLE-high-DWORD-Probe |
| `AdapterMetadataScanTests` | +2 | Exakte kompilierte Reflection-/Expression-Indirektionsprobe ohne `System.Net`-Referenz; Unsafe/Marshal/MemoryMarshal/GCHandle-Indirektion ebenfalls ohne `System.Net`-Referenz |

### Fehler-Injektionen und erwartete Diagnosen

| Injektion | Ergebnis |
|---|---|
| Vier Bytes `00 00 e8 03` nach Globals-EOF plus um vier erhöhtem absolutem BOUNDSHEET-Ziel (exakte Prüfer-Probe) | `invalid-format` mit **Formeldiagnose**, nicht nur Gap-Diagnose; genau ein Gateway-Abruf |
| Dieselbe Probe mit neutralisiertem FORMULA- und STRING-Opcode | weiterhin `invalid-format`, jetzt wegen nicht-null unreachbarer Bytes — Coverage-Regel ist nicht vakuum |
| FORMULA in hidden/very-hidden Worksheet | verworfen; Sichtbarkeit ist kein Scanfilter |
| FORMULA in konsistent mutiertem chart/macro/module Substream | verworfen; Nicht-Worksheet-Substreams bleiben Scanoberfläche |
| BOUNDSHEET.dt außerhalb `0/1/2/6` | kontrolliertes `invalid-format` vor Targetinterpretation |
| nested BOF innerhalb eines Sheet-Substreams | kontrolliertes `invalid-format` statt Framing-Neustart |
| kleine begehbare BOF/EOF-Insel innerhalb der Globals-SST-Payload als BOUNDSHEET-Ziel | Overlap-Diagnose nach erfolgreichem Targetwalk — kein vakuum durch Truncation |
| BOF-Version `0x0500` | fail-closed als Nicht-BIFF8; kein Erraten von BIFF5-Framing |
| FILEPASS-Opcode | fail-closed als encrypted/obfuscated |
| High-DWORD=1 im 64-bit-Streamgrößenfeld eines v3-CFB | fail-closed mit spezifischer high-32-bit-Diagnose, keine UInt32-Truncation |

### Probe- und Scanverifikation des vierten Korrekturdurchlaufs

| Nachweis | Ergebnis |
|---|---|
| BIFF-Offsetprobe | committed als `hsbc-biff-offset-formula-bypass-probe.xls`; SHA-256 `b0cc37089f510ecc2e54e12353cb7f3afc942e165f0bc4aceade07358f74c756`; Größe 216576 Bytes; eingefügte Bytes und FORMULA-Rohposition im Test verankert |
| Generator-Reproduzierbarkeit | `generate-ole-structure-probes.py` erzeugt die BIFF-Offsetprobe und die frühere OLE-Duplikatprobe byteidentisch erneut; der Generator enthält den erwarteten SHA-256 als Fixpunkt |
| OLE-high-DWORD-Probe | deterministische In-memory-Mutation der Golden-Fixture; SHA-256 exakt `d00a29b083ac1a271880e7418b11198188fb6e9d8dd7dfdb20c812e3be7e44b7` |
| Produktiv-Metadatenscan | weiterhin sauber — kein Überrejecting legitimer `GetType().Name`/passiver Assembly-Verwendungen |
| Reflection-/Expression-Probe | erkannt über `Type.GetField`, `FieldInfo.GetValue`, `Type.GetMethod`, `Type.GetProperty`, `PropertyInfo.GetValue`, `MethodBase/MethodInfo.Invoke`, Expression-Tree und Compile; zugleich nachweislich ohne `System.Net`-Finding |
| Unsafe-/Marshal-Probe | `Unsafe`, `Marshal`, `MemoryMarshal` und `GCHandle` erkannt, ohne jede Netzwerktypreferenz |
| Golden-Import-Positivanker | weiterhin erfolgreich über denselben Adapterpfad; die strict-subset-Framingregeln überrejecten den realen Export nicht |

---

## Korrektur-Durchlauf 5 (owner-entschiedener Default-deny-Metadatenscan)

| Prüfung | Ergebnis |
|---|---|
| `dotnet test Fondslupe.slnx --nologo --no-restore` (Debug) | **325/325 bestanden**, 0 Fehler, 0 übersprungen |
| `dotnet test Fondslupe.slnx --configuration Release --nologo --no-restore` | **325/325 bestanden**, 0 Fehler, 0 übersprungen |
| `dotnet test Fondslupe.slnx --configuration Release --no-build --collect:"XPlat Code Coverage" --results-directory TestResults` (exakter CI-Coverage-Modus) | **325/325 bestanden**, 0 Fehler, 0 übersprungen; Scan nutzt das uninstrumentierte `Fondslupe.Web.adapterscan`-Compilerartefakt, keine Coverlet-Positivausnahme |
| `npm run test:release` | **33/33 bestanden** |
| `dotnet format Fondslupe.slnx --verify-no-changes --no-restore` | **sauber**, Exit 0 |
| `git diff --check` | **sauber**, Exit 0 |

### Neue Tests des fünften Korrekturdurchlaufs (+6)

| Test | Nachweis |
|---|---|
| `Scan_DetectsXmlUrlResolverFrameworkFacadeWithoutSystemNetMetadata` | kompilierte Endprüfungsprobe `new XmlUrlResolver().GetEntity(...)` wird als `non-positive-list external reference` erkannt; zugleich ist explizit kein `System.Net`-Finding vorhanden — kein vakuum durch die alte Netzwerkregel |
| `Scan_FollowsTransitiveOwnHelperOutsideAdapterNamespace` | die gleiche Fassade wird erkannt, wenn sie nur in einem eigenen Hilfetyp außerhalb des Adapter-Namespace referenziert ist |
| `AdapterScan_RootsIndirectSpiImplementationsAndScansTheirTransitiveHull` | eine konkrete Probe implementiert die Adapter-SPI nur über eine abgeleitete Schnittstelle; sie bleibt dennoch Scanwurzel und ihre Cross-Namespace-Hülle wird geprüft |
| `Scan_DetectsNonInventoryMemberOnMemberControlledPositiveType` | `Uri.IsFile` ist auf dem an sich freigegebenen passiven `Uri`-Typ ein member-level-Befund |
| `PositiveInventory_IsExactForLegitimateAdapterHull` | bidirektionale Exaktheit in beiden Buildkonfigurationen: keine ungenutzten kuratierten Typen außer den drei explizit inventarisierten Debug-only-Compilerannotationen und keine beobachteten externen Typen ohne Kuratierung |
| `PositiveInventory_MemberControlledTypesMatchTheirMemberInventory` | keine member-kontrollierte Type ohne Memberinventar und kein verwaistes Memberinventar |

### Positivlisten-Inventur

- **86** exakt inventarisierte externe Typoberflächen, jede mit Kurzbegründung.
- **14** davon member-kontrolliert (unter anderem `System.Type`, `System.Reflection.MemberInfo`, `System.Uri`, `MemoryStream`, `BinaryPrimitives`, `Encoding`, `CultureInfo`, `SHA256`, `RuntimeHelpers`, `ExcelReaderFactory`).
- Bewusst nicht enthalten: `System.Xml*`, `System.Net*`, Dateipfad-/Prozess-/Umgebungs-/Konfigurations-, Serialisierungs- und dynamische Ladeoberflächen.
- Der Produktivadapter-Hull und die legitime Gateway-only-Negativkontrolle scannen ohne false positive; alle bisherigen Schmuggelproben schlagen weiterhin fehl.

---

## Korrektur-Durchlauf 6 (Scan-Implementierungsmängel Positivliste, Verifikation Durchlauf 5)

| Prüfung | Ergebnis |
|---|---|
| `dotnet test Fondslupe.slnx --nologo` (Debug) | **336/336 bestanden**, 0 Fehler, 0 übersprungen |
| `dotnet test Fondslupe.slnx --configuration Release --nologo` | **336/336 bestanden**, 0 Fehler, 0 übersprungen |
| `dotnet test Fondslupe.slnx --configuration Release --collect:"XPlat Code Coverage"` (exakter CI-Coverage-Modus) | **336/336 bestanden**, 0 Fehler, 0 übersprungen; Coverage-Artefakt erzeugt |
| `npm run test:release` | **33/33 bestanden** (fail 0) |
| `dotnet format Fondslupe.slnx --verify-no-changes` | **sauber**, Exit 0 |
| `git diff --check` | **sauber**, Exit 0 |
| Rot-Nachweis: `ResolveOwnType` temporär auf Vorkorrekturverhalten zurückgesetzt | `AdapterScan_DetectsXmlEgressBehindGenericBaseClassInstantiation` und `AdapterScan_RecognizesEveryConcreteRootShapeButNeverAbstractOrOpenGenericTypes` **scheitern rot** (2/2 FAIL) — Regressionstests nicht vakuum; nach Wiederherstellung 33/33 Scan-Tests grün |

### Neue Tests des sechsten Korrekturdurchlaufs (+11)

| Test | Nachweis |
|---|---|
| `AdapterScan_RecognizesEveryConcreteRootShapeButNeverAbstractOrOpenGenericTypes` | strukturell unabhängige Wurzelprobe über die neue schmale `FindAdapterRoots`-Fläche: kompilierte Fixtures aller Ableitungsformen (direkte SPI, nicht-generische abstrakte Basis, generische Basisklasseninstanziierung, generisch instanziierte abgeleitete Schnittstelle) müssen Wurzeln sein; abstrakte Basen und offene generische Definitionen dürfen keine sein |
| `AdapterScan_DetectsXmlEgressBehindGenericBaseClassInstantiation` | die exakte Prüferprobe (generische Basisklassenableitung + `XmlUrlResolver`) wird im echten `FindAdapterViolations`-Einstieg erkannt |
| `AdapterScan_ScansEveryRootShapePayload` (Vier-Fälle-Theorie) | jede kompilierte Nutzlastform wird über ihre eigene Wurzelerkennung gescannt |
| `Scan_DoesNotExtendSanctionToHandwrittenNestedTypes` | handgeschriebener Nested Type mit eigenem `HttpClient` innerhalb eines sanktionierten Typs wird erkannt; Negativkontrolle: compilererzeugte Async-State-Machine des sanktionierten Rumpfs bleibt sanktioniert |
| `Scan_DetectsSha256HashDataStreamOverload` | `SHA256.HashData(System.IO.Stream)` ist ein `non-positive-list member`-Befund — Signatur- statt Namenskontrolle |
| `Scan_DetectsTaskContinueWithFireAndForget` | `Task<T>.ContinueWith` ist kein freigegebenes Mitglied mehr |
| `Scan_DetectsEncodingRegisterProviderProcessGlobalHook` | `Encoding.RegisterProvider` ist keine Adapteroberfläche (zusätzlich typweise nicht mehr positiv inventarisiert) |
| `Scan_DetectsCastToIDisposableGatewayDisposal` | die exakte Prüferprobe `gateway is IDisposable` + `Dispose()` scheitert am Cast-Verbot |

### Kompilierte Probe-Fixtures (niemals ausgeführt)

| Fixture | Form |
|---|---|
| `DirectSpiXmlEgressShapeProbe` | direkte SPI-Implementierung mit `XmlUrlResolver`-Nutzlast |
| `NonGenericBaseShapeProbe`/`NonGenericDerivedXmlEgressShapeProbe` | nicht-generische abstrakte Basis (Negativform) + konkrete Ableitung mit Nutzlast |
| `GenericBaseShapeProbe<T>`/`GenericBaseXmlEgressShapeProbe` | generische abstrakte Basis (Negativform) + konkrete Ableitung über `GenericBaseShapeProbe<object>` — die exakte Prüfer-Evasion |
| `IGenericSpiShapeProbe<T>`/`GenericInterfaceXmlEgressShapeProbe` | generisch instanziierte abgeleitete Schnittstelle mit Nutzlast |
| `OpenGenericShapeProbe<T>` | offene generische SPI-Implementierung — darf nie Wurzel sein |
| `NestedSanctionGatewayProbe`/`HandwrittenNestedHttpProbe` | Sanktionsparent mit handgeschriebenem Nested-Type-`HttpClient` plus legitimer Async-Negativkontrolle |
| `Sha256StreamOverloadProbe`, `TaskContinuationProbe`, `EncodingRegisterProviderProbe`, `GatewayDisposableCastProbe` | die vier konditionalen Fassaden der Member-Kontrollbefunde |

### Produktivänderung

`Encoding.RegisterProvider(CodePagesEncodingProvider.Instance)` wanderte aus dem statischen
Konstruktor des `HsbcHoldingsAdapter` in die Composition Root (`Program.cs`); der Testharness
registriert den Provider per `ModuleInitializer` (`EncodingProviderRegistration.cs`). Der Adapter
hält damit keinen prozessglobalen Mutationshook mehr — scanerzwungen, nicht nur konventionell.

### Inventar-Delta

- Typoberflächen: 86 → **84** (`System.Text.CodePagesEncodingProvider` und `System.Text.EncodingProvider` nach der RegisterProvider-Verlagerung ungenutzt und exactness-erzwungen entfernt).
- Member-kontrollierte Typen: weiterhin **14** (``Task`1`` neu member-kontrolliert, `CodePagesEncodingProvider` entfallen) — erstmals **signaturgenau** statt namensbasiert.


---

## Korrektur-Durchlauf 7 (strukturelle Scanumgehungs-Korrekturen, Verifikation Durchlauf 6)

| Prüfung | Ergebnis |
|---|---|
| `dotnet test Fondslupe.slnx --nologo --no-restore` (Debug) | **349/349 bestanden**, 0 Fehler, 0 übersprungen |
| `dotnet test Fondslupe.slnx --configuration Release --nologo --no-restore` | **349/349 bestanden**, 0 Fehler, 0 übersprungen |
| `dotnet test Fondslupe.slnx --configuration Release --collect:"XPlat Code Coverage"` (exakter CI-Coverage-Modus) | **349/349 bestanden**, 0 Fehler, 0 übersprungen; Coverage-Artefakt erzeugt |
| `npm run test:release` | **33/33 bestanden** (fail 0) |
| `dotnet format Fondslupe.slnx --verify-no-changes --no-restore` | **sauber**, Exit 0 |
| `git diff --check` | **sauber**, Exit 0 |

### Neue oder erweiterte Tests des siebten Korrekturdurchlaufs (+13 netto)

| Test | Nachweis |
|---|---|
| `ProductionGateway_ContainsNoNestedCompilerLoweringTypes` | strukturelle Invariante: Das Produktiv-Gateway enthält keine Nested Types mehr; async/await- oder Lambda-Wiedereinführung im Netzwerkpfad wird sofort rot |
| `Scan_DetectsHandwrittenNestedHttpClientBehindForgedCompilerGeneratedAttribute` | die exakte Verifizierungsform — handgeschriebener Nested Type plus manuell gesetztem `[CompilerGenerated]` plus eigenem `HttpClient` — wird trotz Attribut erkannt |
| `AssemblyWideScan_DetectsNestedGatewayHttpClientBehindForgedCompilerGeneratedAttribute` | dieselbe Injektion am exakten Produktiv-Metadatennamen `Fondslupe.Web.Adapters.HttpIssuerEgressGateway` scheitert im assemblyweiten Scan |
| `AdapterFacingGatewayProxy_CannotBeDisposedThroughAnyCastFormAndInnerGatewaySurvives` | direkte, pattern-basierte und generisch laundernde Casts auf `IDisposable`/`IAsyncDisposable` scheitern zur Laufzeit; das innere Gateway bleibt funktionsfähig und undisposed |
| `IssuerEgressGatewayContract_NeverInheritsDisposalOwnership` | Invariante gegen künftiges Erben von `IDisposable`/`IAsyncDisposable` am SPI-Vertrag oder am Proxy |
| `Scan_MemberSignatureEvidenceIncludesGenericArityAndReturnType` | Memberkontrolle führt generische Arität und Rückgabetyp im vollständigen CLR-Signaturschlüssel |
| `AdapterScan_ScansEveryRootShapePayload` (4 → 12 Fälle) | committed externe und tiefe Vererbungsketten: externe generische SPI-Basis, mehrstufige generische Basisklassen, vier generische Zwischenebenen, generische Interface-Ketten, Mischformen, geschachtelte generische Basen und nicht-generische Zwischenformen werden jeweils als Wurzel erkannt und ihre XmlUrlResolver-Nutzlast gescannt |

### Kompilierte Probe-Fixtures und Produktivänderungen

| Artefakt | Zweck |
|---|---|
| `tests/Fondslupe.ExternalSpiBaseFixture/` | separate Assembly mit externer generischer SPI-Basis; beweist assemblyübergreifende Wurzelerkennung ohne die Hülle extern auszudehnen |
| `AssemblyWideNestedGatewayForgeryProbe.cs` | kompilierter Stand-in am exakten Produktiv-Gateway-Namen mit gefälschtem CompilerGenerated-Nested-Type und eigenem `HttpClient` |
| `NestedSanctionGatewayProbe` | umgeformt auf die exakte Attributfälschung des Verifizierers; die frühere Async-Negativkontrolle entfällt, weil das Produktiv-Gateway keine Compiler-Lowering-Nested-Types mehr haben darf |
| `GenericMemberSignatureProbe` | nicht inventarisiertes generisches Mitglied zur Signaturbeweis-Regression |
| `IssuerEgressGatewayProxy.cs` | Produktivboundary: nicht-disposable einzige Gateway-Form, die Adapter erhalten |
| `Program.cs` | DI trennt container-owned `HttpIssuerEgressGateway` von dem an Adapter ausgegebenen Proxy |
| `HttpIssuerEgressGateway.cs` | bewusst synchroner, nested-type-freier Netzwerkpfad (`HttpClient.Send`, bounded synchrone Kopie) bei unverändertem Task-Vertrag |

### Inventarstatus

- Typoberflächen: unverändert **84**.
- Member-kontrollierte Typen: unverändert **14**, jetzt mit vollständigem CLR-Signaturschlüssel
  (``name`arity(Parameter) -> Rückgabetyp``) statt nur Name/Parameterliste.
- Keine zusätzliche Adapterfreigabe für Netzwerk-, XML-, Reflection-, Prozess-, Dateipfad- oder
  dynamische Ladeoberflächen.

## Abschluss-Durchlauf (fail-closed Scan-Auflösung, Owner-Entscheidung 2026-01)

### Neue Tests des Abschlussdurchlaufs (+2, gesamt 351)

| Test | Nachweis |
|---|---|
| `Scan_ResolvesExternalInheritanceFromScannedAssemblyDirectory` | eine vollständig kopierte Scan-Umgebung (isoliertes Verzeichnis ohne jede Harness-Nähe) scannt identisch: die externe SPI-Basis wird allein über das Verzeichnis der gescannten Assembly aufgelöst und `ExternalBaseRootProbe` bleibt eine erkannte Wurzel — arbeitsverzeichnisunabhängig |
| `Scan_FailsClosedWithClearErrorWhenInheritanceDependencyIsUnresolvable` | dieselbe Kopie ohne `Fondslupe.ExternalSpiBaseFixture.dll` — exakt die Endrunden-Harness-Situation — erzeugt eine `AdapterScanResolutionException` mit klarer fail-closed-Meldung inklusive Referenz/Scope statt einer still übersprungenen Vererbungskante |

### Verifikationslaeufe

| Lauf | Ergebnis |
|---|---|
| `dotnet test` Debug | 351/351 |
| `dotnet test` Release | 351/351 |
| `dotnet test` Release `--collect:"XPlat Code Coverage"` | 351/351 |
| `npm run test:release` | 33/33 |

### Inventarstatus

Unveraendert: die fail-closed-Korrektur aendert Aufloesungs- und Fehlerverhalten des Scans, nicht die
Positivliste; die synchrone Gateway-Entscheidung (Option b, Decision Record im Produktcode) laesst die
Nested-Type-Invariante unangetastet — `ProductionGateway_ContainsNoNestedCompilerLoweringTypes` bleibt
die rote Linie.
