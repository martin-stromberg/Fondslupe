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
