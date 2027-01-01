# Gesamtabschluss — Schritt 6: Adapter-SPI und HSBC-Verifikationsadapter

**Datum:** 2026-01. **Grundlage:** Owner-Entscheidung nach sieben unabhängigen Prüfrunden — Option (a): AK 6.7 wird per Plan-Amendment ehrlich gefasst, zwei bounded Mini-Fixes (fail-closed Scan-Auflösung, begründete Gateway-Entscheidung), danach Abschluss. Der Owner hat ausdrücklich festgehalten, dass der in der Endrunde verbliebene Composition-Root-„Umgehungsbefund" **kein Produktbefund** ist: Ein bösartiger Umbau der Vertrauenswurzel ist Reviewsache, keine Scan-Aufgabe.

## Endstand der Akzeptanzkriterien

| AK | Endstand | Grundlage |
|---|---|---|
| 6.1 Emittentenerkennung/Auswahl, unbekannte Emittenten ohne Schätzung | **erfüllt** | in allen Durchläufen unbeanstandet; Adapter-Auswahl explizit, unbekannte Emittenten kontrolliert als nicht unterstützt |
| 6.2 Vollständige Normalisierung der Golden-Fixture, keine erfundenen Felder | **erfüllt** | Golden-Fixture unabhängig mit Python/xlrd geprüft: 1290/1290 Positionen exakt, reihenfolgenstabil; Fixture-Bereinigung zweifach unabhängig reproduziert; Golden-Hash `036d526b…` unverändert |
| 6.3 Beschädigte/veränderte Fixtures scheitern kontrolliert statt Teilschätzung | **erfüllt** | ab Durchlauf 4 bestätigt und seitdem stabil: Offset-Framing-/Random-Access-Diskrepanz (sequenzieller Guard vs. BOUNDSHEET-Offset-Leseart von ExcelDataReader) geschlossen, High-DWORD-Streamgrößen vor 32-bit-Truncation verworfen, DIFAT-Amplifikation fail-closed begrenzt, OLE-Duplikatbaum-Semantik fail-closed, FORMULA-/Fehlerzellen-Typmatrix fail-closed; alle 22 Mutationsfixtures kontrolliert verworfen; die eigene Coverage-/Offset-Angriffe des Prüfers erzeugten keinen FORMULA-Import mehr |
| 6.4 Nur notwendige Abrufe pro ISIN, keine Massenparallellität | **erfüllt** | semaphor-serialisiertes Gateway, keine Listen-Scans; unbeanstandet |
| 6.5 Quelle, Quellen-URL, Quell-Stichtag nachvollziehbar | **erfüllt** | in Selbstbeschreibung und jedem normalisierten Ergebnis; unbeanstandet |
| 6.6 Kopflose Einbindung mit Gateway-Testdouble | **erfüllt** | lokaler Einbindungsnachweis vorhanden; reale Ausführung ist ausdrücklich Schritt-7-/externer Restnachweis und keine Schritt-6-Abschlussbedingung |
| 6.7 Scanbasierter Architekturtest | **erfüllt unter der amenderierten Fassung (Amendment 2026-01, Owner-Entscheidung)** | der Scan ist beweisbarer Regressionsschutz der Adapterzone gegen Unfälle und einfache Umgehungen: default-deny-Positivliste mit signaturgenauer Memberkontrolle, transitive Hülle inklusive Compiler-Machinerie und externer Vererbungsketten, fail-closed bei nicht auflösbaren Referenzen, Reflection-/Unsafe-/P/Invoke-/Prozess-/Lade-Verbote, strukturelle Gateway-Isolation per nicht-disposable Proxy. Die Vertrauensbasis (Composition Root, Scan-Implementierung und ihre Tests, DI-Verdrahtung) wird durch Review geschützt — logische Zirkularität: wer die Vertrauenswurzel kontrolliert, kontrolliert alles; das ist keine Scan-Aufgabe |
| 6.8 Community-Referenz dokumentiert geprüft | **erfüllt** | inklusive externer Komponente: der Prüfer hat die Community-Referenz in Durchlauf 3 selbst live gelesen (MIT-Lizenz, kein HSBC-Adapter) und die dokumentierten Übernahme-/Nichtübernahmegründe als zutreffend bestätigt — keine ungeprüfte Abhängigkeit entstanden |

## Die sieben Prüfrunden in chronologischer Würdigung

1. **Durchlauf 1 (`acceptance-schritt-6.1.md`):** Kernsubstanz stark (Golden-Vergleich 1290/1290 exakt), aber Orchestrierungs-Gate verletzt, stille Datenverluste bei Typmutationen, Scan ohne Beweiskraft.
2. **Durchlauf 2 (`acceptance-schritt-6.2.md`):** Typmutationen fail-closed korrigiert; verbleibend Fehlerzellen-`null`-Verluste, Scan-Umgehung per Alias/Cross-File-Indirektion, steps.md-Synchronisation.
3. **Durchlauf 3 (`acceptance-schritt-6.3.md`):** FORMULA-Impersonation über doppelten OLE-Verzeichniseintrag, DIFAT-Speicher-Amplifikation, Scan nicht assemblyweit tragend — Rundenbegrenzung erreicht, Blockade registriert.
4. **Durchlauf 4 (`verification-schritt-6-final.md`, owner-autorisierte Korrektur):** BIFF-/OLE-Härtung in der geprüften Tiefe als real bestätigt (Random-Access-Probe, High-DWORD, DIFAT-Kappen); verblieben: `XmlUrlResolver` als frameworkvermittelte Egress-Fassade ohne `System.Net`-Metadaten — Anlass für den default-deny-Architekturwechsel des Scans.
5. **Durchlauf 5 (Korrekturrunde Positivliste/Hülle):** default-deny-Positivliste etabliert; der Prüfer wies generische-Basisklassen-Unsichtbarkeit der Wurzelerkennung, signaturlose Memberkontrolle (`SHA256.HashData(Stream)`, `Task.ContinueWith`, `Encoding.RegisterProvider`) und fehlende transitive Hülle nach — Grundlage der De-Zirkularisierung durch kompilierte Root-Shape-Fixtures.
6. **Durchlauf 6 (`verification-schritt-6-scan.md`):** Wurzelkorrektur und Signaturproben bestätigt; zwei neue Umgehungen: frei fälschbares `[CompilerGenerated]` als Vertrauensmarke und generische `unbox.any`-Typlöschung des `IDisposable`-Cast-Verbots.
7. **Durchlauf 7 / Endrunde (`verification-schritt-6-endrunde.md`):** Attributfälschung wirksam beseitigt (bestätigt), Proxy-Objektgestalt auf dem kanonischen Pfad korrekt (bestätigt), tiefe und externe Wurzeln erkannt, sämtliche Regressionen grün. Verblieben: der `object`-Kanal aus der privilegierten Composition Root — vom Owner als **Reviewsache, nicht Scan-Aufgabe** entschieden (logische Zirkularität der Vertrauenswurzel) — sowie zwei bounded Residuen: stille Auflösungsfehler der externen Vererbungsauflösung und die unbewertete synchrone Gateway-Bauweise.

## Abschlusskorrekturen dieser Runde (bounded Mini-Fixes)

### 1. Fail-closed Scan-Auflösung (Endrunden-Residuum 2)

Die externe Assembly-Auflösung der Wurzelerkennung hing implizit vom Arbeitsverzeichnis des ausführenden Harness ab (Mono.Cecil sucht standardmäßig in `.`/`bin` und in der Trusted-Platform-Assembly-Liste des laufenden Prozesses — inklusive der Harness-eigenen Anwendungsassemblys) und übersprang nicht auflösbare Vererbungskanten still. Korrigiert in `tests/Fondslupe.Tests/Adapters/AdapterMetadataScan.cs`:

- **Hermetische Auflösung:** ein vollständig eigener `HermeticAssemblyResolver` kennt ausschließlich das Verzeichnis der gescannten Assembly plus die Shared-Framework-Verzeichnisse der laufenden Laufzeit (framework-dependent artifacts lösen Framework-Referenzen legitim dort auf). Weder Arbeitsverzeichnis noch Harness-Anwendungsverzeichnis noch TPA-Fallback sind Auflösungseingänge — dasselbe Artefakt scannt aus jedem Arbeitsverzeichnis identisch.
- **Fail-closed:** eine nicht auflösbare Vererbungsketten-Referenz ist ein Scan-**Fehler** (`AdapterScanResolutionException`) mit klarer Meldung inklusive Referenz und Scope — niemals eine still übersprungene Kante, denn an einer abgeschnittenen Kette kann die Scan nicht entscheiden, ob ein konkreter Typ die Adapter-SPI erbt.
- **Kalibrierung:** Framework-Referenzen (`System.Private.CoreLib`/`System.Runtime` etc.) lösen über die Shared-Framework-Verzeichnisse in allen Build-Modi auf — verifiziert in Debug, Release und Release+Coverage (je 351/351). Eigene und Dritt-Abhängigkeiten müssen neben der gescannten Assembly liegen; genau das ist die gewünschte fail-closed-Semantik für unvollständige Scan-Ziele.
- **Regressionstests:** `Scan_ResolvesExternalInheritanceFromScannedAssemblyDirectory` (vollständige isolierte Kopie scannt identisch, externe Wurzel erkannt) und `Scan_FailsClosedWithClearErrorWhenInheritanceDependencyIsUnresolvable` (Kopie ohne die externe SPI-Basis-Fixture-Assembly erzeugt den fail-closed-Fehler mit benannter Referenz) — die exakte Harness-Situation der Endrunde.
- Resolver-Lebenszeit an den Scan gebunden (Dateilocks werden freigegeben).

### 2. Synchrone Gateway-Bauweise — begründete Entscheidung: synchron bleibt (Option b)

Prüfungsgegenstand war das Threadstarvation-Potenzial des synchronen `HttpClient.Send`. Entscheidung mit sauberer Abwägung, als Decision Record direkt in `HttpIssuerEgressGateway.cs` dokumentiert:

- **Warum nicht async:** async/await würde die Netzimplementierung in compiler-generierte Nested-State-Machine-Typen absenken. Diese können den Scan nur passieren, wenn sie die Netzwerksanktion des Gateways über den Unspeakable-Name-Compiler-Lowering-Mechanismus **erben** — exakt der Vertrauenstransfer, dessen Fälschungshärtung die Korrekturrunden 5–7 gekostet hat. Für die eine sicherheitskritischste Klasse des Systems würde async die Scan-Vertrauensfläche dauerhaft wieder verbreitern — zugunsten einer Skalierbarkeit, die dieses Design nie nutzt.
- **Warum synchron tragbar ist:** die Parallelität ist ohnehin semaphor-serialisiert — maximal **ein** Netzabruf gleichzeitig, zeitlich hart begrenzt durch das 60-Sekunden-Timeout mit Cancellation vor jedem 80-KiB-Leseblock und die 32-MiB-Antwortkappung. Emittentenabrufe sind niederfrequent (Einzel-ISIN-Lazy-Abruf und Batch-Erneuerung, AK 6.4 verbietet Massenparallellität); realistisch blockieren null bis zwei Threads, nie unbeschränkt. Eine klassische sync-over-async-Deadlockfläche existiert nicht, weil die Implementierung end-to-end genuin synchron ist.
- **Konsequenz:** die Entscheidung ist eine dokumentierte, bounded Betriebsresiduenentscheidung. Sollte das Laufzeitprofil je hochfrequent werden, ist die Scanarchitektur erneut zu entscheiden, statt implizit Nested-Type-Sanktionen wiederzueröffnen — genau diese Warnung steht im Decision Record.

## Verifikationsstatus des Abschlussstands

| Prüfung | Ergebnis |
|---|---|
| `dotnet test` Debug | **351/351 bestanden** |
| `dotnet test` Release | **351/351 bestanden** |
| `dotnet test` Release `--collect:"XPlat Code Coverage"` (exakter CI-Modus) | **351/351 bestanden** |
| `npm run test:release` | **33/33 bestanden** |
| `dotnet format --verify-no-changes` | sauber |

## Ehrliche Restgrenzen des Abschlusses (unverändert aus der Endrunde, soweit nicht oben aufgelöst)

1. Die Vertrauenswurzel (Composition Root, Scan-Implementierung/-Tests, Positivliste, DI-Verdrahtung) ist Reviewsache; typgelöschte Übergaben aus der privilegierten Komposition erzeugen Positivlisten-/Diff-Prüfereignisse statt automatisierter Unmöglichkeitsbeweise (Owner-entschieden, logische Zirkularität).
2. Der synchrone Gateway-Pfad ist die oben begründete, bounded Betriebsresiduenentscheidung.
3. `Stream` bleibt eine bedingte In-memory-Fassade; die Positivliste macht die Abstraktion nicht inhärent sicher.
4. BCL, ExcelDataReader und externe Basisassemblys bleiben kuratierte Dependency-Vertrauensgrenzen; ihre Interna sind nicht scanbewiesen.
5. Post-Build-IL-Manipulation, böswillige Buildpipeline und Insider mit Scan-/Positivlisten-Schreibzugriff bleiben Governance-/Supply-Chain-Grenzen.
6. Die statische Hülle begrenzt die API-Oberfläche, nicht jede zeitliche Aufrufmenge innerhalb eines legitimen Abrufs.
7. Externer Restnachweis bleibt registriert: die reale HSBC-Einzelverifikation auf der Testinstanz nach dem Owner-Merge (`pending-verification.md`, AK 6.6).
