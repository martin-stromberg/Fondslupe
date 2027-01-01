# Abnahmeprüfung – Entwicklungsschritt 6, zweiter Durchlauf

## Gesamturteil

**Abweichungen gefunden**

Der zweite Durchlauf bestätigt erhebliche Verbesserungen: Die exakte Durchlauf-1-Mutation einer numerisch typisierten ISIN-Zelle scheitert jetzt kontrolliert, die Golden-Fixture wird weiterhin vollständig und exakt mit allen 1290 Positionen normalisiert, die neuen Ein-Zell-Mutationsfixtures sind zellweise sauber abgeleitet, zwei vollständige Coverage-Läufe im selben verschmutzten Arbeitsbaum bestehen jeweils 270/270, und die externe HSBC-Verifikation bleibt korrekt als offener Restnachweis registriert.

Die Abnahme ist dennoch nicht sauber. Erstens erzeugen echte Excel-Fehlerzellen (`#N/A`) in den optionalen Feldern ISIN oder Land weiterhin still `null` und werden erfolgreich importiert; eine unberechnete Formel in der ISIN-Zelle zeigt denselben Datenverlust. Zweitens ist der verbreiterte Architekturscan weiterhin keine ausreichende Beweisführung für AK 6.7: Ich habe eine kompilierbare, direkte Netz-/Prozess-Umgehung in temporäre Adapter-/Aliasdateien injiziert und sowohl den Architekturscan als auch den repo-weiten Netzwerk-Guard grün gesehen. Drittens ist die Orchestrierung nur halb synchron: Das GitHub-Project steht inzwischen korrekt auf `In Arbeit` und verweist auf PR #11, `steps.md` zeigt Schritt 6 aber weiterhin als `Offen`.

## unbewiesen

- **Reale HSBC-Einzelverifikation:** weiterhin extern unbewiesen und korrekt als `offen` in `docs/projects/task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie/pending-verification.md:24` registriert. Erst dieser Nachweis kann Erreichbarkeit, Bot-Schutz-Lage, reales HTTP-Verhalten, genau einen realen Abruf und Stichtagsfrische auf der Testinstanz beurteilen.
- **Live-Herkunft der Golden-Fixture:** Hash, Bytezahl, Provenienz-JSON und interne XLS-Struktur stimmen. Die Provenienz ist dennoch eine selbst erstellte Beschreibung; sie beweist nicht eigenständig, dass HSBC genau diese Bytes ausgeliefert hat. Ich habe bewusst keinen zusätzlichen Live-Zugriff ausgeführt, weil der reale Nachweis extern zurückgestellt ist.
- **Behavioral-Nachweis der produktiven Gateway-Serialisierung und 32-MiB-Grenze:** `SemaphoreSlim`, Redirect-Verbot, HTTPS-/Userinfo-Prüfung und Größenbegrenzung sind in `src/Fondslupe.Web/Adapters/HttpIssuerEgressGateway.cs` sichtbar, aber weiterhin nicht behavioral gegen einen echten HTTP-Endpunkt getestet. Der adapterseitige Einmalabruf ist dagegen behavioral bewiesen.

## Abweichungen

| # | Schwere | Bereich | Befund |
|---|---|---|---|
| 1 | **mittel** | AK 6.3 / Excel-Fehlerzellen und unberechnete Formeln | Die Typmatrix deckt numerische, boolesche und datumstypisierte Schlüsselzellen ab, aber keine Excel-Fehlerwerte. Ich habe reale BIFF-`.xls`-Dateien über LibreOffice aus XLSX-Vorlagen erzeugt; `xlrd` zeigt die injizierten Zellen eindeutig als Fehlerzellen (`ctype 5`, Fehlerwert 42 = `#N/A`). Der Produktivadapter importiert `#N/A` in der ersten ISIN-Zelle mit **1290 Positionen erfolgreich** und setzt die Apple-ISIN auf `null`; `#N/A` in der Länderzelle importiert ebenso erfolgreich mit `Country = null`. `#N/A` in Name oder Gewicht scheitert nur indirekt kontrolliert, weil diese Felder Pflichtfelder beziehungsweise numerisch sein müssen. Zusätzlich importiert eine von xlwt erzeugte unberechnete Formel in der ISIN-Zelle die Apple-Zeile mit `Isin = null`. Ursache ist `ReadOptionalTextCell` in `src/Fondslupe.Web/Adapters/HsbcHoldingsAdapter.cs:285-303`: Jeder von `GetValue` als `null` gelieferte Zellzustand wird als legitim leer interpretiert (`:287-295`), ohne Fehlerzelle, unberechnete Formel und echte Leere zu unterscheiden. Das ist derselbe stille Datenverlust in einem Schlüsselfeld, den die Korrektur für numerische Zellen beseitigen sollte. |
| 2 | **mittel** | AK 6.7 / weiterhin unzureichende Scan-Beweiskraft | Der Scan ist deutlich besser, aber immer noch eine umgehbare Textheuristik. Ich habe temporär eine kompilierbare Probe aus zwei Dateien in den Produktivbaum injiziert: eine globale Aliasdatei außerhalb `Adapters` mit einem Alias auf den HTTP-Client-Typ und eine Adapterdatei, die über `new Hc()` direkt HTTP ausführt, zusätzlich `new Process { ... }; p.Start()` mit zeichenweise zusammengesetztem Download-Kommando sowie eine WinHTTP-P/Invoke-Signatur enthielt. Die gefilterte Ausführung der Architektur- und Netzwerk-Guard-Tests endete mit **28/28 bestanden, Exit 0**. Die Dateien wurden danach vollständig entfernt; der Baum ist wieder sauber. Der Alias ist in der Adapterdatei textuell unsichtbar, und die Aliasdeklaration außerhalb des Adapterverzeichnisses wird vom Adapterscan nicht gelesen; der repo-weite Guard erkennt sie ebenfalls nicht, weil seine Muster in `tests/Fondslupe.Tests/Conventions/NetworkUsageGuardTests.cs:10-28` nur ausgewählte contiguous Strings enthalten. Zusätzlich findet der Scanner in meinen direkten Proben keine Treffer für Flurl-/RestSharp-Formen (sofern solche Pakete je referenziert würden), `dynamic`-Wrapper-Aufrufe, komponierte `new Process`/`p.Start`-Prozess-Egress-Formen oder WinHTTP-P/Invoke. Vollqualifizierte Clients, lokale Aliase, using static, rohe Sockets, whitespace-obfuskierte Formen und `Type.GetType` werden dagegen erkannt; `ModernHttpClient` wird nur zufällig über den enthaltenen Teilstring erkannt. |
| 3 | **niedrig** | Projektübergreifender Schritt-Gate / Synchronisation | Das GitHub-Project wurde tatsächlich nachgezogen: Das Item „Schritt 6: Adapter-SPI und HSBC-Verifikationsadapter“ steht auf `In Arbeit` und der Itemtext verweist konkret auf PR #11. `steps.md` steht aber weiterhin auf `Offen` (`docs/projects/task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie/steps.md:12`). Der Plan verlangt Status synchron zu `steps.md` und dem Project (`project-plan.md:396`). Die Durchlauf-1-Abweichung ist daher nur halb behoben. |

## unbekannt / Restrisiken und Grenzen

- **Semantische Positionsmanipulationen werden weiterhin nur aggregat erkannt.** Meine wiederholte Mutation mit negativem Aktiengewicht bei ausgeglichener Summe importiert 1290 Positionen; eine aufgeteilte Apple-Duplikatzeile importiert 1291 Positionen bei unveränderter Summe. Das ist nicht eindeutig ein AK-Verstoß: Das Original selbst enthält negative Cash-/Abrechnungspositionen, und mehrere Zeilen zur selben ISIN können in realen Bestandsdateien legitim sein. Es bleibt aber ein Datenwahrheitsrestrisiko.
- **Erstimport-Vollständigkeit ist weiterhin nicht beweisbar.** Löschen der letzten Nullgewicht-Zeile oder der kleinsten Nichtnull-Zeile erzeugt jeweils einen importierbaren Snapshot mit 1289 Positionen. Die 50-%-Zeilenbaseline existiert erst nach einem ersten akzeptierten Snapshot.
- **Zusätzliche trailing Spalten werden weiterhin akzeptiert.** Die neunte Spalte meiner Regression importiert unverändert 1290 Positionen. Das ist als Abwärtskompatibilität dokumentiert, aber keine strikte Strukturverwerfung.
- **Formeln mit korrektem Cached Value werden wie Werte importiert.** LibreOffice-erzeugte Formelzellen für ISIN und Gewicht mit berechnetem Ergebnis importieren normal. Das ist fachlich vertretbar, weil XLS-Formelzellen ihren Ergebniswert mitliefern; es ist aber nicht dasselbe binäre Speicherformat wie eine reine Wertzelle. Die gefährliche Variante ist die unberechnete/fehlerhafte Formel beziehungsweise Fehlerzelle aus Abweichung 1.
- **Unformatierte Excel-Serienzahl als Stichtag wird akzeptiert.** Ich halte das nicht für einen Defekt: BIFF-Datumswerte sind numerische Serien plus Zahlenformat; das Feldlabel `Date` disambiguiert die Serienzahl. Ein Textdatum wird dagegen korrekt verworfen.
- **Roh-SHA-256 geht weiterhin nicht in die Persistenz ein.** `NormalizedAdapterSnapshot` enthält Rohformat, Bytezahl und SHA-256 (`HsbcHoldingsAdapter.cs:100-112`), doch `IssuerAdapterRetrievalService` übernimmt diese Werte nicht in `SnapshotImport` (`IssuerAdapterRetrievalService.cs:108-119`). Die persistierte `ContentHash`-Semantik ist eine andere. AK 6.5 verlangt das nicht ausdrücklich; die forensische Rohdatenkette bleibt dadurch aber schwächer.
- **Die Fixture war zum Aufzeichnungszeitpunkt fachlich alt.** Stichtag 2026-12-09, Aufzeichnung 2026-12-31. Der erfolgreiche Import ist nur mit kontrollierter Zeit innerhalb der 10-Tage-Frist bewiesen; bei Aufzeichnungszeit wird er korrekt als `reference-date-too-old` verworfen.

## Prüfstand und Standardnachweise

Geprüft wurde der tatsächliche PR-#11-Head `ae39d4419e84f09989f1a4a0f18bd10c6997eb7c` in einem eigenen, temporären detached Worktree. Merge-Base zum Projektintegrationsbranch ist `465c188815ca09a9fd4b0d1913fd8cd4275121a2`; der Projektintegrationsbranch selbst ist zwischenzeitlich nur um den archivierten Durchlauf-1-Bericht fortgeschritten. Der Diff zum Merge-Base umfasst 50 Dateien mit 2630 Einfügungen und 9 Löschungen; `git diff --check` war sauber.

| Bereich | Unabhängiger Befund |
|---|---|
| .NET-Tests | `dotnet test Fondslupe.slnx --nologo`: **270/270 erfolgreich**, 0 Fehler. Nach den temporären Scan-Injektionen und deren Entfernung erneut **270/270**. |
| Coverage-Wiederholung | Zwei unmittelbar aufeinanderfolgende komplette Release-Läufe mit `XPlat Code Coverage` im selben Arbeitsbaum: **270/270** und erneut **270/270**. Coverage je Lauf etwa `line-rate 0.9116`, Branch-Rate etwa 0.807. Der Durchlauf-1-Hygienefehler ist im git-fähigen Arbeitsbaum reproduzierbar behoben. |
| Node-Tests | `npm ci` danach `npm run test:release`: **33/33 erfolgreich**. Node v24.15.0, npm 11.10.0. |
| Format | `dotnet format Fondslupe.slnx --verify-no-changes --verbosity minimal`: Exit 0. |
| Paketverwundbarkeiten | `dotnet list Fondslupe.slnx package --vulnerable --include-transitive`: keine anfälligen Pakete in allen vier Projekten. |
| PR-Checks/GitHub | `gh pr checks 11`: alle sieben Checks `pass` (`pr-static-quality`, `pr-build-test`, `pr-security-scan`, `pr-package-build`, `pr-package-smoke`, `pr-package-smoke-linux`, `pr-package-smoke-windows`). PR ist Draft, `mergeable = MERGEABLE`, `mergeStateStatus = CLEAN`. |
| Diff-Hygiene | Eigener Scan des Textdiffs fand keine lokalen Pfade, Tokens, Zugänge, IP-Adressen oder Testinstanzdetails. Die personenbezogenen Binärmetadaten der Golden-Fixture sind unten separat bewertet. |
| Netzunabhängigkeit | Die automatisierten Tests verwenden Fixture-Dateien und Gateway-Doubles. Ich habe bei den Testläufen keine reale Emittentenverifikation ausgelöst. |

## Korrektur-Verifikation AK 6.3 – neue Typmutationen

Ich habe die exakte Durchlauf-1-Mutation unabhängig nachgebaut (erste Apple-ISIN als Zahl `378331005`) und zusätzlich eigene Mutationen erzeugt, teilweise bewusst außerhalb des committed Fixture-Inventars:

| Eigene Probe | Beobachtung | Bewertung |
|---|---|---|
| exakte numerische ISIN-Mutation | `AdapterFailed`, `invalid-format`, Meldung nennt nicht-textuelle ISIN-Zelle, genau 1 Gateway-Aufruf | **behoben** |
| boolesches Gewicht (`true`) | `invalid-format`, nicht numerisches Gewicht | kontrolliert |
| Datum statt Text im Positionsnamen | `invalid-format`, nicht-textueller Name (`DateTime`) | kontrolliert |
| gemischte Typen in der ISIN-Spalte (erste Zeile numerisch, zweite textuell) | `invalid-format` bereits an der ersten Zeile | kontrolliert |
| Text-Stichtag `2026-12-09` | `invalid-format`, nicht-numerischer Stichtag | kontrolliert |
| unformatierte Excel-Serienzahl `46365` als Stichtag | Import mit Stichtag 2026-12-09 | fachlich akzeptabel, siehe Restrisiko |
| XLSX statt XLS mit sonst gleichem Inhalt | `invalid-format`, kein OLE-Compound-`.xls` | kontrolliert |
| Formel für Gewicht mit berechnetem Cached Value | Import mit korrektem Gewicht | semantisch nachvollziehbar, Formatgrenze |
| Formel für ISIN mit berechnetem Cached Value | Import mit korrekter ISIN | semantisch nachvollziehbar, Formatgrenze |
| unberechnete Formel in ISIN | **Import mit `Isin = null`** | Teil von Abweichung 1 |
| `#N/A` in ISIN | **Import mit `Isin = null`** | Teil von Abweichung 1 |
| `#N/A` in Land | **Import mit `Country = null`** | Teil von Abweichung 1 |
| `#N/A` in Name | `invalid-format`, fehlender Name | kontrolliert, aber nur wegen Pflichtfeldlogik |
| `#N/A` in Gewicht | `invalid-format`, nicht numerisch | kontrolliert |

Die zehn neuen committed Ein-Zell-Mutationsfixtures plus drei Bestandsfixtures habe ich zusätzlich direkt durch den Produktivadapter laufen lassen: jede erwartete Mutation scheitert mit dem dokumentierten kontrollierten Fehler (`invalid-format`, `changed-columns`, `empty-table` oder `missing-reference-date`).

## Wiederholung der Durchlauf-1-Fehler-Injektionen

Über denselben unabhängigen Produktivpfad aus Adapter, realem SQLite-Validierungs-/Persistenzkern und Gateway-Double:

| Mutation/Probe | Ergebnis im zweiten Durchlauf |
|---|---|
| Stichtag 2027-01-01 bei kontrollierter Zeit 2026-12-12 | `ValidationRejected`, `future-reference-date` |
| Stichtag 2026-11-01 | `ValidationRejected`, `reference-date-too-old` |
| Gewichtssumme etwa 150 % | `ValidationRejected`, `weight-sum-out-of-range` |
| Text statt Zahl in einem Gewicht | `AdapterFailed`, `invalid-format` |
| numerischer Typ in erster ISIN-Zelle | **`AdapterFailed`, `invalid-format` — korrigiert** |
| textuelle Positions-ISIN mit falscher Luhn-Prüfziffer | **`AdapterFailed`, `invalid-format` — korrigiert** |
| Text-Footer ohne numerisches Gewicht | `AdapterFailed`, `invalid-format` |
| `Total`-Footer mit fachlich gefüllten Textfeldern und Gewicht 99,99988 | `ValidationRejected`, `weight-sum-out-of-range` |
| negatives Aktiengewicht, Summe ausgeglichen | weiterhin importiert, 1290 Positionen |
| dieselbe ISIN auf zwei Zeilen, Summe ausgeglichen | weiterhin importiert, 1291 Positionen |
| 32767 Zeichen langer Positionsname | importiert, Länge erhalten |
| Unicode/Emoji in Name/Land/Währung | importiert, Zeichen exakt erhalten |
| neunte trailing Spalte | importiert, 1290 Positionen |
| letzte Nullgewicht-Zeile gelöscht | importiert, 1289 Positionen, Summe weiterhin 99,99988 |
| kleinste Nichtnull-Zeile gelöscht | importiert, 1289 Positionen, Summe 99,99987 |

## Emittentenerkennung – wiederholte eigene Proben

Über denselben Retrievalpfad:

| Eingabe | Ergebnis | Gateway-Aufrufe |
|---|---|---:|
| `IE00B4X9L533` | `Imported` | 1 |
| `ie00b4x9l533` | nach Normalisierung `Imported` | 1 |
| `IE00B4X9L541` | `Unsupported`, `no-adapter-for-issuer` | 0 |
| `GB00B4X9L533` | `Unsupported` | 0 |
| `IE00B0M63177` | `Unsupported` | 0 |
| `US0378331005` | `Unsupported` | 0 |
| ` IE00B4X9L533 ` mit Leerzeichen | `InvalidIsin` | 0 |
| 13 Zeichen `IE00B4X9L5330` | `InvalidIsin` | 0 |

Das ist streng und schätzungsfrei. Es bleibt die konservative Einzelerkennung genau einer verifizierten ISIN, nicht eine emittentenweite HSBC-Erkennung; angesichts der nicht in der ISIN kodierten Emittentenzugehörigkeit ist das für Schritt 6 vertretbar.

## Fixture-Integrität nach den Parseränderungen

- Original: 243200 Bytes, SHA-256 `50284e06bd64a9ed14724360a248b37cd598a285786cf608b0eee1bb78cc79dc`; Bytezahl und Hash stimmen exakt zur Provenienz. OLE enthält nur die Streams `Workbook`, `SummaryInformation` und `DocumentSummaryInformation`; ich fand keinen Makro-/Objektstream.
- Unabhängige `xlrd`-Rohanalyse: Sheet `Report`, 1297 Zeilen × 8 Spalten; Stichtagszelle Excel-Datum 46365; Header exakt wie erwartet; 1290 Datenzeilen.
- Vollvergleich aller 1290 Adapterpositionen gegen das Rohdokument: **0 Abweichungen** in geordneter Reihenfolge für ISIN, Name, Gewicht, Land und Währung. Summe 99,99988; 105 Positionen ohne ISIN; 100 ohne Land; Ticker/Sektor/Asset-Klasse überall `null`.
- Stichproben nach den Parseränderungen sind damit nicht nur grün, sondern erneut vollständig verglichen: die 1290 Positionen sind exakt unverändert.
- Alle 1185 nichtleeren Positions-ISINs der Golden-Fixture sind eindeutig und bestehen eine unabhängig neu implementierte ISO-6166-/Luhn-Prüfung; 0 Verletzungen.
- Mutationsfixture-Integrität: alle Ein-Zell-Fixtures unterscheiden sich zellweise exakt an genau einer deklarierten Position vom Original; die Leertabelle entfernt exakt alle 1290 Datenzeilen bei unveränderten Metadaten/Header. Der committed Generator deckt die erzeugten Fälle nachvollziehbar ab.

## Scan-Beweiskraft im Detail

Positive Erkenntnisse: Der Scan ist jetzt rekursiv (`AdapterEgressScan.cs:84-85`), die 22 dokumentierten Regressionen werden erkannt, whitespace-normalisierte contiguous Fragmente werden gefunden (`AdapterEgressScan.cs:63-77`), Reflection-/Dynamic-Loading-Fragmente und die Direktinstanzierung eines zweiten Gateways sind enthalten (`AdapterEgressScan.cs:47-59`). Der aktuelle committed HSBC-Adapter ist bei manueller Prüfung netzfrei; Produktiv-Netzprimitive befinden sich ausschließlich in `HttpIssuerEgressGateway.cs`.

Negative Gegenproben:

- direkt erkannt: vollqualifizierter HTTP-Client, lokale Aliasdeklaration, using static, roher Socket, String-zusammengesetzter Namespace in `Type.GetType`, whitespace-obfuskierte Clientformen;
- **nicht erkannt:** Adapterdatei mit `new Hc()`, wenn `Hc` als globaler Alias außerhalb des Adapterverzeichnisses deklariert ist;
- **nicht erkannt:** `new Process` plus `p.Start()` und zeichenweise zusammengesetztem Kommandonamen;
- **nicht erkannt:** WinHTTP-P/Invoke;
- **nicht erkannt:** Flurl-/RestSharp-Formen, falls entsprechende Pakete je referenziert würden;
- **nicht erkannt:** `dynamic`-Wrapper-Aufrufe;
- `ModernHttpClient` wird erkannt, aber nur wegen des zufällig enthaltenen `HttpClient`-Teilstrings.

Der Scan ist nicht syntax- oder semantikbewusst. Kommentare oder harmlose Zeichenketten mit den verbotenen Wörtern erzeugen false positives; meine Kontrollproben mit einem Kommentar über das verbotene Namespace oder einer Zeichenkette mit „Socket“ wurden ebenfalls als Verstoß markiert. Das ist fail-safe und weniger kritisch als die falsch negativen Umgehungen, widerspricht aber der Behauptung einer präzisen Architekturprüfung.

Die Review-Dokumentation benennt zwar eine theoretische Bedrohungsmodellgrenze (`review.md:130-137`). Die gefundenen Umgehungen sind jedoch keine exotische Shellcode-Sabotage: Globale Aliase, Dritt-HTTP-Bibliotheken und komponierte Prozessstarts sind gewöhnliche C#-Implementierungsformen. Für AK 6.7 wäre eine Roslyn-/Compiler-plattformbasierte semantische Analyse oder eine wesentlich engere Architekturdisziplin erforderlich.

## Luhn-Entscheidung – kritische Einordnung

Die zentrale Begründung „die Prüfziffer verfällt nicht“ ist fachlich richtig. ISO 6166 definiert die letzte Ziffer als nach dem Modulus-10-„Double-Add-Double“-Verfahren berechnete Prüfziffer; sie ist Bestandteil der einmal vergebenen Kennung und kein Gültigkeits- oder Ablaufmerkmal. Ein delistetes oder historisches Instrument behält daher dieselbe prüfziffergültige ISIN.

Reale Datenbestände können dennoch fehlerhafte oder placeholderartige Kennungen enthalten: Öffentliche Datenqualitätsdiskussionen zu regulatorischen Holdings- und Referenzdaten zeigen Platzhalter, veraltete/präfixabweichende Kennungen und prüfzifferinvalide gemeldete Identifier. Das widerspricht der strengen Entscheidung nicht. Es bedeutet nur, dass reale Lieferanten fehlerhafte Daten liefern können — gerade dann ist ein stiller Import falscher Join-Schlüssel gefährlich.

Die Gesamtdatei statt nur einer einzelnen Position zu verwerfen, ist in dieser Architektur konsistent und m. E. die richtige Wahl: Der Adapter deklariert `full`-Coverage; eine verworfene Einzelposition würde die Vollständigkeit verletzen, und ein Import mit `null` oder einer Markierung wäre erneut Datenverlust beziehungsweise eine Modelländerung. `HoldingsSnapshotService` ist ohnehin als Ganz-oder-gar-nicht-Transaktion ausgelegt: entweder vollständiger valider Snapshot oder sichtbare Verwerfung, keine halbvaliden Snapshots. Der Preis ist Verfügbarkeit: Eine einzige korrupte ISIN blockiert den neuen Snapshot, während der letzte valide Bestand erhalten bleibt. Für Datenwahrheit ist das die richtige Reihenfolge. Keine Abweichung.

## Hygiene-Korrektur und Edge Cases

Der `git ls-files -z --cached --others --exclude-standard`-Ansatz (`RepositoryHygieneTests.cs:64-101`) ist in normalen git-Arbeitsbäumen einschließlich Worktrees mit `.git`-Datei geeignet. Die wiederholten Coverage-Vollläufe beweisen die konkrete Durchlauf-1-Reparatur. NUL-getrennte Pfadaufzählung ist robust gegen Leerzeichen und Zeilenumbrüche in Dateinamen; CRLF im Dateiinhalt ist für die einfachen `Contains`-Prüfungen unerheblich.

Grenzen:

- In einer Umgebung ohne `.git`-Metadaten greift der strikte Vollscan (`RepositoryHygieneTests.cs:110-128`). Er schließt nur `.git`, `obj`, `bin` und `node_modules` aus, nicht `TestResults`. Eine zuvor erzeugte Coverage-XML mit lokalen Pfaden kann dort also weiterhin zum Testfehlschlag führen. Das ist bewusst fail-closed, aber kein „ignorierte Artefakte nie“ im wörtlichen Sinn, weil Ignore-Wissen ohne git nicht vorliegt.
- Der Fallback scannt auch große und binäre Dateien; `.xls` ist nicht in der ohnehin kurzen Binary-Ausschlussliste (`RepositoryHygieneTests.cs:52`). Das ist konservativ, aber speicher-/laufzeitungünstig.
- Bei sehr großen Repositories kann das feste 30-Sekunden-`git`-Timeout greifen. Der Code ruft danach trotzdem `ExitCode` ab (`RepositoryHygieneTests.cs:90-95`); bei noch laufendem Prozess landet er im Catch/Fallback und lässt den Git-Prozess potenziell weiterlaufen. Für das aktuelle kleine Repository ist das irrelevant, als allgemeine Robustheit ist es eine Schwäche.

Ich bewerte diese Punkte nicht als neue Abweichung, weil der geforderte konkrete Coverage-Defekt im normalen git-Arbeitsbaum behoben ist und der Fallback ausdrücklich streng sein soll.

## AK-weise Bewertung

| AK | Bewertung | Unabhängiger Befund |
|---|---|---|
| 6.1 | **erfüllt** | Explizite Einzeltreffererkennung, unknown ohne Schätzung und ohne Gateway-Aufruf als `unsupported`, ungültige ISIN vor jeder Netzaktivität verworfen, Mehrdeutigkeit fail-closed. |
| 6.2 | **erfüllt** | Vollständiger unabhängiger 1290-Positionsabgleich ohne Abweichung; Stichtag, Gewichtssumme und nachweislich leere Felder stimmen; nicht gelieferte Felder werden nicht erfunden. |
| 6.3 | **Abweichung** | Kernbeschädigungen, Typmutationen, Luhn-/Formverletzungen, veraltete/zukünftige Stichtage und extreme Summen werden kontrolliert verworfen. Excel-Fehlerzellen in optionalen Schlüsselfeldern und unberechnete ISIN-Formeln erzeugen aber weiterhin still `null` und erfolgreiche Imports (Abweichung 1). |
| 6.4 | **erfüllt im adapterseitigen Nachweis** | Genau ein Gateway-GET je Abruf, keine Follow-ups oder Retries im Adapter; unbekannte/ungültige ISINs null GETs. Produktiv-Gateway serialisiert strukturell und begrenzt Antwortgröße, behavioral extern noch unbewiesen. |
| 6.5 | **erfüllt** | Selbstbeschreibung und normalisiertes Ergebnis enthalten Quelle, Quellen-URL-Template/URL, Stichtag, Coverage, Format, Bytezahl und SHA-256. Persistenz des Roh-SHA ist eine forensische Restgrenze, nicht Teil des wörtlichen AK. |
| 6.6 | **erfüllt lokal; extern ausstehend** | Produktiv-DI registriert Gateway, Adapter, Resolver und Retrieval-Service (`Program.cs:41-44`); echte Composition-Root-Tests importieren headless. Reale Ausführung ist korrekt als externer Restnachweis offen. |
| 6.7 | **Abweichung** | Aktueller Adapter manuell netzfrei und erweiterter Scan vorhanden; die injizierte kompilierbare Alias-/Prozess-/P/Invoke-Umgehung bleibt jedoch von beiden Guards unentdeckt (Abweichung 2). |
| 6.8 | **erfüllt** | Öffentliche Nachprüfung bestätigt: MIT-Lizenz, sechs Emittenten iShares/Vanguard/Xtrackers/Amundi/SPDR/Invesco, keine HSBC-Abdeckung, Emittenten-Durchprobieren und Stale-Cache-Verhalten wie dokumentiert. Keine Paket-/Codeabhängigkeit entstanden. |

## Einschätzung für den Owner: personenbezogene Fixture-Metadaten

### (a) Datenschutz-Relevanz

Die Golden-Fixture enthält zwei Arten personenbezogener Metadaten: eine vollständige individuelle Unternehmens-E-Mail-Adresse im BIFF-Write-Access-Bereich des Workbook-Streams sowie denselben natürlichen Personennamen in den OLE-SummaryInformation-Feldern Autor und „zuletzt gespeichert von“. Die Person ist damit identifizierbar. Dass die Datei öffentlich bei HSBC abrufbar ist, beseitigt nicht automatisch die eigene Verantwortung für die erneute öffentliche Spiegelung im Repository. Die Sensibilität ist niedrig (keine besonderen Kategorien, keine privaten Zugangsdaten), aber die Daten sind für die fachliche Fixture-Funktion vollständig unnötig. Nach Datenminimierung ist die ungeprüfte dauerhafte Spiegelung nicht sinnvoll.

### (b) Möglichkeit der Bereinigung ohne Integritäts-/Provenienzverlust

Eine Bereinigung ist praktisch machbar und muss die Fixture nicht parsebar verändern. Ich habe eine lokale Probe durchgeführt: Die drei sichtbaren personenbezogenen Bytewellen wurden jeweils durch exakt gleich lange Leerzeichen ersetzt — eine E-Mail im Write-Access-Record und zwei Autoren-/Zuletzt-gespeichert-Namen im SummaryInformation-Stream. Bytezahl und OLE-/BIFF-Struktur blieben unverändert; `xlrd` las weiterhin 1297 Zeilen, der Produktivadapter importierte weiterhin exakt 1290 Positionen mit demselben Stichtag und derselben Gewichtssumme. Der SHA-256 dieser Probe war `036d526b1f73925b72628a97182151f247bda688e33307feabb7805ac6b9a012`.

Wichtig: Eine Bereinigung nur des Write-Access-Feldes wäre unvollständig, weil die SummaryInformation denselben Personennamen zweimal enthält. Eine vollständige Neuertechnung durch Excel/LibreOffice würde die Datei zwar vermutlich bereinigen, aber den binären Vergleich mit der Originalauslieferung viel stärker verwässern. Besser wäre ein deterministisches Patch-Skript mit dokumentierten Bytebereichen beziehungsweise OLE-Record-/Property-Positionen.

Die kryptografische Provenienz muss dann ehrlich zweistufig werden: ursprünglicher HSBC-Hash und Aufzeichnungsmetadaten bleiben als unveränderte Herkunftsbehauptung dokumentiert; zusätzlich werden Bereinigungsalgorithmus und neuer Hash der bereinigten Fixture festgehalten. Ein späterer Prüfer kann die Originaldatei erneut von HSBC beziehen, denselben deterministischen Patch anwenden und den bereinigten Hash vergleichen. Wenn die Originaldatei nicht mehr abrufbar ist, ist die Kette schwächer als ein bitidentisches Original, aber transparent und besser als das unnötige dauerhafte Speichern personenbezogener Daten.

### (c) Empfehlung

Ich empfehle eine zeitnahe Metadaten-Bereinigung vor oder unmittelbar nach dem Merge, sofern der Owner nicht ausdrücklich eine bitidentische Spiegelung als forensisch wichtiger entscheidet. Die fachliche Fixture-Integrität leidet bei einem positions- und längentreuen Patch nach meiner Probe nicht. Die bereinigte Datei sollte neue Provenienz mit Original-Hash, Patch-Methode, Bereinigungsdatum und bereinigtem Hash erhalten; der Personenname und die E-Mail sollten im Repository nicht erneut vollständig dokumentiert werden. Diese Einschätzung ist bewusst **keine Abweichung** im Sinne der AK 6.1-6.8, aber eine echte Owner-Entscheidung für den öffentlichen Repository-Bestand.

## Hinweise zur Prüfmethodik

- Ich war weder an Implementierung noch Korrektur beteiligt und habe keinen Produktivcode, keine Tests und keine Lifecycle-Dateien verändert. Temporär injizierte Scan-Proben wurden vollständig entfernt; `git status` des Prüfworktrees war anschließend sauber.
- Ich habe ein unabhängiges Harness außerhalb des Repositories verwendet, das Produktivadapter und Produktivvalidierung/-persistenz direkt aufgerufen hat. Die Gemuteten wurden außerhalb des Repositories erzeugt.
- Ich habe mich nicht auf PR-Text oder Lifecycle-Selbstauskünfte verlassen: Plan-AKs, Produktivcode, XLS-Rohbytes, BIFF-/OLE-Metadaten, unabhängig erzeugte Typ-/Fehler-/Formelmutationen, eigene Scan-Smuggling-Proben, SQLite-Verhalten, GitHub-Checks und GitHub-Project wurden getrennt geprüft.
