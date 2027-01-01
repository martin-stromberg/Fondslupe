# Eigenes Endreview — Schritt 6: Adapter-SPI und HSBC-Verifikationsadapter

## Prüfung gegen die verbindliche AK-Prüfliste

| AK | Ergebnis | Nachweis |
|---|---|---|
| 6.1 Emittentenerkennung/Adapterauswahl, unbekannte ohne Schätzung `unsupported` | erfüllt | `IssuerAdapterResolverTests` (Treffer, Null bei keinem Treffer, fail-closed bei Mehrdeutigkeit); `IssuerAdapterRetrievalServiceTests.UnknownIssuer_IsMarkedUnsupportedWithoutAnyGatewayCall` persistiert `unsupported` bei null Gateway-Aufrufen. Die Erkennung ist bewusst explizit (Verifikations-ISIN), weil eine ISIN den Emittenten nicht kodiert — Raten ist strukturell ausgeschlossen. |
| 6.2 Vollständige Normalisierung des Fixtures, nicht gelieferte Felder bleiben leer | erfüllt | `GoldenFixture_NormalizesCompletelyIntoUnifiedPositionModel`: 1290 Positionen, Stichtag 2026-12-09 aus der Quelle, Apple/Microsoft exakt, Gewichtssumme 99,99988, Ticker/Sektor/AssetClass durchgehend `null`, 105 leere ISIN und 100 leere Länder bleiben leer. |
| 6.3 Beschädigte/leere/veränderte/veraltete Fixtures → kontrollierte Fehler | erfüllt | Mutationstests: zerstörte OLE-Magie (`invalid-format`), halbierte Datei (kontrollierter `AdapterException` ohne Teildaten), JSON-Bytes (`invalid-format`), umbenannte Spalte (`changed-columns`), leere Tabelle (`empty-table`), fehlender Stichtag (`missing-reference-date`); alter Stichtag → `reference-date-too-old` durch Pflichtvalidierung (`StaleFixtureAtCaptureDate_IsRejectedByMandatoryValidation`). |
| 6.4 Nur notwendige Abrufe, keine Scans, keine Parallelmassen | erfüllt | Zählendes Gateway-Testdouble: Erfolg, HTTP-Fehler, Timeout und Parsefehler je exakt ein GET; unbekannte/ungültige ISIN null GETs; keine Retries. Der Gateway serialisiert prozessweit (Semaphore) und erlaubt keine Redirects — strukturell gegen Massenparallelität. |
| 6.5 Quelle/URL/Stichtag nachvollziehbar plus Selbstbeschreibung | erfüllt | Golden-Test prüft SourceKey, SourceURL (aus Provenienz-JSON gelesen, nicht hardcodiert), Stichtag, Rohformat/Bytes/SHA-256; `SelfDescription_IsCompleteAndDocumented` und `DescribeAdapters_ExposesSelfDescriptions` prüfen alle Selbstbeschreibungsfelder. |
| 6.6 Kopflose Einbindung über einzige Gateway-Stelle mit Protokoll, lokal mit Testdouble | erfüllt | `AdapterHostWireabilityTests` über die echte Produktiv-DI (`WebApplicationFactory<Program>`): Auflösung, headless Ausführung ohne UI, Import von 1290 Positionen in SQLite; Protokollnachweis zusätzlich in `SuccessfulRetrieval_ImportsValidatedSnapshotWithProvenanceAndProtocol` (Start- und Abschluss-Logeinträge). Reale Ausführung ist Schritt 7/externer Restpunkt und wird nicht behauptet. |
| 6.7 Statischer/scanbasierter Architekturtest | erfüllt | `AdapterArchitectureTests` scannt alle Adapterquellen auf Netzclient-/Socket-/Prozessmuster (Ausnahme nur die eine Gateway-Datei) und beweist, dass genau eine Gateway-Implementierungsdatei existiert; der repo-weite `NetworkUsageGuardTests` bleibt für alles andere scharf und läuft grün. |
| 6.8 Dokumentierte Referenzbewertung | erfüllt | `docs/help/adapter-spi-hsbc.md`: geprüfte Bewertung von `ucits-etf-issuer-holdings` — Konzepte, Abweichungen (HSBC-Lücke, Emittenten-Durchprobieren, Stale-Cache/Retry, Normalisierungserfindung), MIT-Lizenz, begründete Nichtübernahme; keine Abhängigkeit entstanden. |

## Integritätsrandfälle (explizit geprüft)

- **Teilpositionen bei Parsefehler:** Der Parser sammelt in einer lokalen Liste; jede Ausnahme verwirft den gesamten Bestand — es gibt keinen Pfad, auf dem eine Teilmenge den Adapter verlässt. Durch den halbierten-Datei-Test verifiziert.
- **Append-only-Stabilität:** `RejectedReimport_LeavesExistingValidSnapshotUnchanged` — nach validem Import führt ein später verworfener Import (Stichtag inzwischen zu alt) nicht zur Veränderung des gültigen Bestands.
- **Duplikatbehandlung:** `ExactDuplicateReimport_DoesNotAppendSecondSnapshot` — identische Quellinhalte erzeugen kein zweites Snapshot.
- **Fail-closed bei Konfigurationsfehler:** mehrdeutige Adapterkonfiguration erzeugt eine kontrollierte `AdapterFailed`-Antwort ohne Netzaufruf statt einer zufälligen Wahl.
- **Validierung vor Persistenz:** Der Adapter umgeht die Pflichtvalidierung nicht — er kennt sie nicht einmal; die Übergabe erfolgt ausschließlich als `SnapshotImport`.
- **ISIN-Prüfung vor allem:** syntaktisch ungültige Eingaben werden vor Erkennung und Netz abgelehnt.

## Datenwahrheit

- Stichtag ausschließlich aus der Quelldatei; Abrufzeitpunkt vom TimeProvider, niemals umgekehrt.
- Keine Feldinvention: Ticker/Sektor/AssetClass sind strukturell `null`, weil HSBC sie nicht liefert; ISO-Normalisierung der Ländernamen wurde bewusst unterlassen.
- Fixture-Herkunft vollständig dokumentiert (Provenienz-JSON mit SHA-256; der Golden-Test prüft den Hash der normalisierten Rohbytes gegen die Provenienz).

## Ehrlich offene Punkte / bewusste Grenzen

- Die prozessweite Serialisierung und Größenbegrenzung des `HttpIssuerEgressGateway` ist strukturell implementiert und per Code-Review geprüft, aber nicht behavioral getestet — ein solcher Test erforderte Netzwerk oder eine Aufweichung der Einzige-Netzstelle-Architektur. Die adapterseitige Einmalabruf-Eigenschaft (das eigentliche AK-6.4-Verhalten) ist behavioral bewiesen.
- Die Fixture-Stichtagsfrische ist zeitabhängig: Der Erfolgsimport nutzt kontrollierte Zeit 2026-12-12 innerhalb des 10-Tage-Fensters; zum Aufzeichnungsdatum 2026-12-31 ist die Ablehnung bewiesen. Die reale Live-Frische ist externer Restpunkt.
- `Supports` deckt nur die Verifikations-ISIN ab — dokumentierte, bewusste Begrenzung statt Schätzung.

## Ergebnis

**Endreview bestanden.** Alle acht AKs sind durch automatisierte, netzunabhängige Tests belegt; die bewussten Grenzen sind dokumentiert und werden nicht behauptet.

---

# Korrektur-Durchlauf 1 (Abnahme Abweichungen 2/3/4) — 2026-12-31

Die unabhängige Abnahme (`acceptance-schritt-6.md`) hat drei produktrelevante Abweichungen
festgestellt. Dieser Abschnitt dokumentiert die Korrekturen und die getroffenen Entscheidungen.
Die Orchestrierungsabweichung (Projektstatus/PR-Verweis) wurde separat vom Orchestrator behoben.

## Abweichung 2 der Abnahme (AK 6.3): Typ-Matrix für Schlüsselfelder

Systematische Entscheidungsmatrix je Schlüsselfeld. Beweisgrundlage für „fachlich legitim
leer" ist ausschließlich das verifizierte Original (1290 Zeilen): Was dort in echten Positionen
vorkommt, ist legitim; was dort nie vorkommt und die Positionsidentität oder Bewertungsbasis
zerstört, ist Korruption.

| Feld (Spalte) | Typ korrekt | (a) eindeutig beschädigt → kontrollierter Fehler `invalid-format` | (b) harmlos konvertierbar | (c) fachlich legitim leer → bleibt leer |
|---|---|---|---|---|
| Positions-ISIN (A) | Text, exakte ISO-6166-Form, gültige Luhn-Prüfziffer | numerischer/boolescher/Datums-Zelltyp; textuelle ISIN mit falscher Luhn-Prüfziffer; Kleinbuchstaben/Formabweichung | keine — Groß-/Kleinkonvertierung als stille Datentransformation verworfen (fail-closed) | ja: 105 Cash-/Abrechnungszeilen ohne ISIN im Original |
| SecurityName (C) | Text, nicht leer | numerischer/boolescher/Datums-Zelltyp; leere Zelle (0 von 1290 Originalzeilen — eine namenlose Position ist nicht identifizierbar und wäre Datenmüll) | keine | nein |
| Country (F) | Text | numerischer/boolescher/Datums-Zelltyp | keine | ja: 100 Zeilen ohne Land im Original |
| LocalCurrencyCode (G) | Text, nicht leer | numerischer/boolescher/Datums-Zelltyp; leere Zelle (0 von 1290 Originalzeilen — selbst reine Cash-Zeilen wie „Usd Distribution Payable" tragen eine Währung) | keine | nein |
| Weighting (H) | numerisch (Excel-Zahl) | Text/Boolesch/leer statt Zahl | keine — Text-zu-Zahl-Konvertierung als stille Interpretation verworfen | nein |
| Stichtag (Zeile 3, Spalte B) | Excel-Datumsserial (Zahl) oder Datumswert | Text/Boolesch statt numerischem Datum | Textdatum „2026-12-09" als Konvertierung erwogen und verworfen: HSBC liefert nachweislich numerisch, Abweichung ist Korruptionshinweis; kontrollierter Fehler schlägt Konvertierungsraten | nein — leere Zelle bleibt `missing-reference-date` (bestehender kontrollierter Fehler) |
| CUSIP (B), NumberOfShare (D), MarketValue (E) | — | nicht übernommene Quellspalten; sie gehen nicht in das Positionsmodell ein, ihre Typveränderung ist folgenlos | — | — |
| zusätzliche trailing Spalten | — | bewusst toleriert (Abwärtskompatibilität, die acht bekannten Spalten bleiben positions- und reihenfolgenstabil); dokumentierte Restgrenze, keine Schlüsselfeld-Entscheidung | — | — |

**Luhn-Entscheidung für Positions-ISINs:** Positions-ISINs werden strikt validiert
(`IsinValidator.IsValidAsDelivered`, `src/Fondslupe.Web/Holdings/IsinValidator.cs`):
Zwölf-Zeichen-Form in exakt gelieferter Schreibweise plus Luhn-Prüfziffer. Verletzung →
kontrollierter `invalid-format`-Fehler für die gesamte Datei. Begründung der Abwägung: Die
Prüfziffer wird bei der ISIN-Vergabe fest berechnet und **verfällt nicht** — ein abgelaufenes,
delistetes oder historisches Instrument behält seine einmal vergebene, gültige Prüfziffer.
Eine prüfzifferungültige ISIN ist daher niemals eine „gealterte echte" ISIN, sondern mit
praktischer Sicherheit beschädigte Daten (Übertragungs-/Erfassungsfehler). Die in der
Abwägung erwogene Alternative (markiert importieren) scheidet aus, weil das Positionsmodell
kein Markierungsfeld hat und eine Markierung im ISIN-Feld selbst erneut Datenwahrheit
verletzen würde; stiller Import falscher Kennungen ist die schlechteste aller Varianten.
Fail-closed ist damit die sicherste Variante: Sollte HSBC je real eine fehlerhafte ISIN
liefern, wird der kontrollierte Fehler sichtbar statt falsch zu persistieren — die
Adapterversion kann dann bewusst überprüft werden. Die Strengheit gilt auch für
Kleinbuchstaben: Eine Konvertierung wäre stille Datentransformation in einem Schlüsselfeld.

Umsetzung: `HsbcHoldingsAdapter.ParseDataRow`/`ReadOptionalTextCell` und der Stichtags-Switch
(`src/Fondslupe.Web/Adapters/HsbcHoldingsAdapter.cs`). Die Fehlerklasse ist `invalid-format`
(bestehende Klasse der Fehlerklassifikation für beschädigte/strukturell veränderte Dateien).

Regressionstests (nicht vakuum, da jeweils genau eine Zellmutation einer sonst importierbaren
Datei): zehn Theorie-Fälle in `TypeCorruptedKeyCells_ProduceControlledInvalidFormatErrorWithoutPositions`
plus `TypeCorruptedIsinCell_DoesNotSilentlyDropTheIsin` (exakt die Prüfer-Mutation) plus
Positivanker `GoldenFixture_StillImportsWithEmptyIsinAndCountryRowsIntact` gegen Überrejecting.
Die Mutationsfixtures sind jetzt reproducible aus dem committed Generator
`tests/Fondslupe.Tests/Holdings/Fixtures/generate-mutated-fixtures.py` ableitbar (eine Zelle
Differenz pro Datei, maschinell verifiziert); die drei Bestandsmutationen wurden mit demselben
Generator neu erzeugt und zellweise gegen die Vorversionen verglichen (identisch beziehungsweise
originalnäher: die Stichtagszelle trägt jetzt wie im Original den Datumstyp).

## Abweichung 3 der Abnahme (AK 6.7): Verbreiterung des Architekturscans

Der Scan (`tests/Fondslupe.Tests/Adapters/AdapterEgressScan.cs` +
`AdapterArchitectureTests.cs`) wurde verbreitert:

- **Rekursiv** über alle Adapterdateien/-unterverzeichnisse (`SearchOption.AllDirectories`),
  nicht mehr nur die oberste Ebene; der Gateway-Einzeldatei-Beweis ebenfalls rekursiv.
- **Vollständige Fragmentliste** der realistischen .NET-Netzwerk-APIs: `HttpClient`,
  `WebClient`, `TcpClient`, `UdpClient`, `Socket`, `NetworkStream`, `WebRequest`,
  `WebSocket`, `HttpListener`, `SmtpClient`, `IHttpClientFactory`, der Namespace
  `System.Net` selbst (als using-Direktive wie als vollqualifizierte Nutzung — Adapter haben
  keinen legitimen Grund, ihn zu berühren), DNS-Primitive (`Dns.GetHost*`, `Dns.Resolve`),
  dazu Prozess-Egress (`Process.Start`, `curl`, `wget`).
- **Whitespace-Normalform:** neben dem Rohtext wird eine whitespace-entleerte Normalform
  gescannt, sodass whitespace-obfuskierte, aber kompilierbare Formen wie `Process . Start`
  erkannt werden. C# ist case-sensitiv — Groß-/Kleinschreibung ist kein Umgehungsvektor für
  Typnamen; die Scanrichtung ist dennoch case-insensitiv (harmlose Verschärfung, Adapterquellen
  sind kontrolliert und false-positive-frei).
- **Pragmatische Umgehungsabdeckung:** Reflection und dynamische Codeerzeugung haben in einem
  Emittentenadapter nichts verloren und sind im selben Scan verboten: `System.Reflection`,
  `Assembly.Load`, `Reflection.Emit`/`AssemblyBuilder`, `System.Runtime.Loader`,
  `Activator.CreateInstance`, `Type.GetType`, `DynamicMethod`. Damit ist auch die realistische
  Ausführungskette für zur Laufzeit zusammengesetzte Typnamen abgeschnitten.
- **Zweit-Gateway-Umgehung:** Die Instanziierung einer zweiten `HttpIssuerEgressGateway`
  in Adapterquellen ist als eigenes Fragment verboten.
- Der repo-weite `NetworkUsageGuardTests` erhielt die fehlenden Primitive (`WebClient`,
  DNS, `FtpWebRequest`, `SmtpClient`, `Socket`, `HttpListener`, `NetworkStream`).

**Nicht-vakuöse Regressionstests:** 22 Schmuggelvarianten (using-/vollqualifizierte Clients,
rohe Sockets, DNS, Obfuskation, Reflection, Zweit-Gateway) müssen erkannt werden;
`Scan_AcceptsLegitimateAdapterShape` und `Scan_IsNonVacuousOnRealAdapterSources` sind die
Positiv-/Negativanker gegen False-Positives und Vakuum.

**Ehrliche Bedrohungsmodell-Grenze:** Kein statischer Textscan kann bösartigen eigenen Code
vollständig ausschließen — theoretisch verbleiben zur Laufzeit zeichenweise zusammengesetzte
Zeichenketten, verschlüsselte Payloads oder natives Shellcode-Loading über P/Invoke-Trampolines.
Das ist keine realistische Umgehung durch versehentliche oder fahrlässige Adapterimplementierung,
sondern erfordert vorsätzliche Sabotage im eigenen Review-/Merge-Pfad; die Verteidigung dagegen
ist der Vier-Augen-Reviewprozess plus dieser Scan als Verhinderer aller direkten und der
realistischen dynamischen Wege. Diese Grenze wird ausdrücklich benannt statt implizit
Beweiskraft zu behaupten.

## Abweichung 4 der Abnahme: Hygiene-Test auf committed Stand eingegrenzt

`RepositoryHygieneTests` enumeriert jetzt per `git ls-files --cached --others
--exclude-standard`: committed Dateien **plus** untracked-aber-committbare Dateien. Ignorierte
Artefakte (die Coverage-XML unter `TestResults/`) gehören nie zu dieser Menge — genau der
befundene Fehlschlag des wiederholten Coverage-Laufs. Nicht verwässert: Neue, noch nicht
committete Quelldateien werden weiterhin gescannt (strenger als reines `ls-files`), und ohne
git-Metadaten/-Executable greift der strikte Vollscan als Fallback. Regressionstest
`TrackedFileEnumeration_CoversCommittedStateAndSkipsIgnoredArtifacts` beweist nicht-vakuum
Abdeckung (Testdatei selbst enthalten, >100 Dateien) und den `TestResults/`-Ausschluss.
Verifikation des Prüfer-Szenarios: zwei aufeinanderfolgende Coverage-Vollläufe im selben
Arbeitsbaum jetzt beide 270/270 grün (vorher 233/233, dann 232/233-Fehlschlag).


---

# Korrektur-Durchlauf 2 (Abnahme-Durchlauf-2 Abweichungen 1/2 + autorisierter Fixture-Zusatz) — 2026-12-31

## Abweichung 1 (AK 6.3): Excel-Fehlerzellen und unberechnete Formeln — komplette Zelltyp-Matrix

Recherche-Ergebnis zur Repräsentation in ExcelDataReader 3.9.0 (BIFF/`.xls`, verifiziert am
Quelltext der referenzierten Version und an xlrd-Gegenproben): Fehlerzellen (`#N/A`, `#REF!`,
`#VALUE!` …) sind BIFF-`BOOLERR`-Records mit Error-Flag; `GetValue` liefert dafür `null`, erst
`GetCellError(i)` liefert den nichtleeren `CellError` — an der Werteebene von echter Leere
**nicht unterscheidbar**. Formelzellen löst ExcelDataReader grundsätzlich zum gecachten
Ergebnis auf: Eine Formel mit korrektem Cache ist von einer getippten Zelle **an keiner
Reader-API unterscheidbar**; eine unberechnete Formel (xlwt-Form: String-Typmarker ohne
brauchbaren Folge-`STRING`-Record) degradiert zu `null`/Leerstring — ebenfalls nicht von
legitimer Leere unterscheidbar. Konsequenz: Fehlerzellen sind über die Reader-API
(`GetCellError`) behandelbar, Formeln **nur auf Record-Ebene** unterhalb der Werte-API.

Daraus die vollständige Zelltyp-Matrix (jede Zeile durch mindestens einen Fixture-Test belegt):

| Zellzustand | BIFF-Form | `GetValue` | `GetCellError` | Entscheidung |
|---|---|---|---|---|
| Text | LABELSST/LABEL | string | null | feldtypabhängig legitim |
| Zahl/Datum | NUMBER/RK/INTEGER | double/DateTime | null | nur in numerischen Feldern legitim |
| Boolean | BOOLERR ohne Error-Flag | bool | null | kontrollierter Fehler (kein Feld ist boolesch) |
| **Fehlerzelle** (`#N/A` etc.) | BOOLERR mit Error-Flag | null | **nicht null** | **kontrollierter Fehler in JEDEM Feld** — niemals legitime Leere |
| echte Leere | kein Record | null | null | legitimes `null` nur für ISIN/Land (105/100 Zeilen des Originals, verifiziert ctype `XL_CELL_EMPTY`); für Name/Währung/Gewicht kontrollierter Fehler |
| Formel mit Cache-Zahl/-Text/-Boolean | FORMULA (+ggf. STRING) | korrekter Wert | null | **kontrollierter Fehler** — FORMULA-Recordscan; wertebenen-identisch, nie unterscheidbar |
| Formel mit Cache-Fehler | FORMULA Error-Typ | null | nicht null | kontrollierter Fehler (doppelt abgesichert) |
| Formel mit Leerstring-Cache | FORMULA EmptyString | `""` | null | kontrollierter Fehler (Recordscan) |
| unberechnete Formel | FORMULA ohne brauchbaren Cache | null/`""` | null | **kontrollierter Fehler** — exakte Prüfer-Probe |

**Systematische Fail-closed-Begründung der Formelzeile:** Das verifizierte Original enthält
nachweislich **null FORMULA-Records** (und null BOOLERR-Records) im gesamten Workbook-Stream —
gezählt am rohen BIFF-Recordstrom, 231836 Bytes exakt bis zum Streamende abgelaufen. Ein
maschinell erzeugter HSBC-Export kennt keine Formeln; jede Formel ist daher strukturelle
Korruptions- oder Manipulationsevidenz, unabhängig davon, ob ihr Cache zufällig korrekte Werte
vorspiegelt. Das ist dieselbe Typmatrix-Logik wie bei numerischen ISIN-Zellen: Abweichung von
der verifizierten Originalgestalt wird verworfen statt interpretiert.

Umsetzung: (a) `GetCellError`-Prüfung zentral in `GetCellValue` — damit erfasst **jede**
Zelllesung des Sheets (Datenfelder, Stichtag, Header, Leerzeilenprüfung) Fehlerzellen als
kontrollierten `invalid-format`-Fehler, auch in optionalen Feldern. (b) Neuer produktiver
Recordscan `BiffWorkbookStructureGuard` vor dem ExcelDataReader-Parse: ein minimaler,
vollständiger OLE-Compound-Reader (reguläre FAT-Ketten, Mini-Stream/Mini-FAT für kleine
Streams, Version-4-Sektorgrößen, DIFAT-Ketten, Zyklus-/Längen-Guards) extrahiert den
Workbook-Stream; der längenpräfixierte BIFF-Recordscan verwirft jeden FORMULA-Record
(`0x0006`/`0x0206`/`0x0406`). Der Scan läuft exakt dieselbe Recordkette wie ExcelDataReader
selbst — eine für den Scan nicht mehr verfolgbare Kette scheitert auch den Reader, es gibt
keinen Importpfad an der Prüfung vorbei. Strukturelle OLE-Fehler schlagen kontrolliert fehl
(fail-closed), wie es der Reader ohnehin täte. Der Mini-Stream-Pfad
(kleine Streams unterhalb der 4096-Byte-Grenze) wurde zusätzlich offline gegen eine
synthetisch gebaute OLE-Datei mit Mini-Stream-Workbook verifiziert: Extraktion byte-exakt,
FORMULA-Record erkannt; eine Verzeichnis-Reihenfolgenfalle (Root-Eintrag nicht zwingend vor
Stream-Einträgen) wurde dabei gefunden und behoben — fehlende Mini-Stream-Struktur schlägt
jetzt fail-closed statt falsch zu lesen.

Positivanker gegen Überrejecting: Die 105 ISIN-/100 Land-Leerzellen des Originals sind
verifiziert **echte Leerzellen** (xlrd ctype 0 = `XL_CELL_EMPTY` = kein Zellrecord, nicht
BLANK-mit-Format und keine Fehler-/Formelzellen) und importieren weiterhin als legitimes
`null` — Golden-Test unverändert grün, jetzt gegen die bereinigte Fixture.

Fixture-Erzeugung: Der committed Generator erzeugt die neuen Ein-Zell-Mutationen reproduzierbar
— Fehlerzellen über xlwts `set_cell_error` (echte BOOLERR-Records, xlrd ctype 5 Wert 42),
boolesche Zellen über `set_cell_boolean`, unberechnete Formeln über `xlwt.Formula`,
cache-tragende Formeln über dokumentierte handcodierte BIFF-Records (FORMULA + STRING).
Zellweise Verifikation: jedes Fehlerfixture exakt eine Zelldifferenz; die Cache-Formel-Fixtures
**null Zelldifferenzen** bei einem FORMULA-Record — der gefährlichste Fall ist damit bewiesen
abgedeckt. Die 13 Bestandsfixtures regenerieren byte-identisch.

## Abweichung 2 (AK 6.7): Architekturentscheidung — Beweisebene Assembly-Metadaten statt Source-Text

**Entscheidung: Wechsel der primären Beweisebene auf die Assembly-Metadaten-Analyse**
(Mono.Cecil 0.11.6, MIT-Lizenz, ausschließlich Testabhängigkeit — kein Produktivcode,
keine Paketabhängigkeit der Anwendung).

Begründung: Der Prüfer hat mit der cross-file-Alias-Probe den strukturellen Schwachpunkt jeder
Quelltextanalyse benannt: Aliase, using static, Vollqualifizierung und Whitespace-Formen sind
**textuell** verschieden, aber **kompiliert identisch**. Ein Textscan müsste die volle
C#-Semantik (projektweite Aliasauflösung über Dateigrenzen, using static, generische
Konstruktionen) nachbauen — das ist der unmögliche Teil, und genau dort scheiterte die Probe.
Der Compiler hat diese Auflösung bereits korrekt geleistet: In den Metadaten ist `new Hc()`
mit globalem Alias exakt dieselbe `System.Net.Http.HttpClient`-Typreferenz wie die direkte
Schreibweise; `DllImport` ist als Methodenattribut sichtbar, egal wie deklariert; Prozessstart
ist eine `System.Diagnostics.Process`-Referenz, egal wie das Kommando zusammengesetzt wurde.
Die Analyse kompilierter Assemblies ist gegen die gesamte realistische Klasse der
Quelltext-Tricks immun, weil sie auf der Ebene arbeitet, auf der es diese Tricks nicht mehr
gibt. Der Quelltextscan bleibt als ergänzende Frühwarnschicht erhalten, ist aber nicht mehr
Teil der Beweisführung.

Umsetzung (`tests/Fondslupe.Tests/Adapters/AdapterMetadataScan.cs`):

- **Adapterscope** (alle Typen unter `Fondslupe.Web.Adapters` außer dem einen sanktionierten
  Gateway, inklusive aller compilergenerierten Nested-Types für Lambdas/Closures/Statemachines):
  vollständiges Verbot von `System.Net.*`-Typreferenzen, `System.Diagnostics.Process`,
  dynamischer Lade-Oberfläche (`System.Reflection.Assembly`/`Module`, `Reflection.Emit`,
  `System.Runtime.Loader`, `Type.GetType`, `Activator.CreateInstance`, `Assembly.Load`,
  `MethodInfo.Invoke`), dynamischem Dispatch (RuntimeBinder/CallSite), Referenzen auf die
  konkrete Gateway-Klasse und P/Invoke. Geprüft werden Feldtypen, Methodensignaturen und jede
  IL-Instruktion (Methoden-/Feld-/Typreferenzen).
- **Präzisierung nach erstem Lauf:** `System.Reflection.MemberInfo` flog als false positive
  heraus — `value.GetType().Name` in Fehlermeldungen erbt `get_Name` von `MemberInfo`. Das ist
  harmlose Introspektion und lädt nichts; verboten ist nur die **Lade**-Oberfläche. `typeof()`
  und instanzielles `GetType()` bleiben erlaubt — der compile-zeitliche Typ, den sie
  inspizieren, wird ohnehin als Typreferenz erfasst, sodass kein Loch entsteht.
- **Assemblyweite Backstops** (namespace-disziplinunabhängig, gegen das Ausweichen in
  Hilfstypen außerhalb des Adapter-Namespace): kein einziges P/Invoke in `Fondslupe.Web.dll` —
  native Interop hat in dieser Anwendung keinen legitimen Platz (alle Laufzeitdienste sind
  managed erreichbar, Bestandsaufnahme bestätigt: kein produktives DllImport), und exakt eine
  Implementierung von `IIssuerEgressGateway` — eine zweite Implementierung ist genau der
  Gateway-Umgehungsvektor.
- Abgestufte Granularität statt Namespace-Rundumschlag: legitime nicht-egress-fähige
  `System.Net`-Verwendungen außerhalb der Adapter (IP-Adressvergleich in
  `Security/ClientIpRuleMatcher`, Binding-Konfiguration) bleiben zulässig — der Adapterscope
  ist die AK-6.7-Schutzfläche, und dort gilt die Totalsperre.

**Regressionstests mit der exakten Prüfer-Probe als kompiliertem Artefakt** (niemals
ausgeführt, nur gescannt): cross-file globaler Alias (`global using` in einer separaten Datei)
plus HTTP-Direktinstanziierung, komponierter Prozessstart, WinHTTP-P/Invoke,
Reflection-Kette — jede Probe einzeln nachgewiesen erkannt, Negativkontrolle sauber. Die
Tests werden rot, sobald der Scan entfernt oder abgeschwächt wird, weil sie die Existenz der
Verstöße in den kompilierten Proben asserten.

**Ehrliche verbleibende Grenze:** Gegen vorsätzlich bösartigen Code, der Payloads zur Laufzeit
aus Daten komponiert (verschlüsselte oder extern nachgeladene eigenständige Binaries,
Shellcode in reinen Datenarrays) ist keine statische Analyse vollständig; die Verteidigung
dort bleibt Reviewpflicht und Merge-Prozess. Der Metadatenscan schließt aber die gesamte
realistische Klasse gewöhnlicher C#-Umgehungen — Aliase, Indirektionen, Drittbibliotheken,
Prozess-Egress, P/Invoke, Reflection-Laden —, denn jede davon hinterlässt zwingend
Metadatenreferenzen oder P/Invoke-Attribute in der kompilierten Assembly. Diese Grenze wird
benannt statt implizit Vollständigkeit zu behaupten.

## Autorisierter Zusatzpunkt: Fixture-Metadaten-Bereinigung mit zweistufiger Provenienz

Umsetzung der Orchestrierungsentscheidung: Die personenbezogenen Metadaten der Golden-Fixture
(individuelle Unternehmens-E-Mail im BIFF-WriteAccess-Nutzerfeld; derselbe Personenname in den
OLE-Dokumenteigenschaften „Autor" und „zuletzt gespeichert von") sind längentreu durch
Leerzeichen ersetzt. Vorgehen exakt nach der vom Prüfer verifizierten Methode:

- Committed deterministisches Patch-Skript `sanitize-golden-fixture.py`: hash-pinnt das Original
  (SHA-256 `50284e06…79dc`), ersetzt drei dokumentierte absolute Bytebereiche (0x22b/20,
  0x38c80/9, 0x38c94/9) durch gleich lange Leerzeichen, verifiziert den bereinigten Hash und die
  unveränderte Bytezahl. Die personenbezogenen Inhalte selbst sind im Skript bewusst **nicht**
  enthalten — Positionen und Längen genügen, weil der Eingabehash das byte-identische Original
  erzwingt.
- **Unabhängiger Verifikationsnachweis:** Der bereinigte Hash
  `036d526b1f73925b72628a97182151f247bda688e33307feabb7805ac6b9a012` stimmt exakt mit dem Hash
  überein, den der unabhängige Prüfer in seiner eigenen lokalen Bereinigungsprobe ermittelt und
  in acceptance-schritt-6.2.md dokumentiert hatte — zwei unabhängig erzeugte Bereinigungen
  desselben Originals führen zum selben Ergebnis.
- Zweistufige Provenienz im `*.provenance.json`: Original-Hash und Aufzeichnungsmetadaten als
  unveränderte Herkunftsbehauptung, Bereinigungsmethode/-skript/-grund und bereinigter Hash;
  ein späterer Prüfer kann das Original erneut von HSBC beziehen, denselben Patch anwenden und
  vergleichen.
- Verifikation nach Bereinigung: 1290 Positionszeilen unverändert (Gewichtssumme 99,99988,
  Apple-Zeile exakt, 105/100 Leerzellen), xlrd liest 1297×8, der Adapter importiert weiterhin
  vollständig (Golden-Test grün, jetzt gegen die bereinigte Datei); die Mutationsfixtures sind
  von vornherein frei von den Personenmetadaten (xlwt-Neuschreibung ohne diese Felder),
  maschinell verifiziert.
- Ehrliche Restgrenze: Die Git-Historie des Feature-Branches enthält die vorherige,
  unbereinigte Fixture-Version. Eine nachträgliche Historienumschreibung ist destruktiv und
  wurde nicht vorgenommen; die Bereinigung gilt für den Repository-Bestand ab diesem Commit.
  Der Personenname und die E-Mail werden in keinem committed Artefakt erneut dokumentiert.

---

# Korrektur-Durchlauf 3 (finale Abnahme Abweichungen 1/2/3 + autorisierte Architekturprüfung) — 2026-12-31

## Aufgabe 0: Architekturprüfung des eigenen OLE/BIFF-Parsers — Ergebnis und Begründung

**Ergebnis:** Kein Ersatz durch einen zweiten vollständigen Excel-/OLE-Parser und kein Formatwechsel.
Der Guard bleibt ein sehr kleiner, zweckreduzierter Container-Extractor plus FORMULA-Recordscan,
wurde aber von einer interpretierenden OLE-Implementierung auf hart abgelehnte Mehrdeutigkeit und
eingabeproportional begrenzte Allocationen umgestellt. Diese Entscheidung folgt nicht aus
Bequemlichkeit, sondern aus der Prüfung der vier autorisierten Alternativen:

1. **Vergleichs-Neuparsing verworfen.** Eine zweite Bibliothek (näher geprüft: NPOI/HSSF) könnte
   Formelzellen zwar als solche erkennen, bringt aber ihrerseits einen vollständigen OLE/BIFF-Parser
   als neue große Angriffsfläche in den Produktivpfad. Hinzu kommt ein Abhängigkeitsrisiko:
   Die aktuelle NPOI-2.8-Binärline trägt eine Open-Source-Maintenance-Fee-EULA für
   umsatzgenerierende Nutzung; die letzte eindeutig unbelastete Apache-2.0-Linie ist 2.7.x und
   damit bewusst nicht der neue, aktuell gepflegte Produktivpfad. Zwei komplexe Parser erzeugen
   außerdem eine neue Klasse von Kompatibilitätsdiskrepanzen bei legitimen Dateien. Für die
   eigentlich gefährliche Form (Formel mit korrektem Cache) hilft ein Wertevergleich nicht: Der
   Cache ist bewusst wertebenen-identisch. Eine zweite ExcelDataReader-Lesung kann ebenfalls nicht beweisen, welche
   physischen Streambytes die erste Lesung ausgewählt hat; die bibliotheksinterne Auswahl ist nicht
   als eigenständiger Bytevergleich zugänglich. Diskrepanz zwischen Zellwerten ist daher kein
   Ersatz für die Strukturfeststellung „FORMULA-Record vorhanden".
2. **Normalisierungs-Umkehrschluss verworfen.** Er ist logisch unmöglich: Die bereits in Durchlauf 2
   verifizierte Typmatrix zeigt, dass eine cache-tragende Formel zellweise **null Differenzen** zu
   einer getippten Zelle haben kann. Konsistenz auf Werteebene schließt eine Formel folglich nicht aus.
3. **Formatwechsel verworfen.** Die HSBC-Download-Adresse wurde erneut recherchiert:
   `holdings.csv` und `holdings.xlsx` liefern 404; ein `format=csv`-Parameter wird ignoriert und
   liefert weiterhin ein OLE/BIFF-Dokument. Es gibt keine dokumentierte robustere Alternativquelle
   an diesem Endpunkt. Ein selbst erfundener Format-/Quellenwechsel wäre zudem fachlich eine andere
   Quelle und nicht mit AK 6.2/6.5 vereinbar.
4. **Radikale Vereinfachung umgesetzt und in der finalen Gegenprüfung weiter verschärft.** Der
   verbleibende Guard hat keine freie OLE-Semantik mehr: Er akzeptiert nur eine eindeutige
   Workbook-/Book-Streamobjektauswahl im erwarteten Root/Verzeichnislayout, exakt deklarierte und
   physikalisch mögliche FAT/DIFAT-Strukturen, deduplizierte Sektorverweise, zyklenfreie Ketten,
   exakt zur Streamlänge passende Sektor-/Minisektorketten und eine harte FAT-Obergrenze.
   Allocationen sind damit linear zur bereits im Speicher liegenden Eingabe statt deklarativ
   multiplizierbar. Entscheidend ist die anschließende Schnittstellenreduktion: Der Guard ist
   der **einzige OLE-Parser** im Importpfad. Er übergibt die extrahierten Workbook-Bytes als
   rohen BIFF-Stream an `ExcelReaderFactory.CreateBinaryReader`; die tolerantere
   Compound-Document-Implementierung von ExcelDataReader parst den unvertrauenswürdigen Container
   also nicht noch ein zweites Mal. Weil `CreateBinaryReader` compound Input an den ersten Bytes
   auto-erkennt, verwirft der Guard zusätzlich jeden extrahierten Workbook-Stream, der selbst mit
   der OLE-Signatur beginnt: Ein gültiger BIFF-Stream beginnt mit BOF, ein verschachtelter
   Compound-Container wäre sonst ein Wiedereintritt in genau die ausgeschlossene Parserfläche.
   Der BIFF-Teil des Guards bleibt nur ein längenpräfixierter
   Recordwalk ohne Rekursion, interpretierte Formelgrammatik oder dynamische Struktur.

Begründung der verbleibenden Ausschlusslage: Die Quellinspektion von ExcelDataReader 3.9 zeigt
abweichend von der pauschalen Baumannahme eine lineare `FindEntry`-Suche über alle
Verzeichniseinträge mit `OrdinalIgnoreCase`, ohne Objekttyp- oder Baumerreichbarkeitsprüfung;
`RootEntry` ist dort ebenfalls schlicht der erste Verzeichnisslot. Diese toleranten Semantiken
sind jetzt nicht mehr ausführende Importpfad-Konkurrenz, wohl aber der Beleg dafür, dass freie
OLE-Auslegung mehrdeutig ist. Deshalb werden Duplikate, Objekttyp-/Rootabweichungen, malformede
Namen und nicht exakte Ketten fail-closed verworfen statt ratend aufgelöst. Die früheren
amplifizierenden Wachstumspunkte (DIFAT-Wiederholungen, FAT-Relektüre, Kettenzyklen, Ketten
hinter der deklarierten Streamlänge) sind entweder vor der ersten vergrößernden Allocation
strukturell unmöglich oder werden beim ersten verbotenen Sektor abgebrochen. Der Guard beansprucht
ausdrücklich **keine** vollständige OLE-Implementierung; jede nicht eindeutige Struktur ist
Korruption. Das ist hier fachlich tragbar, weil die verifizierte HSBC-Quelle maschinell erzeugte,
einfache Arbeitsmappen ohne Formeln liefert.

## Abweichung 1 (OLE-Verzeichnisduplikat/FORMULA-Bypass)

Umsetzung in `src/Fondslupe.Web/Adapters/BiffWorkbookStructureGuard.cs`: akzeptierte Streamnamen
werden verzeichnisweit über alle Verzeichnisobjekte gezählt. Bereits ein zweiter akzeptierter
`Workbook`-/`Book`-Eintrag — unabhängig davon, ob er baumerreichbar, verwaist oder später in
linearer Reihenfolge steht — ist ein kontrollierter `invalid-format`-Fehler. Ein akzeptiert
benanntes Nicht-Streamobjekt und ein Verzeichnis ohne führende einzelne Root werden ebenfalls
verworfen, weil ExcelDataReader den ersten linearen Namenstreffer ohne Objekttypprüfung und den
ersten Verzeichnisslot als Root verwendet. Ebenso sind nicht null-terminierte oder sonst
malformede Verzeichnisnamen Korruption: ExcelDataReader dekodiert die deklarierte Länge ohne
Terminatoreprüfung, während ein tolerant übersetzender Guard denselben Kandidaten sonst
versehentlich überspringen und ein neutrales Duplikat scannen könnte. Es gibt kein „letzter Treffer gewinnt" und keine
abweichende Mini-Stream-Auswahl mehr. Bei genau einem eindeutigen Streamobjekt ist der Guard die
alleinige, deterministische Streamauswahl; die tolerante ExcelDataReader-OLE-Auswahl ist seit der
Raw-BIFF-Übergabe nicht mehr Teil des Importpfads.

Regression mit der exakten Prüfer-Probe als committed, personenmetadatenfreiem Strukturartefakt
(`tests/Fondslupe.Tests/Holdings/Fixtures/hsbc-ole-duplicate-workbook-formula-probe.xls`,
SHA-256 `7a7db8c8d72d206c556772a699fce0710672f132f308c04f983c20edf67c3d57`; reproduzierbar durch
`generate-ole-structure-probes.py`):

- baumerreichbarer erster Workbook-Stream: 212992 Bytes, der gültige Workbook-Stream der
  cache-tragenden Formel-Fixture, genau ein FORMULA-Record bei Stream-Offset 57337
  (Container-Rohoffset 57849, exakt die Zahl der Abnahmebeschreibung);
- späterer verwaister zweiter Verzeichniseintrag mit demselben Namen: neutraler 4096-Byte-Stream;
- unabhängige xlrd-Verifikation: einziger baumsichtbarer `Workbook`-Stream, 1297×8 Zellen,
  Apple-Zeile unverändert (`US0378331005`, `Apple Inc`, `5.95402`) — der Angriff wäre ohne den
  Duplikat-Fail-close also nicht vakuum;
- Produktivtest `DuplicateWorkbookDirectoryEntry_FailsClosedInsteadOfScanningTheOrphanedNeutralStream`:
  kontrolliertes `invalid-format` mit Duplikatdiagnose, exakt ein Gateway-Abruf, kein Import;
- ergänzende Selektionsregressionen: ein speichergetypter Workbook-Eintrag, ein Verzeichnis ohne
  führende Root und ein nicht null-terminierter Workbook-Name werden fail-closed verworfen, statt
  eine andere Stream-/Mini-Stream-Sicht als ExcelDataReader zu erzeugen.

## Abweichung 2 (DIFAT/FAT-Speicher-Amplifikation)

Umsetzung am selben Guard:

- physische Sektorzahl und Datei-Sektoralignment werden zuerst bestimmt; `fatSectorCount` darf weder
  null noch größer als die physikalisch vorhandene Sektorzahl sein;
- die benötigte DIFAT-Kettenlänge wird aus der deklarierten FAT-Sektorzahl exakt berechnet und mit
  `difatSectorCount` verglichen; zusätzliche oder fehlende Kettenglieder sind Korruption;
- FAT- und DIFAT-Sektoren müssen innerhalb der Datei liegen, eindeutig sein und sich nicht
  überschneiden; Wiederholungen werden nicht dedupliziert-toleriert, sondern fail-closed verworfen;
- die dekodierte FAT hat eine harte Obergrenze von 1.048.576 Einträgen (vier MiB) und ist durch die
  physische Eingabegröße zusätzlich deutlich kleiner; Allocation erfolgt erst nach allen diesen
  Strukturprüfungen als fest dimensioniertes Array;
- reguläre Ketten und Mini-Ketten benutzen jetzt Visited-Mengen: Der erste bereits gesehene Sektor
  bricht ab, sodass selbst zyklische FAT-Inhalte keine wiederholte Ausgabe aufblasen können;
- eine deklarierte Streamkette ist exakt: Sie darf weder vor Erreichen der Streamlänge enden noch
  danach weiterlaufen. Dadurch ist auch ein Zyklus jenseits der logischen Streamlänge keine
  akzeptierte, später eskalierende Containerstruktur mehr;
- die Mini-FAT-Länge muss exakt ihrer deklarierten Sektorzahl entsprechen; eine vorhandene
  Mini-FAT wird bereits vor der Workbook-Auswahl validiert. Nach der Raw-BIFF-Übergabe ist das
  keine Reader-Differentialabwehr mehr, sondern eine eigenständige Integritätsbedingung des
  einzigen Containerparsers.

Regression `DifatSelfLoopAmplificationProbe_FailsBeforeAllocationGrowth` benutzt die Prüferform:
4608 Bytes, 4096-Byte-Sektoren, maximale FAT-Sektorzahl, DIFAT-Self-loop und wiederholte Referenzen.
Der Test erwartet nicht nur irgendeine äußere Fehlerhülle, sondern die frühe physikalische
Strukturdiagnose plus harte Laufzeit- (`<2s`) und per-Thread-Allocationsgrenze (`<16MiB`). Der
gemessene gefilterte Lauf der zentralen OLE-Regressionen lag bei etwa 40 ms; die zyklische
Mini-FAT-Regression liegt bei etwa 20 ms. Die finale Gegenprüfung ergänzt zwei nicht-vakuöse
Kettenlängen-Regressionen auf der Prüfer-Probe: `WorkbookChainContinuingBeyondDeclaredLength_FailsClosed`
verlängert die 416-Sektor-Workbook-Kette genau an ihrem letzten deklarierten Glied in die neutrale
Nebenkette, und `WorkbookChainEndingBeforeDeclaredLength_FailsClosed` beendet sie einen Sektor zu
früh; beide Mutationen müssen mit der spezifischen Kettenlängendiagnose kontrolliert scheitern.
`NestedOleSignatureInsideExtractedWorkbook_FailsClosedBeforeBinaryReader` ersetzt in der sonst
importierbaren Golden-Datei nur die ersten acht Workbook-Streambytes durch die OLE-Signatur und
erwartet die spezifische Nested-Container-Diagnose. Der erfolgreiche Golden-Import über denselben
Adapterpfad ist zugleich der Positivanker dafür, dass der echte HSBC-Workbook-Stream als roher
BIFF-Stream vollständig lesbar bleibt. Zusätzlich beweist
`HsbcAdapter_PassesOnlyGuardExtractedRawBiffToBinaryReader` die Parsergrenze selbst: Die
behavioralen Tests allein könnten auch dann grün bleiben, wenn ein späterer Rückbau den toleranten
OLE-Zweitparser wieder einführt; der Architekturtest verlangt deshalb direkt die Guard-Extraktion,
den Raw-BIFF-MemoryStream und `CreateBinaryReader` und verbietet den alten Containerpfad.

## Abweichung 3 (Metadatenscan assemblyweit, generische Argumente, Positivliste)

Umsetzung in `tests/Fondslupe.Tests/Adapters/AdapterMetadataScan.cs`:

- Der assemblyweite Scan läuft jetzt über **alle** Typen von `Fondslupe.Web.dll`, nicht mehr nur
  adapterpräfixierte Typen. Hilfstypen in `Fondslupe.Web.Infrastructure` oder anderen produktiven
  Namespaces sind damit gleichermaßen Beweisfläche.
- Scanoberfläche erweitert: Basistypen, Interfaces, Attribute samt Konstruktorreferenzen und
  `typeof()`-Argumenten, Properties, Events, generische Typ- und Methodenargumente, generische
  Constraints, Feldtypen, Methodensignaturen inklusive Parameter-/Rückgabeattribute, lokale
  Variablen, Exception-Handler-Typen und sämtliche IL-Methoden-/Feld-/Typoperanden.
  `GetElementType()` reduziert generische Instanzen nicht mehr auf die offene Hülle, weil jede
  Typreferenz rekursiv expandiert wird.
- Assemblyweit ist jede `System.Net*`-Referenz außerhalb der einen Gateway-Type verboten, mit
  exakt zwei inventarisierten passiven Ausnahmen (`System.Net.IPAddress` und
  `System.Net.Sockets.AddressFamily`) für Loopback-/CIDR-Wertlogik. Das ist bewusst eine
  Positivliste statt einer Denylist bekannter Clienttypen; selbst ein nicht enumerate-abhängiger
  Typ wie `System.Net.NetworkInformation.Ping` fällt darunter. Ebenfalls assemblyweit verboten:
  `NativeLibrary` unabhängig von `DllImport`, `Process.Start`/`ProcessStartInfo`, Reflection-Emit/
  AssemblyLoadContext/DispatchProxy, dynamischer Dispatch und P/Invoke. Die Adapterscope-
  Totalsperre bleibt davon unberührt zusätzlich streng.
- Inventur und oberflächenspezifische Positivliste:
  - `System.Net.Http*` ausschließlich in `Fondslupe.Web.Adapters.HttpIssuerEgressGateway`;
  - Verdrahtung der konkreten Gateway-Type ausschließlich im Composition Root `Program`;
  - `msTools.Updater` ausschließlich in den inventarisierten Update-Brücken `Program`,
    `UpdateOrchestrationService`, `UpdateInstallationReconciler` und
    `RollbackAwareUpdateScriptGenerator` (die eigentliche Release-Download-Implementierung liegt
    bewusst in dieser externen Update-Bibliothek);
  - keine weitere direkte produktive Netznutzung gefunden. `NetworkBinding`,
    `ClientIpRuleMatcher`, `ClientSecurityStore` und `ClientAccessEvaluator` verwenden passive
    `IPAddress`/`AddressFamily`-Werte ohne Egressfähigkeit; `Process.GetCurrentProcess` im
    Update-Lock ist Prozessintrospektion, kein Prozessstart; die `System.Reflection.Assembly`-
    Referenzen in UI-/Updateskriptcode sind keine dynamische Lademethode und bleiben nur solange
    zulässig, wie keine verbotene Lade-/Invoke-Referenz hinzukommt.
- Regressionen mit den finalen Prüfer-Proben als kompilierte, niemals ausgeführte Typen in
  `Fondslupe.Web.Infrastructure`: verwalteter HTTP-Umweg über cross-file globalen Alias,
  `NativeLibrary.TryLoad/GetExport/Free` ohne P/Invoke-Attribut, neutrale generische Hülle mit
  `HttpClient` ausschließlich im generischen Argument, nicht-HTTP-Netzfähigkeit (`Ping`) und
  `HttpClient` ausschließlich in einem `typeof()`-Attributargument. Alle werden durch den
  assemblyweiten Scan erkannt; zusätzlich beweist ein direkter Single-Type-Test die generische
  Expansion. Die Produktiv-Assembly selbst scannt weiterhin sauber, was zugleich der Positivanker
  gegen Überrejecting der zwei inventarisierten passiven `System.Net`-Werttypen ist.

Ehrliche Restgrenze: Der Beweis gilt für die kompilierte Produktiv-Assembly und die explizit
inventarisierte externe Update-Brücke. Er scannt nicht transitiv den maschinellen Code aller
Drittbibliotheken; neue Produktivabhängigkeiten bleiben deshalb weiterhin Review-/Release-Gegenstand
und dürfen nicht als implizit bewiesen gelten. Innerhalb der Assembly ist die frühere
Namespace-Indirektionslücke dagegen geschlossen.

## Korrektur-Durchlauf 4 (2026-12-31, final verifizierte Befunde 1/2/3)

### Befund 1: offsetbasiertes BIFF-Framing statt Linearscan

Korrektur in `src/Fondslupe.Web/Adapters/BiffWorkbookStructureGuard.cs:77-259`:

- Die Validierung spiegelt jetzt das physische Lesemodell von ExcelDataReader 3.9: zuerst wird der
  Workbook-Globals-Substream ab Streambyte 0 bis zu seinem EOF gewalkt; `BOUNDSHEET.lbPlyPos` wird
  anschließend als **absoluter Offset ab Beginn des Workbook-Streams** interpretiert, nicht als
  sequentieller Hinweis und nicht relativ zum Globals-EOF (`ValidateBiff8WorkbookStructure`,
  Zeilen 87-129). Das entspricht der readerseitigen `XlsBiffStream(..., DataOffset, ...)`-Sprunglogik
  und beseitigt die Scanlücke, bei der vier verschiebende Bytes den Linearscan auf eine falsche
  Länge brachten, während der Reader per korrigiertem Sheet-Offset die echte FORMULA erreichte.
- Jeder deklarierte Sheet-Substream wird unabhängig bis zum eigenen EOF gewalkt. Sichtbarkeit ist
  kein Filter: hidden und very hidden werden gescannt. Ebenso werden chart-, macro-sheet- und
  VBA-module-Substreams gescannt. `BOUNDSHEET.dt` und `BOF.dt` werden gegen die MS-XLS-Zuordnung
  `0/1/2/6` ↔ `0x0010/0x0040/0x0020/0x0006` konsistent geprüft; unbekannte Typen und inkonsistente
  Ziele sind kontrollierte Korruption (Zeilen 108-124). Damit kann Formelmaschinerie weder in einem
  ausgeblendeten Arbeitsblatt noch in einem Nicht-Worksheet-Substream unsichtbar bleiben.
- Der Recordwalker verlangt pro Substream einen fixed-length-BIFF8-BOF (`vers=0x0600`), verwirft
  FILEPASS/verschlüsseltes oder obfuskiertes BIFF, nicht-leere EOF-Records, nested BOF vor EOF,
  abgeschnittene Recordheader und Recordlängen jenseits des physischen Streamendes
  (`WalkBiff8Substream`, Zeilen 132-217). BIFF5/BIFF7 und ältere BIFF-Varianten werden nicht tolerant
  erraten: Sie besitzen abweichende BOF-Längen, BOUNDSHEET-Layouts beziehungsweise raw/single-sheet
  Formen und liegen damit bewusst außerhalb der verifizierten HSBC-Teilmenge; die Behandlung ist
  fail-closed statt approximierender Kompatibilität.
- Die Formelerkennung ist jetzt Formelmaschinerie statt nur `FORMULA`: FORMULA BIFF8/5/2,
  FORMULA_V3/V4, cached-result STRING, SHRFMLA, ARRAY und TABLE/DATATABLE in ihren BIFF2-/BIFF8-
  Opcodeformen werden verworfen (`IsFormulaMachineryRecord`, Zeilen 247-259). Der verifizierte
  Export enthält nachweislich keinerlei solche Records; deshalb ist dies keine heuristische
  Einschränkung legitimer HSBC-Daten, sondern eine Inventurbedingung.
- Nach allen erreichbaren Substream-Walks prüft `ValidateSubstreamCoverage` (Zeilen 219-245) die
  vollständige Abdeckung: Sheet-Substreams dürfen sich weder untereinander noch mit Globals
  überlappen; nicht deklarierte Bereiche dürfen nur Nullpadding enthalten. Die Reihenfolge ist
  sicherheitsrelevant: Die exakte Prüfer-Probe wird bereits als **Formelbefund** verworfen, obwohl
  sie zusätzlich eine nicht-null Lücke enthält. Eine Kontrollmutation ohne FORMULA/STRING beweist
  separat, dass dieselbe Lücke auch eigenständig verworfen wird.

Regressionen in `tests/Fondslupe.Tests/Adapters/HsbcHoldingsAdapterTests.cs`:

- Exakte Prüfer-Probe byteidentisch committed als
  `tests/Fondslupe.Tests/Holdings/Fixtures/hsbc-biff-offset-formula-bypass-probe.xls`, SHA-256
  `b0cc37089f510ecc2e54e12353cb7f3afc942e165f0bc4aceade07358f74c756`.
  `ExactBiffOffsetFormulaBypassProbe_FailsClosedAtTheOffsetReachedFormulaRecord` (Zeilen 500-517)
  verifiziert Dateigröße, Hash, eingefügte Vier-Byte-Sequenz und FORMULA-Rohbytes und erwartet die
  Formeldiagnose bei genau einem Gateway-Abruf.
- `generate-ole-structure-probes.py` wurde um eine byte-exakte Rekonstruktion dieser
  Probe erweitert (`build_biff_offset_formula_probe`, Zeilen 171-183; Hashfixpunkt Zeilen 192-196).
  Der Generator wurde ausgeführt und erzeugte sowohl die alte OLE-Duplikatprobe als auch die neue
  Offsetprobe byteidentisch erneut; die beiden SHA-256-Werte blieben
  `7a7db8c8d72d206c556772a699fce0710672f132f308c04f983c20edf67c3d57` beziehungsweise
  `b0cc37089f510ecc2e54e12353cb7f3afc942e165f0bc4aceade07358f74c756`.
- Hidden/very-hidden Regressionen (Zeilen 284-308), chart/macro/module-Regressionen
  (Zeilen 310-340), invalid-dt-Regression (Zeilen 342-356), nested-BOF-Regression (Zeilen 358-375),
  gezielt begehbare, aber mit Globals überlappende BOF/EOF-Insel als Overlap-Nichtvakuumtest
  (Zeilen 377-407), Gap-Kontrolle ohne Formelopcodes (Zeilen 409-428), BIFF5-Versionsmutation
  (Zeilen 430-445) und FILEPASS-Mutation (Zeilen 447-463). Der Golden-Import bleibt zugleich der
  Positivanker gegen Überrejecting des realen Exports.

Beantwortung der offenen Fragen zu Befund 1: Invalide BOUNDSHEET-Typen, Zieloffsets außerhalb des
Streams, Overlaps, nested BOFs, nicht-leere EOFs und Truncation sind kontrollierte `invalid-format`-
Befunde. Ältere BIFF-Versionen werden nicht interpretiert, sondern bewusst abgelehnt. Verschlüsselte
oder obfuschierte Workbooks werden wegen FILEPASS abgelehnt, weil ihre Recordframing-Bytes nicht
äquivalent mit dem Klartextscan verglichen werden können.

### Befund 2: vollständige 64-bit-OLE-Streamgrößen

Korrektur in `OleCompoundDocumentReader`:

- `ReadValidatedStreamSize` (Zeilen 754-767) liest das CFB-Streamgrößenfeld vollständig als UInt64.
  Für Major-Version 3 ist ein gesetztes hohes DWORD fail-closed Korruption. MS-CFB verlangt von
  allgemeinen v3-Readern zwar Toleranz gegenüber historisch uninitialisierten oberen 32 Bit; diese
  Importgrenze ist bewusst kein allgemeiner OLE-Reader, sondern ein strikter Subset-Validator für
  kleine verifizierte Workbooks. Eine Truncation auf das niedrige DWORD wäre genau die vom Prüfer
  gezeigte Parserdivergenz und ist deshalb keine zulässige Toleranz.
- Major-/Minor- und Sektorgrößenbindung werden zuvor streng geprüft: Minor muss `0x003E` sein,
  Major 3 bindet Sektor-Shift 9 (512 Bytes), Major 4 bindet Shift 12 (4096 Bytes), Mini-Shift bleibt
  6 (Zeilen 297-311). Für v4 wird das volle 64-bit-Feld akzeptiert, aber die bestehende harte
  `MaxStreamBytes`-Grenze und die physische Kettenvalidierung verhindern Integer-/Allocations-
  eskalationen, bevor eine Extraktion beginnt.

Regression `ExactOleHighDwordStreamSizeProbe_FailsClosedBeforeTruncatingTheSizeTo32Bits`
(`HsbcHoldingsAdapterTests.cs:526-545`) mutiert die Golden-Fixture deterministisch im Speicher exakt
an `workbookEntryOffset + 124` auf high-DWORD 1. Der Test verifiziert, dass diese Bytesequence den
von der Endprüfung gemeldeten SHA-256 `d00a29b083ac1a271880e7418b11198188fb6e9d8dd7dfdb20c812e3be7e44b7`
ergibt, und erwartet die spezifische high-32-bit-Diagnose bei genau einem Abruf. Eine separate
binäre Probe-Datei ist dadurch nicht nötig; der Hashanker bleibt byte-exakt.

### Befund 3: Reflection-/Expression-/Dynamic-Bypass im Metadatenscan

Korrektur in `tests/Fondslupe.Tests/Adapters/AdapterMetadataScan.cs:547-697`:

- Typebasiert verboten sind jetzt die zentralen spätgebundenen Memberträger `MethodBase`,
  `FieldInfo`, `MethodInfo`, `ConstructorInfo`, `PropertyInfo`, `EventInfo`, `TypeInfo`,
  `BindingFlags` sowie die Reflection-Erweiterungstypen `RuntimeReflectionExtensions`,
  `TypeExtensions` und `IntrospectionExtensions`. Das schließt den wesentlichen Bypass, bei dem die
  kompilierte Probe nur `FieldInfo`/`MethodInfo` trägt und niemals `System.Net` benennt.
- Der komplette Namespace `System.Linq.Expressions` ist verboten; zusätzlich werden
  `Expression.Call`, `Expression.Compile` und `LambdaExpression.Compile` methodenebene benannt.
  Damit sind sowohl der Bau als auch die Kompilierung von Expression Trees erkannt.
- Methodenebene verboten sind unter anderem `Type.GetType`, `Type.GetMethod/GetField/GetProperty/
  GetConstructor/GetEvent/GetMember/GetNestedType/GetDefaultMembers`, `Type.InvokeMember`,
  `FieldInfo.GetValue/SetValue`, `PropertyInfo.GetValue/SetValue`, `ConstructorInfo.Invoke`,
  `MethodBase/MethodInfo.Invoke`, `Delegate.CreateDelegate/DynamicInvoke`,
  `Assembly.GetType(s)/GetExportedTypes` und `Module.GetType(s)` (Zeilen 602-697).
- Rohe Reinterpretation und unmanaged-memory Indirection werden über `Unsafe`,
  `UnsafeAccessorAttribute`, `Marshal`, `MemoryMarshal`, `CollectionsMarshal`, `NativeMemory` und
  `GCHandle` erkannt. Bestehende dynamische Oberflächen (`Reflection.Emit`, `AssemblyLoadContext`,
  `DispatchProxy`, C#-Runtimebinder/CallSites, `NativeLibrary`, P/Invoke und Prozessstart) bleiben
  assemblyweit verboten beziehungsweise positiv inventarisiert.
- Bewusst kalibriert: Es gibt keine pauschale Namespace-Sperre `System.Reflection` und keine
  `MemberInfo`-Sperre. Der legitime Produktivcode verwendet `value.GetType().Name`; der C#-Compiler
  löst `.Name` als `MemberInfo.get_Name` auf, ebenso tragen Blazor/Updatecode passive
  `Assembly`-Typreferenzen. Eine Breitensperre wäre daher ein erwiesener false positive, ohne die
  eigentliche late-bound Fähigkeit zusätzlich zu schließen. Verboten sind die gefährlichen Member-
  konkretisierungen und Lookup-/Invoke-Methoden, nicht gewöhnliche Type-Introspektion.

Regressionen:

- `AssemblyWideReflectionExpressionProbe` (`tests/Fondslupe.Tests/Adapters/SmuggleProbes/AssemblyWideSmuggleProbes.cs`)
  ist die kompilierte, niemals ausgeführte Endprüfungsform ohne direkte `System.Net`-Metadatenreferenz:
  `Type.GetField` + `FieldInfo.GetValue` erreichen den privaten Gateway-Client,
  `Type.GetMethod`/`GetProperty`, `PropertyInfo.GetValue`, `MethodInfo.Invoke` und ein kompilierter
  Expression Tree verbergen den eigentlichen Aufruf.
  `AssemblyWideScan_DetectsReflectionExpressionIndirectionWithoutAnySystemNetReference`
  (`AdapterMetadataScanTests.cs:144-157`) erwartet alle diese Einzelnachweise und zugleich explizit
  kein `System.Net`-Finding — der Nachweis ist also nicht vakuum durch die Netzwerkdenylist.
- `AssemblyWideUnsafeMarshalProbe` und `AssemblyWideScan_DetectsUnsafeAndMarshalIndirectionWithoutAnySystemNetReference`
  (`AdapterMetadataScanTests.cs:161-169`) beweisen `Unsafe`, `Marshal`, `MemoryMarshal` und
  `GCHandle` ohne jede Netzwerktypreferenz.
- Der Produktivscan bleibt sauber; damit ist zugleich nachgewiesen, dass die kalibrierte
  Reflection-Oberfläche die legitimen passiven `GetType().Name`/`Assembly`-Verwendungen nicht
  überrejectet.

Ehrliche Restgrenze zu Befund 3: Der Scan ist ein best-effort, assemblyweiter Metadatenbeweis für
die kompilierte Produktiv-Assembly, kein vollständiger böswilliger-Autor-Beweis. Er scannt nicht
den maschinellen oder reflektiven Interna-Code transitiver Drittbibliotheken; eine neu hinzugefügte
Serialisierungs-, Proxy- oder Native-Interop-Bibliothek könnte selbst Reflection verwenden und muss
weiterhin als Dependency-/Review-Freigabe betrachtet werden. Ebenso sind zukünftige unsafe-Projekt-
einstellungen und rohe Zeigerarithmetik eine bewusst zu reviewende Projektänderung; sie sind heute in
der Produktivcodebasis nicht aktiviert und nicht inventarisiert. Diese Grenzen schwächen den konkreten
Befund nicht: Die gezeigte managed Reflection-/Expression-Kette ohne `System.Net`-Referenz ist in der
eigenen Assembly jetzt direkt erkennbar und durch kompilierte Proben regressionssicher.

### Gesamtbewertung des vierten Korrekturdurchlaufs

Alle drei final verifizierten Befunde sind an der jeweils benannten Ursache korrigiert, nicht nur an
den mitgelieferten Einzelproben: physisches BIFF-Substream-Framing statt Linearscan, vollständige
CFB-Größenbindung statt UInt32-Truncation und capability-orientierte Reflection-/Codegen-Erkennung
statt bloßer Netzwerktyp-Denylist. Die exakten Prüferproben sind hashverankert, die wichtigsten
Nicht-Vakuum- und Positivanker laufen im selben Testbestand. Verbleibende Grenzen sind oben explizit
und bewusst als strict-subset beziehungsweise best-effort-static-scan deklariert.


## Korrektur-Durchlauf 5 (owner-entschieden): Default-deny-Positivliste für AK 6.7

Der letzte Verifikationsbefund war kein weiterer Sonderfall, sondern eine strukturelle Widerlegung
der Negativlistenrichtung: `System.Xml.XmlUrlResolver` ist direkt HTTP-fähig, trägt aber keine
`System.Net`-Metadatenreferenz in der eigenen Assembly. Der Scan ist deshalb owner-entschieden für
adapter-erreichbaren Code von „verboten, was bekannt gefährlich ist" auf **„verboten, was nicht
ausdrücklich erlaubt ist"** umgebaut worden (`tests/Fondslupe.Tests/Adapters/AdapterMetadataScan.cs:55-153`,
Scanintegration `:745-792`, Klassifikation `:1047-1095`).

### Wurzelmenge und transitive Hülle

- Die Wurzeln sind die konkreten Implementierungen der Adapter-SPI `IIssuerHoldingsAdapter`
  (`FindAdapterViolations`, `AdapterMetadataScan.cs:198-240`). Die Erkennung folgt abgeleiteten
  Schnittstellen und eigenen Basisklassen transitiv (`:355-395`), damit ein Adapter nicht durch eine
  Zwischenstufe in der Implementierungskette aus der Wurzelmenge fällt.
- Bewusste Kriterienentscheidung: Nicht jede Type im Namespace `Fondslupe.Web.Adapters` ist automatisch
  eine eigene Positivlistenwurzel. `IssuerAdapterRetrievalService` und `IssuerAdapterResolver` rufen
  Adapter von außen auf; sie sind nicht **von einem Adapter aus erreichbar** und gehören fachlich zur
  Orchestrierung. Sie bleiben vollständig vom assemblyweiten Backstop erfasst, erweitern aber nicht
  künstlich die Adapter-API-Inventur um MVC-/Persistenzoberfläche. Sobald ein Adapter einen eigenen
  Hilfetyp referenziert, ist dieser dagegen unabhängig von Namespace und Sichtbarkeit Teil der Hülle.
- `BuildTransitiveHull` (`:402-449`) folgt allen eigenen Assemblyreferenzen über Basistypen,
  Schnittstellen, generische Argumente/Constraints, Attribute samt `typeof()`-Argumenten,
  Properties, Events, Felder, Methodensignaturen inklusive expliziter Overrides, Custom-Modifiern und Funktionszeiger-Signaturen, Attribute an Interface-Implementierungen und generischen Constraints, lokale Variablen, Exceptionhandler und IL-Operanden.
  Nested Types eines erreichten Typs werden ohne Zusatzbedingung aufgenommen; damit sind Closures,
  Lambdas und Async-State-Machines nicht von einer bestimmten vom Compiler wählbaren IL-Form abhängig.
- Die Hülle stoppt am Schnittstellenrand des Gateways: Adapter referenzieren nur
  `IIssuerEgressGateway` und den passiven Antwortwert. Es existiert keine Metadatenkante vom Adapter
  zur konkreten `HttpIssuerEgressGateway`-Implementierung; diese Implementierung wird daher nicht in
  die Adapterhülle gezogen. Ihre legitime `System.Net.Http`-Nutzung bleibt ausschließlich über den
  separaten assemblyweiten Ein-Gateway-Inventarscan erlaubt.

### Positivliste und Feingranularität

Die Positivliste enthält exakt **86 einzeln kommentierte Typoberflächen** (Zielkorridor 50-100) und
**14 member-kontrollierte Typen**. Sie ist in `PositiveExternalTypes` (`AdapterMetadataScan.cs:63-153`)
kuratiert; jeder Eintrag trägt eine Kurzbegründung. Inventarisiert sind im Kern primitive Werttypen,
Datums-/Zeitwerte, kontrollierte Exceptions, Collections/LINQ über bereits materialisierte Daten,
Span-/BinaryPrimitives-Binärparsing, MemoryStream/Stream ausschließlich als In-memory-Oberfläche,
Encoding, invariante Kultur, SHA-256, CancellationToken/Task und die compilerzwangsläufigen
Async-/Nullable-/Debugger-/Record-Metadaten, die passive `System.Data`-Reader-Schnittstelle sowie die
kleine ExcelDataReader-Oberfläche. `System.Xml`, `System.Net`, Dateipfad-, Prozess-, Umgebungs-,
Konfigurations-, Serialisierungs- und dynamische Ladeoberflächen sind bewusst nicht enthalten.

Feingranularitätsentscheidung: **hybrid**. Passive Basiswerte, Collections, Spans und Compiler-Metadaten
sind auf Typebene freigegeben; dort wäre eine Memberliste überwiegend Compiler-Rauschen ohne zusätzliche
Sicherheitsaussage. Typen mit nennenswert gemischter Oberfläche sind member-kontrolliert: unter anderem
`System.Type`, `System.Reflection.MemberInfo`, `System.Uri`, `System.Convert`, `TimeProvider`,
`MemoryStream`, `BinaryPrimitives`, `Encoding`, `CultureInfo`, `SHA256`, `RuntimeHelpers` und
`ExcelReaderFactory`. Beispiel: `Uri` ist als passiver Wert zum Gateway-Übergabepunkt erlaubt, aber nur
Konstruktor und `AbsoluteUri`; schon `Uri.IsFile` ist ein Scanbefund. `Type.GetTypeFromHandle` und die
Typgleichheit sind compiler-/recordbedingt erlaubt, während die Reflection-Lookup- und Invoke-Verbote
unverändert greifen. Die Konsistenz zwischen Markierung und Memberinventar ist testassertiert.

Die Liste ist außerdem **exakt**, nicht nur ausreichend: `PositiveInventory_IsExactForLegitimateAdapterHull`
vergleicht die kuratierten Einträge mit den tatsächlich im Produktivadapter-Hull plus legitimer
Gateway-only-Probehülle beobachteten externen Typen in beiden Richtungen. Ungenutzte Bequemlichkeits-
einträge werden ebenso rot wie fehlende Freigaben. Die einzige explizit inventarisierte Konfigurationsdifferenz
sind drei compilererzeugte Debug-Annotationen (`DebuggerBrowsable*`, `DebuggerStepThrough`), die im
Release-Compileroutput nicht emittiert werden; sie bilden die dokumentierte Debug/Release-Union statt einer
stillen Hintertür. Dadurch ist jede künftige Erweiterung ein sichtbares, bewusstes Review-Ereignis und keine
stillschweigende Aufweichung.

### Schichtung mit den bisherigen Verboten

Die Runde-4-Verbote bleiben eine eigenständige Schicht: Reflection-Memberzugriff und -Invoke,
Expression-Tree-Kompilierung, dynamic/CallSites, Reflection.Emit/AssemblyLoadContext/DispatchProxy,
Unsafe/Marshal/MemoryMarshal/GCHandle/NativeMemory, NativeLibrary, P/Invoke und Prozessstart sind auch
dann Befunde, wenn der entsprechende Typ nicht ohnehin schon außerhalb der Positivliste läge. Diese
Schicht ist die Voraussetzung dafür, dass die statische Positivliste vollständig ist: Sie schließt die
bekannten dynamischen Umgehungskanäle, mit denen der eigentliche Zielmember erst zur Laufzeit erzeugt
oder benannt würde. Die Positivliste schließt umgekehrt die von der Negativliste prinzipiell nicht
erfassbaren synchron kompilierbaren Framework-Fassaden wie `XmlUrlResolver`.

### Regressionen und Nicht-Vakuum-Nachweise

- `XmlFacadeEgressHelperProbe` ist die kompilierte, niemals ausgeführte Endprüfungsprobe exakt in der
  beanstandeten Form `new XmlUrlResolver().GetEntity(uri, null, typeof(Stream))`.
  `Scan_DetectsXmlUrlResolverFrameworkFacadeWithoutSystemNetMetadata` erwartet den Positivlistenbefund
  und zugleich explizit **kein** `System.Net`-Finding; der Nachweis ist daher nicht vakuum durch die
  alte Netzwerkregel (`AdapterMetadataScanTests.cs:218-233`).
- `TransitiveXmlFacadeRootProbe` referenziert die gefährliche Fassade nur über einen eigenen Hilfetyp
  außerhalb des Adapter-Namespace. Der Test muss den Hilfetyp benennen und beweist damit die transitive
  Cross-Namespace-Hülle (`:235-245`).
- `IndirectSpiXmlFacadeAdapterProbe` implementiert die SPI nur über eine abgeleitete Schnittstelle und
  beweist die transitive Root-Erkennung plus Hull-Follow im echten `FindAdapterViolations`-Einstieg
  (`:247-258`).
- `MemberControlledUriProbe` beweist die Member-Ebene nicht nur als Konzept: `Uri.IsFile` auf dem
  ansonsten freigegebenen `Uri`-Typ ist ein expliziter `non-positive-list member`-Befund (`:260-270`).
- Alle bisherigen kompilierten Schmuggelproben bleiben bestehen und werden weiterhin erkannt:
  cross-file globaler HTTP-Alias, Prozessstart, P/Invoke, Reflection/Activator, assemblyweite
  HTTP-/NativeLibrary-/Reflection-Expression-/Unsafe-Marshal-/Ping-/Generik-/Attributproben.
- Der legitime Gateway-only-Adapter und die reale Produktivhülle scannen sauber; die Golden-Fixture
  und die komplette Produktivsuite bleiben unverändert grün. Es gibt damit keinen nachgewiesenen
  false positive der legitimen Adapter-Nutzung.

### Coverage-Instrumentierung als Scan-Kontamination

Der erste nach der Debug-/Release-Kalibrierung vollständig in die Testphase reichende CI-Coverage-Lauf zeigte eine zusätzliche, nicht quellcodebezogene Kontamination:
`dotnet test --collect:"XPlat Code Coverage"` lässt Coverlet vorübergehend einen Tracker mit Datei-,
Mutex- und Prozessbeendigungsinfrastruktur in die geladene Produktiv-DLL injizieren. Dieser Tracker ist
Testinfrastruktur, aber adaptererreichbare Metadaten, wenn die Scanwurzeln instrumentiert werden; die
Default-deny-Prüfung meldete ihn daher korrekt. Die Lösung ist keine Positivlistenaufweichung und keine
Coverlet-Sonderausnahme: Das Testprojekt kopiert den Compileroutput beim Build als `Fondslupe.Web.adapterscan`
unter einem Nicht-Moduldateinamen, den die Coverage-Instrumentierung nicht umschreibt. Der Architekturscan
liest dieses byte-identische, uninstrumentierte Compilerartefakt. Dadurch bleibt der Beweis auf dem
ausgelieferten Produktivoutput statt auf temporärem Testinstrumentations-IL; der exakte CI-Coverage-Lauf
(325/325) ist zugleich die Regression dieses Isolationsmechanismus.

### Pflichtenheft für künftige Positivlisten-Erweiterungen

1. Jede neue externe Type- oder Memberfreigabe muss einzeln in `PositiveExternalTypes` beziehungsweise
   `PositiveControlledMembers` stehen und einen kurzen fachlichen Grund tragen.
2. Der Exactness-Test muss weiterhin grün sein; ungenutzte Einträge werden entfernt statt „vorsorglich"
   akkumuliert.
3. Bei Typen mit gemischter Fähigkeit ist Member-Ebene der Default; Typeebene ist nur für nachweislich
   passive oder lokale In-memory-Oberflächen vertretbar.
4. Netzwerk-, Dateipfad-/Dateisystem-, Prozess-, Umgebungs-/Konfigurations-, Serialisierungs-,
   XML-Resolver-/Schema-/XSLT- und dynamische Ladeoberflächen sind für Adapter grundsätzlich nicht
   erweiterungsfähig, solange keine erneute Owner-Architekturentscheidung den Adapterzweck ändert.
5. Der Reviewer muss bei jeder Erweiterung prüfen, ob die Oberfläche selbst eine Fassade für Egress,
   Ressourcenauflösung oder dynamische Ausführung ist — nicht nur, ob ihr Namespace harmlos klingt.
6. Eine Positivlistenfreigabe einer Drittbibliotheks-API bleibt zusätzlich eine Dependency-Review-
   Entscheidung über deren Implementierung; sie ist kein Beweis der Bibliotheksinterna.

### Ehrliche verbleibende Grenzen

- Für unbeabsichtigte Fehler, Review-Lücken und die gezeigten kompilierbaren Umgehungen ist die
  Kombination statisch vollständig **innerhalb der eigenen adaptererreichbaren Metadatenhülle**: Jeder
  externe Typ muss positiv inventarisiert sein, und die dynamischen Kanäle, die eine Referenz zur
  Laufzeit verschwinden ließen, sind unabhängig verboten. Das ist stärker als die frühere best-effort-
  Negativliste, aber immer noch ein statischer Beweis der kompilierten Assembly.
- Ein vorsätzlich bösartiger Insider mit Schreibzugriff auf Produktcode **und** Scan/Positivliste kann
  beide Seiten mitaushebeln oder die Liste bewusst aufweichen. Das ist ein Governance-/Review-Problem,
  kein Scan-Problem; der Scan kann nur Manipulationen sichtbar und diffbar machen, nicht die Autorschaft
  des Repositories ersetzen.
- Der Scan prüft nicht transitiv den maschinellen oder reflektiven Interna-Code erlaubter externer
  Bibliotheken. ExcelDataReader und die BCL bleiben bewusst kuratierte Vertrauensgrenzen. Diese Grenze
  ist kleiner als zuvor, weil nur die benötigte API-Oberfläche freigegeben ist, aber sie ist nicht null.
- Die Positivliste gilt nicht assemblyweit für MVC, EF, Update- und UI-Code. Das ist keine Lücke des
  Adapterbeweises: Die Hülle ist adapterwurzelbasiert und umfasst alles von einem Adapter erreichbare
  eigene Verhalten, während der Rest der Assembly niemals Adaptercode wird, nur weil er in derselben
  Assembly liegt. Für diesen Rest bleiben die assemblyweiten Backstops in Kraft: keine Netzwerktypen
  außerhalb des einen Gateways mit wenigen passiven Inventarausnahmen, keine Prozessstarts, keine
  dynamische Lade-/Native-/Reflection-Umgehung und genau eine Gateway-Implementierung.
- Der Gateway selbst und die msTools-Update-Brücke nutzen legitim Netzwerk beziehungsweise eine externe
  Update-Bibliothek. Sie gehören nicht zur Adapterhülle und werden weiterhin durch ihre eigenen
  assemblyweiten least-privilege-Inventare begrenzt.

### Gesamtbewertung des fünften Korrekturdurchlaufs

AK 6.7 ist jetzt für die adaptererreichbare eigene Assemblyhülle als default-deny-Metadatenbeweis
implementiert: Der konkrete `XmlUrlResolver`-Gegenbeweis ist kompiliert regressionssicher erkannt,
die Cross-Namespace- und Compiler-Hüllenlücken sind geschlossen, die bisherigen Reflection-/Unsafe-
Verbote bleiben als Vollständigkeitsvoraussetzung erhalten, und die Positivliste ist exakt,
einzeln begründet und gegen false positives der legitimen Produktivnutzung verankert. Die ehrlich
verbleibenden Grenzen sind böswilliger Insider mit Scan-Schreibzugriff sowie die bewusst kuratierten
Externimplementierungen; beide sind oben benannt und werden nicht als scanbewiesen behauptet.

## Korrektur-Durchlauf 6: Scan-Implementierungsmängel der Positivliste (Verifikation Durchlauf 5)

Die Positivlisten-**Architektur** ist owner-entschieden und vom Verifizierer bestätigt; dieser
Durchlauf korrigiert ausschließlich die drei beanstandeten **Implementierungs**mängel des Scans
(`verification-schritt-6-positivliste.md`): generische Wurzelerkennung samt Exactness-Zirkularität,
lexikalisch vererbte Nested-Type-Sanktion und namens- statt signaturbasierte Memberkontrolle mit
den vier Einzelfundstellen.

### Mangel 1: Wurzelerkennung generischer Basisklassen und konkrete-Implementierungs-Kriterium

- `ResolveOwnType` (`AdapterMetadataScan.cs:528-557`) lehnte jede `TypeSpecification` ab. Eine
  Basisklasseninstanziierung wie `GenericBase<object>` ist im kompilierten IL genau eine
  `GenericInstanceType`; die Vererbungskette riss exakt dort, die konkrete Ableitung wurde nie
  Wurzel und niemals Teil der Hülle — der kompilierte XmlUrlResolver-Schmuggeladapter des
  Verifizierers passierte alle 22 Scan-Tests. Korrektur: die Auflösung verfolgt jetzt den
  **Elementtyp** (`reference.GetElementType()`), der bei generischen Instanzen die eigene generische
  Typdefinition benennt; die generischen Argumente bleiben über `ExpandTypeReference` unverändert
  Scan- und Hüllenoberfläche. Dieselbe Korrektur schließt generisch instanziierte abgeleitete
  Schnittstellen in `ImplementsInterfaceTransitively`.
- Das Wurzelkriterium ist jetzt das dokumentierte: `SelectAdapterRoots` (`:394-407`) akzeptiert
  ausschließlich **instantiierbare** Typen — keine Schnittstellen, keine abstrakten Klassen, keine
  offenen generischen Typdefinitionen. Abstrakte/offene Typen verlieren dadurch keine Abdeckung:
  Jede konkrete Ableitung ist selbst Wurzel, und ihre Basistyp-Metadatenkante zieht die abstrakte
  Definition in die gescannte Hülle. Eine saubere abstrakte Basis kann keine Scanabdeckung mehr
  vortäuschen, während die gefährliche konkrete Ableitung unsichtbar bleibt.
- **Entzirkularisierung der Exactness-Prüfung:** Der Exactness-Test benutzt notwendigerweise
  dieselbe Wurzel-/Hüllenkonstruktion wie der Scan und kann daher nie selbst der Vollständigkeits-
  beweis sein. Die strukturell unabhängige Kontrolle ist jetzt die Probe-Methode: kompilierte
  Adapterwurzel-Fixtures in allen Ableitungsformen (`AdapterRootShapeProbes.cs` — direkte SPI,
  nicht-generische abstrakte Basis, **generische Basisklasseninstanziierung** als exakte
  Prüferform, generisch instanziierte abgeleitete Schnittstelle), jede mit der XmlUrlResolver-
  Nutzlast. `AdapterScan_RecognizesEveryConcreteRootShapeButNeverAbstractOrOpenGenericTypes`
  erzwingt die Wurzelerkennung jeder Form direkt über die neue, schmale `FindAdapterRoots`-Fläche
  — ohne jede Hüllen-/Inventarlogik — und erzwingt zugleich, dass abstrakte und offen generische
  Typen **keine** Wurzeln sind. `AdapterScan_ScansEveryRootShapePayload` (Vier-Fälle-Theorie) und
  `AdapterScan_DetectsXmlEgressBehindGenericBaseClassInstantiation` erzwingen, dass die Nutzlast
  jeder Form im echten `FindAdapterViolations`-Einstieg gemeldet wird.
- **Empirischer Rot-Nachweis:** Mit temporär auf das Vorkorrekturverhalten zurückgesetztem
  `ResolveOwnType` scheitern beide Schlüsseltests (`AdapterScan_DetectsXmlEgressBehindGenericBaseClassInstantiation`,
  `AdapterScan_RecognizesEveryConcreteRootShape...`) tatsächlich rot — die Regressionstests sind
  nicht vakuum. Nach der Wiederherstellung sind alle 33 Scan-Tests wieder grün.

### Mangel 2: Nested-Type-Sanktionierung

`IsSanctioned` (`:801-832`) vererbte Sanktionen lexikalisch an alle äußeren Typen; ein
handgeschriebener Nested Type im Gateway passierte mit eigenem `HttpClient` Strict-Scan und
Netzbackstop. Lexikalisches Nesting ist keine Sicherheitsgrenze. Korrektur: Die Sanktion wird nur
noch an **compilererzeugte** Nested Types vererbt (CompilerGenerated-Attribut oder unsprechbarer
`<`-Name — State-Machines/Closures sind die Compiler-Absenkung des ohnehin sanktionierten
Methodenrumpfs); handgeschriebene Nested Types durchlaufen die Prüfung selbständig.
Regressionstest `Scan_DoesNotExtendSanctionToHandwrittenNestedTypes` mit der Prüfer-Probe
(`NestedSanctionGatewayProbe` + handgeschriebenem `HandwrittenNestedHttpProbe` mit eigenem
HttpClient): Vor der Korrektur null Verletzungen, jetzt `System.Net`-Befund am Nested Type —
und die Negativkontrolle beweist, dass die echte Async-State-Machine des sanktionierten Rumpfs
weiterhin sanktioniert bleibt (kein false positive des legitimen Gateway).

### Mangel 3: Signaturbasierte Memberkontrolle und die vier Einzelfundstellen

Die Memberkontrolle verglich nur `member.Name` und gab damit still alle gleichnamigen Überladungen
frei. Korrektur: `ControlledMemberKey` (`:1216-1227`) bildet den Schlüssel aus Name **und exakter
Parametertypliste**; `PositiveControlledMembers` (`:185-242`) führt jetzt Signaturschlüssel.
Einzelfundstellen-Entscheidungen:

1. **`SHA256.HashData(Stream)` — verboten.** Der Adapter hasht ausschließlich die bereits
   vollständig und größenbegrenzt im Speicher liegenden Gateway-Bytes; er braucht Stream-Hashing
   legitim nicht. Nur `HashData(System.Byte[])` ist freigegeben. Eine streamkonsumierende Hash-API
   ist eine IO-Fassade, deren Sicherheit allein am gelieferten Objekt hinge — genau die
   konditionale Fassade, die die Positivliste ausschließen soll. Regressionstest
   `Scan_DetectsSha256HashDataStreamOverload` mit kompilierter Probe.
2. **`Task<T>.ContinueWith` — verboten.** ``Task`1`` ist jetzt member-kontrolliert; freigegeben
   sind nur das compilerzwangsläufige `GetAwaiter()` und `ConfigureAwait(System.Boolean)`.
   Fire-and-forget-Continuation ist keine passive Parsing-Oberfläche und entsteht im await-basierten
   SPI-Vertrag legitim nie. Regressionstest `Scan_DetectsTaskContinueWithFireAndForget`.
3. **`IDisposable` — begründete Freigabe mit präziser Einschränkung.** Typelevel bleibt
   `IDisposable` freigegeben, weil In-memory-Parsing-Ressourcen und der ExcelDataReader-Vertrag
   Disposal legitim erfordern; das ist die dokumentierte Abwägung statt stiller Aufweichung. Das
   konkrete Gateway-Disposal ist dennoch geschlossen: `castclass`/`isinst` auf `System.IDisposable`
   ist im Adapter-Strict-Scan verboten (`:1061-1076`), weil Adapter empfangene Objekte niemals in
   fremdes Eigentum umtypisieren — `using` auf statisch typisierten Ressourcen kompiliert ohne
   Cast. Die Einschränkung ist wirksam, weil die einzige Gateway-Implementierung exakt
   `IIssuerEgressGateway` und `IDisposable` implementiert: Ein Cast auf irgendeine andere
   Schnittstelle scheitert zur Laufzeit, Reflection/Unsafe-Umwege sind unabhängig verboten.
   Ehrliches Residuum: Implementiert eine künftige Gateway-Implementierung zusätzliche
   Schnittstellen, muss diese Härtung erneut geprüft werden; Verfügbarkeitsangriffe über die
   legitime Gateway-Nutzung selbst bleiben Governance-/Policy-Grenze, kein Scangegenstand.
   Regressionstest `Scan_DetectsCastToIDisposableGatewayDisposal` mit der exakten Prüfer-Probe
   `gateway is IDisposable`.
4. **`Encoding.RegisterProvider` — verboten und aus dem Adapter entfernt.** Der prozessglobale
   Hook ist Composition-Root-Macht: Die Registrierung wanderte aus dem statischen Konstruktor des
   Adapters in `Program.cs` (Produktivpfad) beziehungsweise in einen `ModuleInitializer` des
   Testharness. `RegisterProvider` ist kein positives Mitglied mehr; die dadurch ungenutzten
   Inventareinträge `System.Text.CodePagesEncodingProvider` und `System.Text.EncodingProvider`
   sind entfernt (Exactness). `Encoding.GetString` ist nur noch in der verwalteten
   `(byte[], int, int)`-Überladung freigegeben — die pointerbasierte Überladung bleibt auch dann
   ausgeschlossen, falls unsafe je aktiviert würde. Regressionstest
   `Scan_DetectsEncodingRegisterProviderProcessGlobalHook`.

Das Positivinventar umfasst jetzt **84 Typoberflächen** und weiterhin **14 member-kontrollierte
Typen** (``Task`1`` neu, `CodePagesEncodingProvider` entfallen), letztere erstmals signaturgenau.

### Verifikationsstatus

| Prüfung | Ergebnis |
|---|---|
| `dotnet test` Debug | **336/336 bestanden** |
| `dotnet test` Release | **336/336 bestanden** |
| `dotnet test` Release `--collect:"XPlat Code Coverage"` (exakter CI-Modus) | **336/336 bestanden** |
| `npm run test:release` | **33/33 bestanden** |
| `dotnet format --verify-no-changes` | sauber |
| Rot-Nachweis Hauptbefund (revertiertes `ResolveOwnType`) | beide Schlüsseltests scheitern wie gefordert |

### Ehrlich aktualisierte Restgrenzen

- Die strict-subset- und Vertrauensgrenzen der Durchläufe 4/5 gelten unverändert (externe
  Implementierungen von BCL/ExcelDataReader, kein transitiver Maschinenscan, böswilliger Insider
  mit Scan-Schreibzugriff als Governance-Problem).
- Die Wurzelvollständigkeit ist jetzt probenbasiert für alle kompilierbaren eigenassemblyinternen
  Ableitungsformen erzwungen. Externe Zwischenbasen/-schnittstellen aus Drittbibliotheken bleiben
  Teil der dokumentierten Dependency-Vertrauensgrenze — ihre Typen würden ohne Positivlisteneintrag
  in der Hülle ohnehin auffallen, aber die externe Implementierung selbst bleibt kuratierte
  Vertrauensgrenze.
- Die `Stream`-Typelevel-Freigabe bleibt eine dokumentierte bedingte Fassade: Ihre Sicherheit beruht
  darauf, dass keine gefährliche Stream-Implementierung konstruierbar oder nachweislich in den
  Adapter gelangt — mit der Signaturschärfung ist die letzte bekannte streamkonsumierende
  Freigabe (`HashData(Stream)`) geschlossen.


## Korrektur-Durchlauf 7: Strukturelle Beseitigung der Scanumgehungen (Verifikation Durchlauf 6)

Die sechste Verifikation (`verification-schritt-6-scan.md`) wies zwei kritische, end-to-end
kompilierte Umgehungen nach: Die Nested-Type-Sanktion beruhte auf dem frei fälschbaren
`[CompilerGenerated]`-Attribut, und das `IDisposable`-Castverbot war über generische Typlöschung
(`unbox.any T` in einem generischen Casthelfer) zu umgehen. Dieser Durchlauf korrigiert beide
Befunde nicht durch eine weitere IL-Muster-Eskalation, sondern strukturell; zusätzlich sind die
fünf begrenzten Residuen 3–7 umgesetzt.

### Befund 1: `[CompilerGenerated]` ist keine Vertrauensmarke mehr

- `IsSanctioned` (`AdapterMetadataScan.cs:838-840`) ist auf den exakten Typnamen reduziert. Die
  Netzwerkfreigabe prüft in `CheckTypeReference` (`:1351-1354`) ausdrücklich nur noch
  `scannedType.FullName == HttpIssuerEgressGateway`; kein Nested Type erbt sie — unabhängig von
  Attributen, Namen oder lexikalischer Position.
- Für die nicht-netzwerkfähigen Composition-/Updater-Grenzen existiert nur noch
  `IsWithinSanctionedCompilerLowering` (`:844-874`). Es akzeptiert ausschließlich unspeakable
  Metadatennamen mit `<`, die handgeschriebenes C# nicht deklarieren kann. Das frei setzbare
  CompilerGenerated-Attribut wird an keiner Stelle mehr als Vertrauensentscheidung gelesen. Diese
  begrenzte Eigentumsübertragung gilt nicht für Netzwerk; sie dient nur den bestehenden
  Program-/Concrete-Gateway-/Updater-Boundary-Regeln.
- Noch wichtiger ist die Produktivänderung: `HttpIssuerEgressGateway` enthält überhaupt keine
  compilerabgesenkten Nested Types mehr. Die Implementierung verwendet bewusst kein async/await und
  keine Lambdas im Netzwerkpfad, sondern das synchrone `HttpClient.Send` plus synchrone, bounded
  Stream-Kopie (`HttpIssuerEgressGateway.cs:39-93`). Der Task-Vertrag der SPI bleibt unverändert;
  die bewusste Trade-off-Begründung steht im Code: Issuer-Retrieval ist niederfrequent und bereits
  semaphor-serialisiert, sodass die kleinste Scanangriffsfläche hier gegenüber zusätzlicher
  async-Compiler-Machinerie gewählt wurde. Der Regressionstest
  `ProductionGateway_ContainsNoNestedCompilerLoweringTypes` (`AdapterMetadataScanTests.cs:78-86`)
  macht jede Wiedereinführung von State-Machine-/Closure-Nested-Types im Gateway rot.
- Die Examiner-Probe ist in beiden relevanten Formen committed: `NestedSanctionGatewayProbe` trägt
  einen handgeschriebenen Nested Type **mit manuell gesetztem `[CompilerGenerated]`** und eigenem
  `HttpClient`; zusätzlich steht `AssemblyWideNestedGatewayForgeryProbe.cs` am exakten Produktiv-
  Metadatennamen `Fondslupe.Web.Adapters.HttpIssuerEgressGateway`. Die Tests
  `Scan_DetectsHandwrittenNestedHttpClientBehindForgedCompilerGeneratedAttribute` und
  `AssemblyWideScan_DetectsNestedGatewayHttpClientBehindForgedCompilerGeneratedAttribute`
  (`AdapterMetadataScanTests.cs:424-460`) verlangen den System.Net-/HttpClient-Befund ausdrücklich.
  Die alte Negativkontrolle einer legitimen Async-State-Machine im Gateway entfällt bewusst, weil
  das Produktiv-Gateway keine solche Machinerie mehr besitzen darf.

### Befund 2: Gateway-Disposal ist durch Objektgestalt unmöglich, nicht nur durch ein IL-Muster verboten

- Neu ist `IssuerEgressGatewayProxy` (`src/Fondslupe.Web/Adapters/IssuerEgressGatewayProxy.cs`):
  ein geschlossener, nicht-disposable Delegationsboundary-Typ, der ausschließlich
  `IIssuerEgressGateway` implementiert. Die Composition Root registriert das echte
  `HttpIssuerEgressGateway` als container-owned Singleton und gibt an Adapter ausschließlich den
  Proxy als `IIssuerEgressGateway` (`Program.cs:46-48`). Das reale Gateway bleibt im Besitz des
  Containers.
- Dadurch ist die generische Cast-Laundering-Kette tot, bevor IL-Muster überhaupt relevant werden:
  Weder `is`/`as`, direkte Casts noch ein generisch gelöschter `(T)value`-Cast können das Objekt,
  das ein Adapter tatsächlich erhält, in `IDisposable` oder `IAsyncDisposable` umtypisieren — der
  Laufzeittyp implementiert diese Schnittstellen schlicht nicht.
- `AdapterHostWireabilityTests` prüft jetzt sowohl die Verdrahtung als auch das Verhalten:
  `AdapterFacingGatewayProxy_CannotBeDisposedThroughAnyCastFormAndInnerGatewaySurvives`
  (`:63-88`) enthält ausdrücklich die generisch laundernde Castform des Verifizierers und beweist,
  dass das innere Gateway unbeschadet weiter aufrufbar ist. `IssuerEgressGatewayContract_NeverInheritsDisposalOwnership`
  (`:91-98`) ist die architektonische Invariante gegen eine künftige Änderung von
  `IIssuerEgressGateway : IDisposable/IAsyncDisposable` beziehungsweise gegen ein disposable Proxy.
- Die assemblyweite Gateway-Grenze erwartet jetzt genau zwei `IIssuerEgressGateway`-Implementierungen:
  die eine Netzwerkimplementierung und ihren nicht-disposable Adapter-Proxy
  (`AdapterMetadataScan.cs:332-344`). `AdapterArchitectureTests` verankert dieselbe Zweiteilung
  quellseitig (`ExactlyOneNetworkGatewayFilePlusOneNonDisposableProxyFileExists`).
- Die `castclass`/`isinst`-IDisposable-Regel bleibt als optionaler, dokumentierter Backstop erhalten
  (`AdapterMetadataScan.cs:1092-1105`). Sie ist nicht mehr die Sicherheitsgrenze und wird bewusst
  nicht in ein endloses Pattern-Matching gegen generische Typlöschung erweitert.

### Begrenzte Residuen 3–7

3. **Externe generische SPI-Basen:** `ResolveInheritanceType` (`AdapterMetadataScan.cs:484-515`)
   löst Vererbungskanten zur Wurzelerkennung auch über Assemblygrenzen auf. Die Hülle wird dadurch
   nicht assemblyübergreifend erweitert; der externe Typ wird nur gelesen, um festzustellen, ob die
   konkrete eigene Klasse die SPI erbt. Das neue Testprojekt `Fondslupe.ExternalSpiBaseFixture`
   trägt die externe generische Basisklasse; `ExternalBaseRootProbe` ist committed und wird als
   Wurzel erkannt und gescannt.
4. **Vollständige CLR-Membersignatur:** `ControlledMemberKey` (`:1245-1265`) enthält jetzt Name,
   generische Arität, Parametertypen **und Rückgabetyp** und normalisiert generische Instanzen über
   `GetElementMethod()` auf ihre Definition. Sämtliche `PositiveControlledMembers`-Einträge nutzen
   dieses Format. `Scan_MemberSignatureEvidenceIncludesGenericArityAndReturnType` erzwingt die
   generische Signatur am Beispiel ``Array.AsReadOnly`1``.
5. **Schnittstelleninvariante:** siehe oben — `IssuerEgressGatewayContract_NeverInheritsDisposalOwnership`.
6. **Tiefe generische Ketten:** Die zuvor nur im temporären Prüferharness gezeigten Ketten sind in
   `AdapterRootShapeProbes.cs` committed: mehrstufige generische Basisklassen, vier generische
   Zwischenebenen, generische Interface-Ketten, Mischformen, geschachtelte generische Basen sowie
   nicht-generische Zwischenklassen. Jede konkrete Wurzel trägt ihre eigene XmlUrlResolver-Nutzlast
   und wird in der erweiterten `AdapterScan_ScansEveryRootShapePayload`-Theorie gescannt.
7. **Bedingte `Stream`-Fassade:** unverändert als Restgrenze dokumentiert; die konkrete
   Disposal-Umgehung ist jetzt strukturell geschlossen, die Abstraktion selbst bleibt eine bewusst
   kuratierte In-memory-Fassade.

### Verifikationsstatus

| Prüfung | Ergebnis |
|---|---|
| `dotnet test` Debug | **349/349 bestanden** |
| `dotnet test` Release | **349/349 bestanden** |
| `dotnet test` Release `--collect:"XPlat Code Coverage"` (exakter CI-Modus) | **349/349 bestanden** |
| `npm run test:release` | **33/33 bestanden** |
| `dotnet format --verify-no-changes` | sauber |
| `git diff --check` | sauber |

### Ehrlich aktualisierte Restgrenzen

- Unspeakable `<`-Namen sind eine Compiler-/Sprachgrenze für geschriebenen C#-Code, keine
  kryptografische Herkunftsmarke. Sie werden nur noch für die nicht-netzwerkfähigen Composition- und
  Updater-Boundaries benutzt; die Netzwerkgrenze vertraut ihnen nicht. Post-Build-IL-Manipulation
  oder ein Insider mit Schreibzugriff auf Scan und Buildpipeline bleiben ausdrücklich
  Governance-/Supply-Chain-Grenzen.
- Externe Vererbungsauflösung verbessert die Wurzelerkennung, macht externe Implementierungen aber
  nicht trustless: BCL, ExcelDataReader und eine externe Basisklassenassembly bleiben kuratierte
  Dependency-Vertrauensgrenzen. Der Scan beweist weiterhin die kompilierte eigene Assemblyhülle,
  nicht transitive Maschineninterna erlaubter Bibliotheken.
- Der synchrone Netzwerkpfad des Gateways ist eine bewusste least-surface-Entscheidung für einen
  niederfrequenten, semaphor-serialisierten Batchabruf. Er darf nicht als allgemeine Empfehlung für
  hochfrequente IO gelesen werden; wenn das Laufzeitprofil je async werden muss, ist die Scanarchitektur
  erneut zu entscheiden, statt implizit Nested-Type-Sanktionen wiederzueröffnen.
- `Stream` bleibt eine bedingte Fassade. Die Positivliste begrenzt bekannte Konsumenten; sie macht
  die Abstraktion nicht inhärent sicher.

## Abschluss-Durchlauf (Owner-Entscheidung 2026-01): fail-closed Auflösung, Gateway-Entscheidung, AK-6.7-Amendment

Die Endrunde (`verification-schritt-6-endrunde.md`, Durchlauf 7) bestätigte die Durchlauf-7-Korrekturen
auf ihren unmittelbaren Pfaden und registrierte drei verbleibende Punkte. Der Owner entschied den
Abschluss: Der Composition-Root-Befund ist **kein Produktbefund** — ein bösartiger Umbau der
Vertrauenswurzel ist Reviewsache, keine Scan-Aufgabe (logische Zirkularität: wer die Vertrauenswurzel
kontrolliert, kontrolliert jede auf ihr aufbauende Kontrolle). AK 6.7 wurde per Plan-Amendment
(project-plan.md, Amendment 2026-01) ehrlich als Regressionsschutz der Adapterzone gegen Unfälle und
einfache Umgehungen gefasst. Die beiden bounded technischen Residuen wurden korrigiert beziehungsweise
entschieden:

### 1. Scan-Auflösung jetzt hermetisch und fail-closed

Die externe Vererbungsauflösung hing implizit am Arbeitsverzeichnis des Harness — Mono.Cecils
`BaseAssemblyResolver` sucht in `.`/`bin` und fällt auf die Trusted-Platform-Assembly-Liste des
laufenden Prozesses zurück, die auch die Harness-eigenen Anwendungsassemblys enthält. Genau deshalb
fehlte `ExternalBaseRootProbe` im unabhängigen Endrunden-Harness, solange das Arbeitsverzeichnis nicht
das Assembly-Verzeichnis war — und der Auflösungsfehler blieb still. Korrigiert:

- `HermeticAssemblyResolver` (`AdapterMetadataScan.cs`): ausschließlich das Verzeichnis der gescannten
  Assembly plus die Shared-Framework-Verzeichnisse der laufenden Laufzeit (über TPA abzüglich des
  Harness-Anwendungsverzeichnisses bestimmt). Kein Arbeitsverzeichnis, kein TPA-/GAC-Fallback.
- `ResolveInheritanceType` wirft bei nicht auflösbarer Vererbungskette eine
  `AdapterScanResolutionException` mit klarer Meldung (Referenz, Scope, Begründung) — eine
  abgeschnittene Kette ist ein Scan-Fehler, niemals eine still übersprungene Kante.
- Resolver-Lebenszeit an den Scan gebunden (`HermeticScanTarget`), damit zwischengelagerte
  Abhängigkeitsassemblys keine Dateilocks halten.
- Regressionstests: `Scan_ResolvesExternalInheritanceFromScannedAssemblyDirectory` (vollständige
  isolierte Kopie scannt identisch, externe Wurzel erkannt) und
  `Scan_FailsClosedWithClearErrorWhenInheritanceDependencyIsUnresolvable` (Kopie ohne die externe
  Fixture-Assembly erzeugt exakt die Endrunden-Harness-Situation und muss fail-closed scheitern).

### 2. Synchrone Gateway-Bauweise: begründet beibehalten (Option b)

Die async-Alternative wurde erneut geprüft: Das ursprüngliche Motiv der Versynchronisierung
(Nested-Type-Vermeidung) trägt zwar inzwischen anders — der Scan scannt alle Typen und Nested Types
erben keine Sanktion —, aber ein async Gateway **erzeugt** zwingend Compiler-Lowering mit
Netzreferenzen, das nur über die Wiedereröffnung der Sanktionsvererbung an Unspeakable-`<`-Lowering
des Gateways durch den Scan käme. Das ist genau der Vertrauenstransfer, dessen Fälschungshärtung die
Runden 5–7 kostete. Demgegenüber ist die Blocking-Fläche bounded: semaphor-serialisiert maximal ein
Abruf gleichzeitig, 60-Sekunden-Timeout, Cancellation vor jedem 80-KiB-Block, 32-MiB-Kappung,
niederfrequente Einzelabrufe — realistisch null bis zwei blockierte Threads, keine Deadlockfläche
(genuin synchron end-to-end). Decision Record direkt in `HttpIssuerEgressGateway.cs` dokumentiert.

### Verifikationsstatus

| Prüfung | Ergebnis |
|---|---|
| `dotnet test` Debug | **351/351 bestanden** |
| `dotnet test` Release | **351/351 bestanden** |
| `dotnet test` Release `--collect:"XPlat Code Coverage"` (exakter CI-Modus) | **351/351 bestanden** |
| `npm run test:release` | **33/33 bestanden** |
| `dotnet format --verify-no-changes` | sauber |

Der projektseitige Gesamtabschluss mit dem Endstand aller AKs liegt in
`docs/projects/task/.../acceptance-schritt-6-final.md`.
