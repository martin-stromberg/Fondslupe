# Unabhängige finale Abnahme — Schritt 6: Adapter-SPI und HSBC-Verifikationsadapter

## Gesamturteil

**Abweichungen gefunden**

Schritt 6 ist fachlich weit fortgeschritten: Die Golden-Fixture ist nach der Bereinigung byte- und datenraumseitig belastbar verifiziert, die Typmatrix für Werte-/Fehlerzellen ist in den direkten Fixture-Proben jetzt fail-closed, die Adapter-Auswahl ist explizit, der Gateway-Pfad ist produktiv verdrahtet, und die externe reale HSBC-Verifikation ist korrekt als offener Restnachweis registriert. Die finale Prüfung zeigt aber zwei neue, konkret ausgeführte Umgehungen der zentralen Schutzbehauptungen:

1. eine FORMULA-Impersonation in einem für ExcelDataReader gültigen Workbook-Stream bleibt über eine doppelte OLE-Verzeichnisbenennung für den produktiven Recordscan unsichtbar und wird mit **1290 Positionen erfolgreich importiert**;
2. der neue Metadatenscan beweist nicht die behauptete assemblyweite Egress-Freiheit: Ein Adapter kann einen vollständig ausführbaren verwalteten Netzumweg sowie native Lade-/Interop-Fähigkeit über Hilfstypen außerhalb des Adapter-Namespace an Metadaten-, Adapterquelltext- und repo-weitem Network-Guard vorbei einbinden.

Hinzu kommt eine reproduzierbare Speicher-Amplifikation im selbst geschriebenen OLE-Reader. Damit sind AK 6.3 und AK 6.7 weiterhin nicht erfüllt.

## Geprüfter Stand und Prüfmethode

- PR: `#11`, Draft, Head `a6972356dbd0dc92c4f64a8ebea4b544ec755fe3` (`a697235`).
- Unabhängiger detached Worktree: `D:\Repositories\softwareschmiede\s6-final-audit`; unabhängiges Probe-Harness außerhalb des Repositorys in `D:\Repositories\softwareschmiede\s6-audit-work`.
- Merge-Base zum Projektintegrationsbranch: `0198e4a597ff2602022de2e0140cf583a68feddc`; Diff 65 Dateien, 3913 Einfügungen, 9 Löschungen; `git diff --check` sauber.
- Alle injizierten Angriffsproben wurden anschließend vollständig entfernt. Nach der Entfernung baut der Produktivbaum wieder sauber; `git status --short` war vor dem Schreiben dieses Berichts leer. Dieser Bericht selbst ist bewusst nicht committed.

## Abweichungen

| # | Schwere | Bereich | Befund |
|---|---|---|---|
| 1 | **mittel** | AK 6.3 / FORMULA-Recordscan ist über OLE-Verzeichnisduplikate umgehbar | Die Korrektur behauptet, der Recordscan laufe „exakt dieselbe Recordkette wie ExcelDataReader" und es gebe „keinen Importpfad an der Prüfung vorbei" (`docs/features/task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-6-adapter-spi-hsbc/review.md:163-165`). Das ist falsch. `OleCompoundDocumentReader` durchsucht das Verzeichnis linear und weist bei jedem passenden Stream erneut `result` zu, ohne Duplikate zu verwerfen oder denselben Red-Black-Verzeichnisbaum wie ExcelDataReader/xlrd auszuwerten (`src/Fondslupe.Web/Adapters/BiffWorkbookStructureGuard.cs:127-168`, besonders `:152` und `:166`). Ich habe daraus eine konkrete Datei gebaut: Der baumerreichbare echte `Workbook`-Stream beginnt bei Sektor 0 mit 212992 Bytes und enthält genau einen FORMULA-Record (`0x0006`, Länge 25) an Stream-Offset 57849; ein verwaistes zweites Verzeichnisentry trägt denselben Namen `Workbook`, zeigt aber auf einen 4096 Byte großen neutralen Stream. xlrd/ExcelDataReader wählen den baumerreichbaren echten Stream; der Guard überschreibt sein Ergebnis dagegen mit dem späteren neutralen Duplikat. Der Produktivadapter gegen diese Datei lieferte `ok=true`, `gatewayCalls=1`, **1290 Positionen**, Stichtag `2026-12-09`, Summe `99.99988`, Exit 0. Eine konkret vorhandene Formel impersoniert damit weiterhin erfolgreich Wertzellen. Die normale Cache-Formel-Abweisung funktioniert nur, solange Guard und Reader denselben Stream sehen; diese Voraussetzung ist nicht erzwungen. |
| 2 | **mittel** | AK 6.3 / Speicher-Amplifikation im OLE-Reader | Der Reader wird als „minimal, allocation-bounded" beschrieben (`BiffWorkbookStructureGuard.cs:63-68`), ist es aber im DIFAT-Aufbau nicht. `BuildFat` sammelt bis zu 1024 verkettete DIFAT-Sektoren ohne Deduplikation (`:193-208`) und liest anschließend jeden referenzierten FAT-Sektor erneut, auch wenn derselbe Sektor millionenfach wiederholt wurde (`:210-224`). Meine 4608 Byte kleine Probe mit Sektorgröße 4096, maximaler FAT-Sektorzahl und DIFAT-Self-loop erzeugt damit rechnerisch etwa eine Milliarde FAT-Einträge. Unter einer harten 256-MiB-GC-Grenze endete der reale Produktivadapter mit `invalid-format`, aber `innerType=System.OutOfMemoryException`; ohne künstliche Heap-Grenze lief dieselbe Probe länger als zehn Sekunden weiter und musste abgebrochen werden. Der übrige Kettenleser hat inzwischen eine Wiederholungsgrenze (`ReadChain`, `:252-278`), doch die FAT/DIFAT-Konstruktion bleibt ein entferntes, sehr kleines Eingabeartefakt mit unverhältnismäßiger Speicher- und Laufzeitwirkung. Ein kontrollierter `invalid-format`-Fehler ist erst die äußere Umhüllung einer bereits erfolgten Ressourcenüberlastung, nicht eine verhinderte Überlastung. |
| 3 | **mittel** | AK 6.7 / Metadatenscan beweist nicht die behauptete Egress-Abwesenheit | Der neue Scan ist für direkte Referenzen im Adapter-Namespace deutlich stärker als der frühere Textscan, erfüllt aber nicht seine eigene Beweisbehauptung. Er scannt ausschließlich Typen, deren `FullName` mit `Fondslupe.Web.Adapters` beginnt (`tests/Fondslupe.Tests/Adapters/AdapterMetadataScan.cs:31-50`). Die assemblyweiten Backstops prüfen nur `IsPInvokeImpl` und die Anzahl der Gateway-Implementierungen (`:68-90`); sie verbieten keine verwalteten `System.Net`-Referenzen in Hilfstypen außerhalb des Adapter-Namespace und keine `NativeLibrary`-Nutzung, weil diese kein P/Invoke-Methodenattribut ist. Ich habe eine kompilierbare temporäre Probe injiziert: Ein Hilfstyp in `Fondslupe.Web.Infrastructure` nutzte über einen globalen Alias direkt einen HTTP-Client; ein zweiter Hilfstyp enthielt einen `System.Runtime.InteropServices.NativeLibrary.TryLoad/GetExport`-Aufruf für eine zeichenweise zusammengesetzte native `curl`-Bibliothek; der Adapter-Namespace enthielt nur dünnste Aufrufe dieser Hilfstypen. Die vier relevanten produktiven Guards — Metadaten-Adapterscan, assemblyweite Backstops, repo-weiter Network-Usage-Guard und Adapterquelltextscan — endeten zusammen mit **4/4 bestanden, Exit 0**. Die Probe wurde danach entfernt. Zusätzlich prüft der Scan keine generischen Argumente: Eine temporäre Probe mit `AuditGenericShell<System.Net.Http.HttpClient>` bestand den Produktiv-Metadatenscan mit **1/1 bestanden**, weil `GetElementType()` die generische Instanz auf ihre offene Definition reduziert (`AdapterMetadataScan.cs:184-197`). Methodensignaturen und einzelne IL-Operanden werden zwar gelesen (`:133-178`), aber weder generische Argumente/Constraints noch lokale Variablen, Basistypen, Interfaces, Attribute oder erreichbare Zieltypen außerhalb des Namespace. Die Dokumentation behauptet demgegenüber zu Unrecht eine namespace-disziplinunabhängige Backstop-Wirkung und Erkennung der realistischen Klasse inklusive Indirektionen und Drittbibliotheken (`review.md:221-246`); assemblyweite Indirektionen sind gerade nicht abgedeckt. |

## Gezielte Angriffsanalyse des Metadatenscans

| Angriffsklasse | Unabhängiger Befund |
|---|---|
| Cross-file globaler Alias + direkter `HttpClient` im Adapter-Namespace | **erkannt**; die kompilierte Referenz ist sichtbar. Das ist die behobene Durchlauf-2-Probe. |
| Async-State-Machine im Adapter-Namespace | **erkannt**. Ich habe eine temporäre `async`-Methode mit direktem HTTP-Client injiziert; der Produktivscan schlug mit erkannten `System.Net.Http.HttpClient`-Referenzen im generierten Nested-State-Machine-Typ fehl. Die Nested-Type-Rekursion ist hier wirksam. |
| Hilfstyp außerhalb `Fondslupe.Web.Adapters` | **nicht erkannt**; der verwaltete Netzumweg und der NativeLibrary-Pfad waren vollständig kompilierbar und vom Adapter aufrufbar. Siehe Abweichung 3. Der Scan baut keinen Erreichbarkeitsgraphen vom Adapter zu aufgerufenen Typen. |
| Verwalteter HTTP-Umweg über globalen Alias außerhalb des Adapter-Namespace | **nicht erkannt** durch Metadatenscan, Adapterquelltextscan und Network-Usage-Guard. |
| Native-Curl-Umweg über `NativeLibrary` ohne `DllImport` | **nicht erkannt**; der P/Invoke-Backstop sieht nur `IsPInvokeImpl`, nicht die verwaltete Native-Library-Oberfläche. |
| Generische Instanziierung | **strukturell nicht erkannt**; konkret kompiliert und mit bestandenem Scan bewiesen. Der generische Argumenttyp bleibt wegen `GetElementType()` unsichtbar. |
| Expression Trees / dynamisch generierte Proxys | Keine eigene Vollausführung mehr nötig: Sie sind durch dieselbe fehlende Erreichbarkeitsanalyse abgedeckt, sobald die eigentliche Netz- oder Ladeimplementierung in einem Hilfstyp oder einer externen Assembly liegt. Direkte `System.Reflection.Emit`-/RuntimeBinder-Referenzen im Adapter-Namespace selbst würden erkannt; das schließt externe Proxy-/Bibliotheksimplementierungen aber nicht ein. |
| Reflection-Kette `Type.GetType` + `Activator.CreateInstance` im Adapter-Namespace | **erkannt** an den Methodenreferenzen. |
| P/Invoke mit `DllImport` im Adapter-Namespace oder irgendwo in `Fondslupe.Web.dll` | **erkannt** über `IsPInvokeImpl`. |

## Verifikation der Durchlauf-2-Korrekturen

Die behaupteten Korrekturen wurden nicht nur den Tests geglaubt, sondern unabhängig nachgebaut beziehungsweise gegen die Binärdatei geprüft.

### Fixture-Bereinigung und Golden-Fixture

- Bereinigte Golden-Fixture: SHA-256 `036d526b1f73925b72628a97182151f247bda688e33307feabb7805ac6b9a012`, exakt wie in `provenance.json` und wie in meiner früheren unabhängigen Bereinigungsprobe.
- Vollständiger Zellvergleich gegen eine unabhängige xlrd-Lesung: **1290 Positionen, 0 Zelldifferenzen**, Gewichtssumme `99.99988`, Apple-Zeile exakt, 105 leere ISIN-/100 leere Länderzellen.
- Alle 1185 nichtleeren Positions-ISINs sind eindeutig und bestehen Form plus Luhn-Prüfziffer.
- Der Original-Workbook-Stream enthält nach eigenem Recordscan **0 FORMULA-Records** und **0 BOOLERR-Fehlerzellen**; die optionalen Leerzellen sind echte `XL_CELL_EMPTY`-Leere.
- Das committed Bereinigungsskript pinnt den Originalhash, ersetzt ausschließlich die drei dokumentierten längentreuen Bytebereiche und erzeugt den bereinigten Hash. Meine Byte-Diff-Gruppen lagen exakt bei den dokumentierten Bereichen; alle ersetzten Bytes sind Leerzeichen. Die Personeninhalte wurden von mir nicht erneut in ein Artefakt geschrieben.
- Die Mutationsfixtures enthalten diese Personenmetadaten nicht; die bereinigte Golden-Fixture bleibt lesbar und importierbar.
- Ehrliche Restgrenze: Die Git-Historie des Feature-Branches enthält weiterhin die vorherige unbereinigte Fixture-Version. Das ist dokumentiert und wurde nicht nachträglich destruktiv umgeschrieben.

### Fehlerzellen, Typmutationen und normale Formel-Fixtures

Ich habe alle 22 committed Mutationsfixtures erneut zellweise gegen die bereinigte Golden-Fixture verglichen und jeweils durch den Produktivadapter laufen lassen:

- Jede Ein-Zell-Mutation hatte genau eine Zelldifferenz; die leere Tabelle hatte die erwartete große Differenzlage.
- Numerische ISIN/Name/Währung/Land, textueller Stichtag, textuelles Gewicht, boolesche ISIN, Luhn-falsche und lowercase-ISIN erzeugen kontrolliertes `invalid-format` ohne Import.
- `#N/A`-Fehlerzellen in ISIN, Land, Name, Gewicht und Stichtag erzeugen jetzt kontrolliertes `invalid-format`; die frühere stille `null`-Degradation ist auf Werteebene behoben (`HsbcHoldingsAdapter.cs:345-365` zentral über `GetCellError`).
- Die drei normalen Formel-Fixtures — unberechnete xlwt-Formel, Text-Cache-Formel und Zahlen-Cache-Formel — werden bei direkter Streamwahl kontrolliert verworfen; die Cache-Formeln sind zellweise wertidentisch und nur über den Recordscan erkennbar. Diese positive Korrektur wird durch Abweichung 1 dennoch nicht vollständig, weil der Recordscan über das OLE-Duplikat am eigentlichen Stream vorbei laufen kann.

### OLE-Robustheit außerhalb der neuen Befunde

Meine übrigen OLE-Angriffe — abgeschnittene Datei, ungültige Sektorgröße, zyklische Verzeichnis-/Workbook-Ketten, Verzeichnisüberlauf und Null-FAT — endeten kontrolliert als `invalid-format`, ohne Prozessabsturz oder erfolgreiche Teilimporte. Die zyklischen Streamketten werden inzwischen durch die Wiederholungsgrenze in `ReadChain` begrenzt. Das mindert Abweichung 2 nicht, weil die explosive Speicherwirkung bereits vorher im FAT/DIFAT-Aufbau entsteht.

## AK-Bewertung

| AK | Bewertung | Begründung |
|---|---|---|
| 6.1 | erfüllt | Explizite Supports-Entscheidung nur für `IE00B4X9L533` (`HsbcHoldingsAdapter.cs:55-56`); unbekannte/fremde ISINs werden ohne Gateway-Aufruf als unsupported persistiert; Mehrdeutigkeit schlägt fail-closed fehl. |
| 6.2 | erfüllt | Vollständige unabhängige Fixture-Normalisierung wie oben; nicht gelieferte Ticker/Sektor/Asset-Klasse bleiben leer, legitime ISIN-/Ländleere bleibt leer. |
| 6.3 | **nicht erfüllt** | Direkte Fehler-/Typmutationen sind jetzt kontrolliert, aber die neue OLE-Duplikatprobe importiert eine reale FORMULA erfolgreich; zusätzlich ist die DIFAT-Speicher-Amplifikation keine kontrollierte kleine Fehlerbehandlung. Abweichungen 1 und 2. |
| 6.4 | erfüllt | Im eigenen Harness: erfolgreiche exakte und lowercase-ISIN jeweils genau ein Gateway-Abruf; falsche/fremde ISIN, whitespace-/13-Zeichen-ISIN führten zu null Gateway-Aufrufen. Keine Fondslisten-Scans oder Parallelmassenabrufe im Adapterpfad. |
| 6.5 | erfüllt | Selbstbeschreibung und Snapshot tragen Adapter-/Issuer-/Source-Key, URL-Template und Stichtag (`HsbcHoldingsAdapter.cs:45-52`, `:100-112`); Retrieval protokolliert Adapter, Quelle und Stichtag (`IssuerAdapterRetrievalService.cs:87-91`, `:134-140`). |
| 6.6 | lokal erfüllt, extern offen | Produktive DI verdrahtet genau den Gateway, Adapter, Resolver und Retrieval-Service (`src/Fondslupe.Web/Program.cs:41-44`). Mein Harness gegen `IssuerAdapterRetrievalService` mit echter SQLite-Datei importierte die Fixture vollständig. Die committed netzunabhängigen Timeout-/Fehlerstatus-Tests behaupten und belegen innerhalb der Suite keinen Snapshot und keinen Retry; ich habe das nicht als reale externe Ausführung gewertet. Die reale HSBC-Einzelverifikation bleibt korrekt offen in `pending-verification.md:24` und ist nicht als Abschluss behauptet. |
| 6.7 | **nicht erfüllt** | Der aktuelle HSBC-Adapter selbst ist zwar direkt sauber, aber der geforderte scanbasierte Nachweis ist nicht tragend: assemblyinterne Hilfstypen außerhalb des Adapter-Namespace können verwaltete Netznutzung und native Ladeoberflächen vollständig verbergen; generische Argumente sind ebenfalls unsichtbar. Abweichung 3. |
| 6.8 | erfüllt | Die Community-Referenz `ucits-etf-issuer-holdings` wurde von mir erneut live gelesen: MIT-Lizenz, Issuer-Adapter für iShares/Vanguard/Xtrackers/Amundi/SPDR/Invesco, kein HSBC-Adapter. Die dokumentierten Übernahme-/Nichtübernahmegründe sind zutreffend; es entsteht keine ungeprüfte Abhängigkeit. |

## Standardnachweise und Build-/PR-Stand

| Prüfung | Unabhängiges Ergebnis |
|---|---|
| `dotnet test Fondslupe.slnx --nologo` | **288/288 bestanden**, 0 Fehler, sowohl vor den temporären Injektionen als auch erneut nach deren Entfernung. |
| Coverage | Zwei vollständige Release-Läufe mit XPlat Code Coverage im selben Arbeitsbaum erfolgreich; Line-Rate etwa `0.9039` beziehungsweise dokumentiert um `0.91`, deutlich über dem 50-%-Gate. |
| `npm run test:release` | Nach `npm ci` im frischen Worktree **33/33 bestanden**. Der erste Fehlschlag war fehlendes `node_modules`/AJV im frischen Worktree und damit ein Umgebungsartefakt, kein Produktdefekt. |
| `dotnet format --verify-no-changes` | sauber, Exit 0. |
| `dotnet list package --vulnerable --include-transitive` | keine anfälligen .NET-Pakete gemeldet. |
| Repository-Hygiene | Eigener Diff-/Textscan ohne lokale Pfade, Tokens, Zugänge, IP-Adressen oder Testinstanzdetails; automatisierte Hygiene-Tests grün. |
| PR-Checks | Alle sieben Checks grün: `pr-static-quality`, `pr-build-test`, `pr-security-scan`, `pr-package-build`, `pr-package-smoke`, `pr-package-smoke-linux`, `pr-package-smoke-windows`. PR ist Draft, `mergeStateStatus=CLEAN`. |
| Projektstatus | `steps.md:12` steht jetzt korrekt auf `In Arbeit`; die frühere halbe Gate-Abweichung ist damit lokal behoben. Das GitHub-Project #6 konnte ich mit dem verfügbaren Token diesmal nicht zurücklesen (`Could not resolve to a ProjectV2 with the number 6` beziehungsweise `unknown owner type`). Da Durchlauf 2 den Project-Status bereits als korrekt verifiziert hatte und `steps.md` jetzt synchron ist, liegt hier keine neue Abweichung, aber auch keine erneute unabhängige Project-Bestätigung vor. |

## Semantische und sonstige Restrisiken ohne neue AK-Abweichung

- Negative Einzelpositionen bei kompensierter Gesamtsumme, eine aufgeteilte Apple-Duplikatzeile (1291 Positionen) und entfernte Endzeilen (1289 Positionen) bleiben importierbar. Das war bereits bekannt und ist nicht eindeutig ein AK-Verstoß, weil der erste Import keine vollständige Baseline kennt und reale Bestandsdateien negative Abrechnungs-/Cash-Zeilen enthalten.
- Zusätzliche trailing Spalten werden weiterhin akzeptiert. Das ist dokumentierte Abwärtskompatibilität, aber keine strikte Gesamtstrukturverwerfung.
- Der persistierte `ContentHash` ist nicht der Roh-XLS-SHA-256 aus dem Adapterergebnis; die forensische Kette zur Rohdatei bleibt dadurch schwächer, obwohl AK 6.5 dies nicht ausdrücklich verlangt.
- Die Fixture ist zum Aufzeichnungsdatum bereits alt. Der Import ist mit kontrollierter Zeit innerhalb der Frist bewiesen; zum realen Aufzeichnungszeitpunkt wird er korrekt als `reference-date-too-old` verworfen.
- Die produktive Gateway-Serialisierung, Redirect-/HTTPS-Prüfung und 32-MiB-Größenbegrenzung sind quellseitig sichtbar, aber weiterhin nicht behavioral gegen einen echten HTTP-Endpunkt getestet. Das ist dokumentiert und kein neuer Defekt dieses Durchlaufs.
- Das Projekt benennt die unbewiesene echte HSBC-Erreichbarkeit/Bot-Schutz-Lage ehrlich als extern offen; daraus folgt keine Schritt-6-Abweichung.

## Korrekturhinweise ohne Implementierungsauftrag

Die folgenden Hinweise beschreiben nur die kleinste plausible Richtung; ich habe bewusst keine Produktivkorrektur vorgenommen:

1. Der OLE-Reader müsste Verzeichnisstreams nach derselben Baumauswahl wie der verwendete Reader auflösen oder zumindest doppelte/verwaiste akzeptierte Streamnamen fail-closed verwerfen. Ein linearer „letzter Treffer gewinnt"-Scan ist nicht ausreichend.
2. FAT-/DIFAT-Aufbau müsste deklarierte Sektorzahlen, tatsächliche Dateigröße, Deduplikation/Visiting und eine harte maximale Eintrag- beziehungsweise Byteobergrenze strikt verknüpfen, bevor Listen wachsen dürfen.
3. Der Architekturbeweis müsste entweder einen Erreichbarkeitsgraphen aller vom Adapter aus aufrufbaren produktiven Typen scannen oder assemblyweit alle nicht explizit sanktionierten egressfähigen Oberflächen verbieten. Generische Argumente/Constraints, Basistypen und native Lade-APIs wie `NativeLibrary` gehören dann ebenfalls in die Beweisfläche. Ohne diese Erweiterung darf die Dokumentation keine assemblyweite Indirektions- oder Drittbibliothekssicherheit behaupten.

## Schluss

Die zweite Korrekturrunde hat die direkten Durchlauf-2-Befunde überwiegend real behoben: Fehlerzellen sind in allen Feldern fail-closed, normale Formel-Fixtures werden verworfen, der Alias-/P/Invoke-Direktfall wird auf Metadatenebene erkannt, und die Fixture-Metadaten sind nachvollziehbar bereinigt. Die finale unabhängige Prüfung widerlegt jedoch die beiden zentralen Vollständigkeitsbehauptungen dieser Korrekturen mit ausgeführten Gegenproben. Deshalb bleibt das Ergebnis auch im dritten und finalen Abnahmedurchlauf: **Abweichungen gefunden**.
