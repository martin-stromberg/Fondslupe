# Abnahmeprüfung – Entwicklungsschritt 6

## Gesamturteil

**Abweichungen gefunden**

Die fachliche Kernimplementierung ist überwiegend stark: Ich konnte die Golden-Fixture unabhängig mit Python/xlrd lesen und die Adapterausgabe aller 1290 Positionen vollständig, reihenfolgenstabil und ohne eine einzige Abweichung gegen das Rohdokument vergleichen. Die behaupteten Testzahlen, Coverage, PR-Checks und die wichtigsten kontrollierten Fehler sind reproduzierbar. Die reale HSBC-Verifikation ist korrekt als externer Restnachweis registriert.

Die Abnahme ist dennoch nicht sauber, weil erstens der projektübergreifende Orchestrierungs-Gate erneut nicht eingehalten ist (Schritt 6 steht im GitHub-Project und in `steps.md` weiterhin auf `Offen`, ohne konkreten PR-Verweis), zweitens eine eigene Typmutation einer ISIN-Zelle still Daten verliert statt kontrolliert zu scheitern und drittens der statische Architekturscan für AK 6.7 nicht die behauptete Beweiskraft besitzt. Hinzu kommt ein niedrigschwerer, bereits bestehender Reproduzierbarkeitsdefekt der lokalen Test-Hygiene bei wiederholten Coverage-Läufen.

## unbewiesen

- **Reale HSBC-Einzelverifikation:** Weiterhin extern unbewiesen und korrekt als `offen` in `docs/projects/task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie/pending-verification.md:24` registriert. Erst dieser Nachweis kann Erreichbarkeit, Bot-Schutz-Lage, reales HTTP-Verhalten und Stichtagsfrische auf der Testinstanz beurteilen.
- **Herkunft der Live-Aufzeichnung:** Datei-Hash, Bytezahl und interne XLS-Struktur stimmen exakt zur Provenienz. Die Provenienz ist aber eine selbst erstellte JSON-Beschreibung; sie beweist integritativ die Datei, nicht eigenständig, dass HSBC sie tatsächlich so ausgeliefert hat. Ich habe keinen zusätzlichen Live-Zugriff auf HSBC ausgeführt, weil der reale Verifikationsschritt bewusst extern zurückgestellt ist.
- **Behavioral-Nachweis der echten Gateway-Serialisierung und Größenbegrenzung:** Die Implementierung ist strukturell sichtbar (`SemaphoreSlim`, 32-MiB-Grenze), aber nicht behavioral getestet; die Implementierungsdokumentation sagt das in `docs/features/task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-6-adapter-spi-hsbc/test-results.md:52` selbst ehrlich. Der adapterseitige Einmalabruf ist dagegen behavioral bewiesen.

## kaputt

- **Wiederholte Coverage-Läufe im selben Arbeitsbaum sind lokal nicht stabil.** Aus sauberem Zustand erhielt ich 233/233. Ein unmittelbarer zweiter Coverage-Lauf scheiterte mit 232/233, weil `RepositoryHygieneTests` auch ignorierte, nicht committete Coverage-Artefakte unter `TestResults/` einliest und darin maschinell lokale Repository-Pfade findet. Das ist keine Schritt-6-Produktcode-Sabotage und erklärt den ersten scheinbaren Fehlschlag in dem bereits benutzten Worktree, ist aber ein realer lokaler Testinfrastrukturdefekt.

## unbekannt / Restrisiken und Grenzen

- **Semantische Positionsmanipulationen werden nur aggregat erkannt.** Eine von mir erzeugte Mutation mit negativem Aktien-Gewicht bei ausgeglichener Gesamtsumme wurde importiert; eine Mutation mit derselben ISIN in zwei Zeilen bei ausgeglichener Gesamtsumme wurde mit 1291 Positionen importiert; eine textuelle Positions-ISIN mit falscher Luhn-Prüfziffer wurde unverändert übernommen. Das verletzt die wörtlichen AK 4.3/6.3 nicht eindeutig, weil nur Gewichtssumme, Leere, Stichtag und strukturelle Parsefehler gefordert sind und das Original selbst 37 negative Cash-/Abrechnungspositionen enthält. Es bleibt aber ein Datenwahrheitsrestrisiko für A8: Zeilenweise falsche Vorzeichen, Duplikate, fehlerhafte Positionskennungen oder Umverteilungen bei gleicher Summe werden nicht erkannt. Der typveränderte numerische ISIN-Fall ist dagegen keine bloße Residualunsicherheit, sondern als Abweichung 2 bewertet.
- **Vollständigkeit des ersten Imports ist nicht beweisbar.** Das Löschen der letzten Nullgewicht-Zeile oder einer sehr kleinen Zeile erzeugte jeweils einen importierbaren Snapshot mit 1289 Positionen. Beim ersten Snapshot fehlt die Zeilenbaseline; die 50-%-Regel greift erst später. Das ist eine im Projektplan angelegte Grenze, keine Implementierungslüge, aber wichtig für die Interpretation von „vollständig“: Vollständigkeit ist hier nur für die bekannte Golden-Fixture bewiesen, nicht für jede beliebige zukünftige HSBC-Datei.
- **Zusätzliche trailing Spalten werden akzeptiert.** Meine Mutation mit einer neunten Spalte wurde unverändert importiert. Die acht bekannten Spalten bleiben in exakter Reihenfolge; das ist fachlich backwards-kompatibel, aber strenger struktureller Wandel wird nicht zwingend verworfen.
- **Die Fixture war zum Aufzeichnungszeitpunkt bereits fachlich alt.** Stichtag 2026-12-09, Aufzeichnung 2026-12-31: 22 Kalendertage. Der erfolgreiche Import wird daher nur mit kontrollierter Zeit 2026-12-12 gezeigt; bei realer Aufzeichnungszeit lehnt die Validierung korrekt ab. Das ist ehrlich registriert, bedeutet aber auch, dass der reale HSBC-Importpfad mit erfolgreicher Persistenz noch nie realzeitnah ausgeübt wurde.
- **Die Original-XLS enthält personenbezogene Metadaten.** Im BIFF-Write-Access-Bereich steht bei Byteoffset 555 eine vollständige personenbezogene HSBC-E-Mail-Adresse (lokaler Teil `sanjay2.r`, Domain `hsbc.co.in`; hier bewusst nicht erneut vollständig abgedruckt). Das ist kein lokaler Infrastrukturhinweis, kein Token und keine Testinstanzinformation im Sinn des wörtlichen Hygiene-Gates, aber eine öffentlich commitete personenbezogene Metadaten-Spur. Sie sollte zumindest bewusst entschieden werden. Die Mutationsfixtures enthalten diese Zeichenkette nicht mehr.
- **Roh-SHA-256 geht nicht in die Persistenz ein.** `NormalizedAdapterSnapshot` enthält `RawFormat`, Bytezahl und SHA-256 (`src/Fondslupe.Web/Adapters/HsbcHoldingsAdapter.cs:100-112`). Der Übergang in `SnapshotImport` (`IssuerAdapterRetrievalService.cs:108-117`) verwirft diese Rohmetadaten wieder; der persistente Snapshot enthält Quelle/URL/Stichtag, aber nicht den SHA-256 der Rohdatei. AK 6.5 verlangt den Hash nicht, für die forensische A7-Nachvollziehbarkeit ist das aber schwächer als die PR-Formulierung „SHA-256 in jedem Ergebnis“ nahelegt.
- **„Prozessweite“ Serialisierung gilt nur über die eine DI-Singleton-Instanz.** Das Semaphor ist instanzbezogen (`HttpIssuerEgressGateway.cs:20,52`). Die Produktiv-DI registriert das Gateway als Singleton (`Program.cs:41`), daher ist der vorgesehene Pfad abgedeckt. Mehrere manuell erzeugte Gateway-Instanzen wären aber nicht prozessweit serialisiert.

## Ergebnis

Geprüft wurde der tatsächliche PR-#11-Head `fa3e880e52c76a73c933703554455e10decfc776` gegen Base `465c188815ca09a9fd4b0d1913fd8cd4275121a2`; Merge-Base ist dieselbe Base, der PR ist Draft und `mergeStateStatus = CLEAN`. Der Diff umfasst 36 Dateien mit 1986 Einfügungen und 3 Löschungen. `git diff --check` war sauber.

AK 6.1, 6.2, 6.4, 6.5, 6.6 und 6.8 sind nach meinem Befund erfüllt. AK 6.3 ist in den mitgelieferten Kernfällen erfüllt, aber nicht vollständig robust gegen typveränderte Zellen: Eine numerisch typisierte ISIN-Zelle wird still zu `null`, statt kontrolliert verworfen zu werden. AK 6.7 ist formal vorhanden und der aktuelle HSBC-Adapter ist bei manueller Prüfung netzfrei, aber der scanbasierte Nachweis selbst ist nicht stark genug für das wörtliche „weist nach“. Die Orchestrierungsabweichung ist unabhängig davon eindeutig.

## Abweichungen

| # | Schwere | Bereich | Befund |
|---|---|---|---|
| 1 | **mittel** | Projektübergreifender Schritt-Gate / Orchestrierung | Das projektbezogene GitHub-Project (`PVT_kwHODpYI9M4BxkOt`, Projektnummer 6) enthält genau ein Item „Schritt 6: Adapter-SPI und HSBC-Verifikationsadapter“ mit Feld `Status = Offen`; erwartet ist während des aktiven Milestone-PRs `In Arbeit`. Der Itemtext sagt weiterhin nur, der Milestone-Pull-Request werde bei Schrittbeginn verlinkt, und nennt PR #11 nicht. `steps.md:12` zeigt ebenfalls `Offen`. Der Projektplan verlangt dagegen synchronen Status plus konkreten Milestone-PR-Verweis (`project-plan.md:396`). |
| 2 | **mittel** | AK 6.3 / typveränderte Positionszellen | Meine eigene Mutation mit numerisch typisierter erster ISIN-Zelle wurde nicht als beschädigte/strukturell veränderte Datei verworfen. Der Adapter interpretierte die Position weiterhin als Apple-Zeile, setzte ihre ISIN aber still auf `null` und importierte alle 1290 Positionen erfolgreich. Ursache ist die typblinde Textextraktion (`GetCellText(... ) as string`, `HsbcHoldingsAdapter.cs:229-237,277-281`): Nicht-stringtypisierte ISIN-/Namens-/Länder-/Währungszellen werden wie nicht gelieferte optionale Felder behandelt. Das ist genau die Art stiller Datenverlust/Teilauslassung, die AK 6.3 bei beschädigten oder strukturell veränderten Fixtures verhindern soll. Eine textuelle Positions-ISIN mit falscher Luhn-Prüfziffer wurde zusätzlich ungeprüft übernommen; letzteres ist nicht wörtlich gefordert, verstärkt aber das semantische Restrisiko. |
| 3 | **mittel** | AK 6.7 / Beweiskraft des Architekturscans | `AdapterArchitectureTests` ist eine nützliche Heuristik, aber kein ausreichender Nachweis. Die Verbotsliste enthält kein `WebClient` und kein DNS-Primitive (`AdapterArchitectureTests.cs:12-24`); gescannt wird nur die oberste Dateiebene (`:43`); die Suche ist eine contiguous-string-Suche (`:56-63`) und erkennt reflektierte oder zur Laufzeit zusammengesetzte Typnamen sowie whitespace-obfuskierte `Process . Start`-Formen nicht. Auch die direkte Instanzierung einer zweiten `HttpIssuerEgressGateway` in einem Adapter würde nicht erkannt, obwohl dadurch die vorgegebene Gateway-Instanz umgangen werden kann. Der repo-weite Guard deckt `WebClient` ebenfalls nicht ab (`NetworkUsageGuardTests.cs:10-19`). Der aktuelle HSBC-Adapter ist manuell netzfrei; der Scan beweist die geforderte Eigenschaft aber nicht allgemein. |
| 4 | **niedrig** | Testinfrastruktur / Reproduzierbarkeit | `RepositoryHygieneTests` behauptet committed Dateien zu prüfen, enumeriert aber faktisch alle Dateien außer `.git`, `bin`, `obj` und `node_modules` (`RepositoryHygieneTests.cs:35-59`) und schließt `TestResults/` nicht aus. Dadurch schlägt ein zweiter Coverage-Lauf im selben Arbeitsbaum wegen der zuvor erzeugten, ignorierten Coverage-XML mit lokalen Pfaden fehl. Frisch reproduzierbar sind 233/233; im Entwicklungsworkflow ist der Lauf nicht wiederholbar. |

## Externe Verifikation ausstehend

| # | AK/Bereich | Ausstehender Nachweis | Registrierung |
|---|---|---|---|
| 1 | AK 6.6 / reale HSBC-Einzelverifikation | Nach Owner-Merge/Paketverfügbarkeit: genau ein bewusster kopfloser Abruf für `IE00B4X9L533` über die Gateway-Stelle auf der Testinstanz, Beobachtung von HTTP-Verhalten/Bot-Schutz, Format, Stichtagsfrische und Protokoll, Nachweis keiner Mehrfach-/Massenabfragen; veralteter Stichtag muss kontrolliert verworfen werden | `pending-verification.md:24`, Status `offen` |

Die früheren Einträge in `pending-verification.md` sind unbeschädigt; der Schritt-6-Eintrag wurde als einzige fachliche Änderung dieser Datei hinzugefügt.

## Fixture-Integrität im Detail

### Unabhängige Rohanalyse der Golden-Fixture

Ich habe `tests/Fondslupe.Tests/Holdings/Fixtures/hsbc-ie00b4x9l533-holdings-2026-12-31.xls` nicht über den Implementierungscode, sondern direkt mit Python/xlrd 2.0.2 gelesen:

- genau ein sichtbares Sheet `Report`; keine weiteren Sheets, keine ausgeblendeten Zeilen oder Spalten, keine merged cells;
- 1297 Zeilen insgesamt: Zeilen 1–6 Metadaten/Leerzeilen, Zeile 7 Header, Zeilen 8–1297 exakt 1290 nichtleere Datenzeilen;
- keine Leerzeile im Datenbereich, keine Footer- oder Summenzeile;
- Datum in Zeile 3/Spalte B als Excel-Serial `46365` = **2026-12-09**;
- Gewichtssumme unabhängig nachgerechnet: **99,99988 %**;
- 105 Positionen ohne ISIN, 100 ohne Land, 0 ohne Währung, 0 ohne Namen;
- keine doppelten nichtleeren ISINs, keine doppelten nichtleeren CUSIPs, keine doppelten Positionsnamen; alle 1185 nichtleeren Positions-ISINs bestehen die Luhn-Prüfziffer;
- 37 negative Gewichte, 15 Nullgewichte, Minimum -4,79746 % (`Capital Cash Ctrl Class C`), Maximum 5,95402 % (Apple);
- SHA-256 selbst berechnet: `50284e06bd64a9ed14724360a248b37cd598a285786cf608b0eee1bb78cc79dc`, exakt gleich Provenienz und Adapterausgabe; Bytezahl 243200 stimmt;
- Compound-File-Struktur: nur `Workbook`, `SummaryInformation` und `DocumentSummaryInformation`; kein `ObjectPool`, keine VBA-/Macro-/HTTP-Zeichenketten gefunden.

### Vollvergleich Rohdokument gegen Adapterausgabe

Ich habe den Produktivadapter in einem temporären, netzfreien Harness außerhalb des Repositories mit einem zählenden Gateway-Double ausgeführt und jede ausgegebene Position gegen die unabhängig gelesenen XLS-Zellen verglichen:

- Gateway-Aufrufe: **1**;
- Positionen Adapter/XLS: **1290/1290**;
- exakte geordnete Gleichheit von ISIN, Name, Gewicht, Land und Währung über alle 1290 Positionen: **ja, 0 Abweichungen**;
- Ticker, Sektor und Asset-Klasse: bei allen 1290 Positionen `null`;
- Gewichtssumme der Adapterausgabe: **99,99988**;
- Quelle `hsbc`, dokumentierte URL, Stichtag `2026-12-09`, Rohformat `xls`, Bytezahl und SHA-256 korrekt.

Willkürliche Stichproben aus dem Vollvergleich:

| Pos. | XLS-Zeile | ISIN | Name | Gewicht % | Land | Währung | Ergebnis |
|---:|---:|---|---|---:|---|---|---|
| 1 | 8 | US0378331005 | Apple Inc | 5,95402 | United States | USD | exakt |
| 2 | 9 | US5949181045 | Microsoft Corp | 3,73732 | United States | USD | exakt |
| 3 | 10 | US67066G1040 | NVIDIA Corp | 3,51840 | United States | USD | exakt |
| 10 | 17 | US88160R1014 | Tesla Inc | 1,15519 | United States | USD | exakt |
| 100 | 107 | JP3970300004 | Recruit Holdings Co Ltd | 0,17195 | Japan | JPY | exakt |
| 333 | 340 | GB00BM8PJY71 | NatWest Group PLC | 0,06601 | United Kingdom | GBP | exakt |
| 500 | 507 | US45687V1061 | Ingersoll Rand Inc | 0,04016 | United States | USD | exakt |
| 777 | 784 | HK0006000050 | Power Assets Holdings Ltd | 0,01967 | Hong Kong | HKD | exakt |
| 1000 | 1007 | NO0005052605 | Norsk Hydro ASA | 0,01022 | Norway | NOK | exakt |
| 1185 | 1192 | leer | Elia Group Sa/Nv Eur Npv Rights | 0,00000 | Belgium | EUR | exakt, ISIN bleibt leer |
| 1290 | 1297 | leer | Usd Distribution Payable | 0,00000 | leer | USD | exakt, ISIN/Land bleiben leer |

Damit ist der gefährlichste Integritätspunkt für diese konkrete Fixture aus meiner Sicht gut abgedeckt: Der Adapter verliert in der Golden-Fixture keine Zeile, erfindet keine Felder und verändert die Reihenfolge nicht.

### Mutationen der mitgelieferten Fixtures

Die behauptete mechanische Ableitung habe ich zellweise gegen das Original geprüft:

- `hsbc-mutated-changed-columns.xls`: exakt ein Zellunterschied, Zeile 7 Spalte H `Weighting` → `Weightings`; alle anderen Werte gleich;
- `hsbc-mutated-missing-date.xls`: exakt ein Zellunterschied, Zeile 3 Spalte B entleert; alle anderen Werte gleich;
- `hsbc-mutated-empty-table.xls`: Metadaten und Header unverändert, alle 1290 Datenzeilen entfernt.

## Eigene Fehler-Injektionen

Ich habe eigene, nicht im Repository vorhandene XLS-Mutationen mechanisch aus der Golden-Fixture erzeugt und durch den Produktivadapter plus realen SQLite-Validierungs-/Persistenzpfad mit Gateway-Double laufen lassen:

| Eigene Mutation | Beobachtetes Ergebnis | Einordnung |
|---|---|---|
| Stichtag 2027-01-01 bei kontrollierter Zeit 2026-12-12 | `ValidationRejected`, `future-reference-date`, kein Snapshot | kontrolliert verworfen |
| Stichtag 2026-11-01 | `ValidationRejected`, `reference-date-too-old`, kein Snapshot | kontrolliert verworfen |
| Gewichtssumme etwa 150 % | `ValidationRejected`, `weight-sum-out-of-range`, kein Snapshot | kontrolliert verworfen |
| Text statt Zahl in einem Gewicht | `AdapterFailed`, `invalid-format`, kein Snapshot | kontrolliert verworfen |
| numerischer Typ in erster ISIN-Zelle | **importiert**, Apple-Zeile mit `Isin = null` | **unkontrollierter stiller Datenverlust, Abweichung 2** |
| textuelle Positions-ISIN mit falscher Luhn-Prüfziffer | **importiert**, fehlerhafte ISIN unverändert übernommen | nicht wörtlich gefordert, semantisches Restrisiko |
| Text-Footer ohne numerisches Gewicht | `AdapterFailed`, `invalid-format`, kein Snapshot | kontrolliert verworfen |
| `Total`-Footer mit Gewicht 99,99988 | `ValidationRejected`, `weight-sum-out-of-range`, kein Snapshot | kontrolliert verworfen |
| negatives Aktiengewicht, aber Gesamtsumme ausgeglichen | **importiert**, 1290 Positionen | keine Pflichtverletzung, aber semantisches Restrisiko |
| dieselbe ISIN auf zwei Zeilen, Gesamtsumme ausgeglichen | **importiert**, 1291 Positionen | keine Pflichtverletzung, aber Duplikatrestrisiko |
| 32767 Zeichen langer Positionsname | **importiert**, Länge blieb 32767 | robust; keine Regelverletzung |
| Unicode/Emoji `Nächste Größe €  😀`, `Üland`, `€UR` | **importiert**, Zeichen blieben exakt erhalten | Encoding robust |
| neunte trailing Spalte | **importiert**, 1290 Positionen | strukturelle Toleranz, siehe Restrisiko |
| letzte Nullgewicht-Zeile gelöscht | **importiert**, 1289 Positionen | Erstimport-Vollständigkeitsgrenze |
| eine sehr kleine Datenzeile gelöscht | **importiert**, 1289 Positionen | Erstimport-Vollständigkeitsgrenze |

Zusätzlich bestätigten die Repository-Tests beziehungsweise meine Codeprüfung die mitgelieferten Injektionen: beschädigte OLE-Magie und JSON-Bytes → `invalid-format`; 50 % abgeschnittene Datei → kontrollierte `AdapterException`; geänderte Spalten → `changed-columns`; leere Tabelle → `empty-table`; fehlender Stichtag → `missing-reference-date`; HTTP 403 → `http-error-status`; Timeout → `egress-timeout`; jeweils ohne Teildaten und ohne Retry.

## Emittentenerkennung – eigene Proben

Über denselben temporären Produktivpfad:

| Eingabe | Ergebnis | Gateway-Aufrufe |
|---|---|---:|
| `IE00B4X9L533` | `Imported` | 1 |
| `ie00b4x9l533` | nach Normalisierung `Imported` | 1 |
| `IE00B4X9L541` (gleicher IE-/HSBC-naher Präfix, gültige andere Prüfziffer) | `Unsupported`, `no-adapter-for-issuer` | 0 |
| `GB00B4X9L533` (gleicher Rumpf, anderer Länderraum) | `Unsupported` | 0 |
| `IE00B0M63177` | `Unsupported` | 0 |
| `US0378331005` | `Unsupported` | 0 |
| ` IE00B4X9L533 ` mit Leerzeichen | `InvalidIsin` | 0 |
| 13 Zeichen `IE00B4X9L5330` | `InvalidIsin` | 0 |

Das ist streng und schätzungsfrei. Zugleich bedeutet es: Der Adapter „erkennt“ HSBC nicht emittentenweit, sondern unterstützt genau die eine explizit verifizierte ISIN (`HsbcHoldingsAdapter.cs:55-60`). Angesichts der nicht in der ISIN kodierten Emittentenzugehörigkeit ist das eine vertretbare, besonders konservative Schritt-6-Auslegung; weitere HSBC-ISINs werden bewusst als unsupported behandelt.

„Mehrdeutigkeit fail-closed“ ist in Schritt 6 natürlich nur als Konfigurationsfehler erreichbar, etwa wenn zwei Adapterinstanzen dieselbe ISIN beanspruchen. Der Resolver wirft dann `InvalidOperationException` (`IssuerAdapterResolver.cs:24-34`); der Ausführungspfad wandelt das in `AdapterFailed` um (`IssuerAdapterRetrievalService.cs:81-85`). Mit dem einen Produktivadapter kann im normalen Lauf keine Mehrdeutigkeit entstehen.

## Kettenglieder A5–A8

| Glied | Bewertung | Unabhängiger Befund |
|---|---|---|
| A5 Emittentenerkennung | **lokal erfüllt** | Explizite Einzelerkennung, unknown ohne Netz als `unsupported`, Mehrdeutigkeit fail-closed. Die Einengung auf genau eine verifizierte ISIN ist konservativ und schätzungsfrei, aber keine emittentenweite HSBC-Abdeckung. |
| A6 Egress-Gateway | **lokal weitgehend erfüllt, real ausstehend** | Der Adapter macht genau einen GET über die übergebene Gateway-Naht; keine Scans/Retries. Die Produktiv-Gateway-Stelle erzwingt HTTPS/Userinfo-Verbot/keine Redirects/Größenbegrenzung und serialisiert im vorgesehenen Singleton-Pfad. Verhaltensnachweis und reale Bot-/HTTP-Lage fehlen noch; der statische Scan ist wie beschrieben schwächer als behauptet. |
| A7 Rohbestand | **fixture-seitig erfüllt, produktiv forensisch eingeschränkt** | Original-Fixture, Provenienz und Mutationsprovenienz sind intern konsistent; Rohformat/Bytes/SHA-256 entstehen im normalisierten Speicherergebnis. Der produktive append-only Snapshot persistiert den Roh-SHA-256 jedoch nicht; die Live-Herkunft der Provenienz ist nicht unabhängig beweisbar. |
| A8 Normalisierung | **für die Golden-Fixture sehr stark, aber nicht vollständig robust** | Alle 1290 Positionen exakt und geordnet verglichen, keine erfundenen Felder. Verbleibende Grenzen: typveränderte Textzellen können still zu `null` werden; keine semantische Duplikat-/Vorzeichen-/Positions-ISIN-Prüfung und keine Vollständigkeitsgarantie eines erstmaligen zukünftigen Imports bei kleinen Zeilenverlusten. |

## AK-weise Bewertung

| AK | Bewertung | Unabhängiger Befund |
|---|---|---|
| 6.1 | **erfüllt** | Explizite Einzeltreffererkennung, kein Treffer ohne Schätzung, null Gateway-Aufrufe bei Unknown/Invalid; Mehrdeutigkeit fail-closed. Eigene Länderraum-/Präfix-Proben siehe oben. |
| 6.2 | **erfüllt** | Vollständiger unabhängiger 1290-Positionsabgleich ohne Abweichung; Stichtag, leere Felder und Gewichtssumme stimmen. |
| 6.3 | **Abweichung im Robustheitsrand** | Beschädigte Dateien, leere Tabellen, Spaltenumbenennungen, fehlende/veraltete/zukünftige Stichtage und extreme Gewichtssummen werden kontrolliert verworfen. Die eigene Typmutation einer ISIN-Zelle zeigt aber stillen Datenverlust statt kontrolliertem Fehler (Abweichung 2). Semantische Gleichsummen-Manipulationen und Erstimport-Zeilenverlust sind zusätzliche Grenzen der projektdefinierten Validierung. |
| 6.4 | **erfüllt im adapterseitigen Nachweis** | Genau ein Gateway-GET in `HsbcHoldingsAdapter.cs:74-89`; keine Schleifen über Listen, keine Follow-ups, keine Retries. Gateway-Redirectverbot und Serialisierung sind strukturell vorhanden, aber nicht behavioral getestet. |
| 6.5 | **erfüllt** | Selbstbeschreibung enthält Name, Emittent, Quellentyp, URL-Template, Coverage und Version (`HsbcHoldingsAdapter.cs:45-52`). Normalisiertes Ergebnis enthält Quelle, URL und Stichtag (`:100-112`). SHA-256 ist ebenfalls im normalisierten Speicherergebnis, wird aber nicht persistent fortgeschrieben. |
| 6.6 | **erfüllt lokal; extern ausstehend** | Produktiv-DI registriert Gateway, Adapter, Resolver und Service (`Program.cs:41-44`); `AdapterHostWireabilityTests` nutzt die echte Composition Root mit Testdouble und importiert headless. In Produktion ist der Scheduler weiterhin inert (`FundRetrievalContracts.cs:14-24`), kein automatischer Abruf läuft bereits. Reale Ausführung ist korrekt extern registriert. |
| 6.7 | **Abweichung in der Beweiskraft** | Aktueller Adapter manuell netzfrei, Scan vorhanden und grün; aber Scanlücken siehe Abweichung 3. |
| 6.8 | **erfüllt** | Die Dokumentation in `docs/help/adapter-spi-hsbc.md:91-122` ist konkret und differenziert. Meine öffentliche Nachprüfung bestätigte: MIT-Lizenz, sechs genannte Emittenten, keine HSBC-Abdeckung, Retry/Stale-Cache-Verhalten wie beschrieben. Keine Paket-/Codeabhängigkeit entstanden. |

## Standard- und Sicherheitsnachweise

| Bereich | Unabhängiger Befund |
|---|---|
| .NET-Tests | Nach Bereinigung der ignorierten alten `TestResults/` im Prüfworktree: `dotnet test Fondslupe.slnx --configuration Release --collect:"XPlat Code Coverage"` mit **233/233 erfolgreich**, 0 Fehler, Exit 0. Der erste Lauf im verschmutzten Arbeitsbaum zeigte den oben beschriebenen Hygiene-Artefaktfehler. |
| Coverage | Cobertura: `line-rate 0.9117`, 3761/4125 Zeilen = **91,18 %**, gerundet die behaupteten **91,2 %**; Branch-Rate 80,72 %. |
| Node-Tests | `npm run test:release`: **33/33 erfolgreich**, 0 Fehler. Node v24.15.0, npm 11.10.0. |
| Format | `dotnet format Fondslupe.slnx --verify-no-changes`: Exit 0. |
| PR-Checks | `gh pr checks 11`: alle sieben Checks `pass` (`pr-static-quality`, `pr-build-test`, `pr-security-scan`, `pr-package-build`, `pr-package-smoke`, `pr-package-smoke-linux`, `pr-package-smoke-windows`); `mergeStateStatus = CLEAN`, Draft. |
| Paketverwundbarkeiten | `dotnet list Fondslupe.slnx package --vulnerable --include-transitive`: keine anfälligen Pakete für alle vier Projekte. |
| ExcelDataReader | Version 3.9.0 ist aktuell stabile Version; NuGet-nuspec enthält `<license type="expression">MIT</license>` und leere net8-Dependency-Gruppe. Öffentliche Advisories/deps.dev zeigten keine direkte bekannte Verwundbarkeit. XLS-Parsing bleibt grundsätzlich fehleranfälliger Binärparser, aber die Gateway-Eingabe ist auf 32 MiB begrenzt und die Fixture selbst enthielt keine Makro-/Objektstreams. |
| Lizenzdokumentation | `docs/features/task/.../schritt-6-adapter-spi-hsbc/license-check.md` dokumentiert Version, MIT-Lizenz, transitive Laufzeitabhängigkeiten und die Nichtübernahme der Community-Referenz nachvollziehbar. |
| Repo-Hygiene im Diff | Der CI-Hygiene-Scan ist grün; ich fand keine lokalen Pfade, Tokens oder Testinstanzdetails in committeten Schritt-6-Textartefakten. Die personenbezogene E-Mail in der Binärfixture ist oben separat als Restrisiko benannt. |
| Netzunabhängigkeit | Die automatisierten Tests nutzen Fixture-Dateien und Gateway-Doubles. Manueller produktiver Scan der Adapterquellen fand Netzprimitive ausschließlich in `HttpIssuerEgressGateway.cs`; `HsbcHoldingsAdapter.cs`, Resolver und Retrieval-Service enthalten keine direkten Netzclients. |

## Hinweise zur Prüfmethodik

- Ich habe mich nicht auf PR-Text oder Lifecycle-Selbstauskünfte verlassen: Plan-AKs, Produktivcode, Tests, XLS-Rohbytes, Fixture-Mutationen, eigene semantische/strukturelle Mutationen, eigenes Retrieval-Harness, SQLite-Verhalten, GitHub-Checks und GitHub-Project wurden getrennt geprüft.
- Das temporäre Harness lag außerhalb des Repositories und nutzte ein zählendes Gateway-Double; es führte keinerlei Netzaufrufe aus. Die mutierten Dateien wurden nur im Benutzer-Tempverzeichnis erzeugt.
- Ignorierte `TestResults/` im Prüfworktree wurden zur Reproduktion eines sauberen Testlaufs gelöscht; das betrifft keine committeten Dateien. Abgesehen von diesem Bericht wurden keine Repository-Dateien verändert und nichts wurde committet.
- Die fachliche Adapterimplementierung ist nach meinem Befund grundsätzlich nahe an der verbleibenden realen Einzelverifikation. Vor einer vollständigen Schritt-Freigabe sollten jedoch die Orchestrierung korrigiert, die stille Typverlust-Lücke bei Positionszellen geschlossen und die AK-6.7-Scanlücken behoben oder jeweils ausdrücklich anders entschieden werden.
