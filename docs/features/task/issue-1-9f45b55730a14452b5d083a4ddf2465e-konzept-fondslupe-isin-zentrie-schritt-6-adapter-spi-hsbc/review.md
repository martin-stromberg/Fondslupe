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
