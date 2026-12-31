# Code-Review — Schritt 5

## unbewiesen

- Dieses Review entstand im selben Entwicklungslauf und ist keine unabhängige Instanz. Es wurde dennoch als eigene Prüfrolle gegen Enddiff, Sicherheitsgrenzen, Fehlerpfade, Testseams, Parallelität, Persistenzverhalten und öffentliche Repository-Hygiene ausgeführt.
- Die externe Testinstanz und damit AK 5.9 liegen außerhalb dieses Code-Reviews.
- PR-CI-Läufe wurden im Verlauf wiederholt vollständig grün beobachtet. Der jeweils finale Head-Status ist wegen der Post-Commit-Natur von CI dem Draft-PR zu entnehmen und wird nicht selbstreferenziell in diesem Artefakt behauptet.

## kaputt

Keine bekannten kaputten Codepfade im Endstand.

## unbekannt

Keine offenen technischen Fragen.

## Ergebnis

**Status:** Bestanden; keine bekannten verbleibenden Implementierungsdefekte im lokalen Vertragsmeilenstein.

## Architekturprüfung

- **Schichtentrennung:** `FundApiEndpoints` enthält nur HTTP-Einstieg, Sicherheitsreihenfolge, ISIN-Ablehnung und kontrollierte Fehlerabbildung. `FundContractService` bildet den fachlichen Vertrag aus persistenten Fakten. `HoldingsSnapshotService` bleibt der einzige Persistenz- und Zustandskern. Es gibt keine zweite Fondsregistrierung und keine zweite Zustandslogik.
- **Fail-closed-Reihenfolge:** Client-Token, Lebenszyklus, Scope und IP-Regeln werden vor ISIN-Validierung und vor jeder Registrierung ausgewertet. Dadurch kann ein unberechtigter Client nicht einmal durch ungültige oder gültige ISIN-Anfragen fachliche Seiteneffekte auslösen.
- **Idempotente Persistenz:** Die Registrierung nutzt das vorhandene `INSERT ... ON CONFLICT DO NOTHING` über `EnsureFund`. Parallelität wird durch SQLite-Eindeutigkeit statt durch spekulative Anwendungssperren gelöst. Ein separater Integrationstest startet die Parallelanfragen tatsächlich auf einer bislang unbekannten ISIN.
- **Kein Hintergrundmodell:** Es wird kein `IHostedService`, kein Timer, kein Kanal, keine Auftragstabelle und keine Hintergrundverarbeitung für ISIN eingeführt. Die einzige neue Retrieval-Boundary ist eine inerte Schnittstelle/Implementierung, damit Schritt 7 später eine ausdrückliche Stelle statt einer Parallelarchitektur besitzt.
- **Datenwahrheit:** Die API liest Snapshotmetadaten und Positionen ausschließlich aus dem append-only-Kern. Fehlende Snapshots bleiben `null`; `positions = null` bedeutet nach Vertrag „kein Datenbestand“, nicht „leeres Portfolio“.
- **Zustandsunabhängige Datenbestandsauskunft:** `holdingsAvailable` wird aus `GetLatestValidSnapshot` abgeleitet und nicht aus dem lifecycle-artigen `state`. Dadurch kann ein vorhandener letzter valider Snapshot auch bei `stale` oder `unsupported` als Datenbestand sichtbar bleiben, ohne Frische oder Unterstützung zu behaupten.

## Sicherheitsprüfung

- **Token/Scope/IP:** Die Endpunkte rufen denselben `ClientAccessEvaluator` wie die bestehenden geschützten Update-Endpunkte. Der Test belegt fehlendes Token (`401`), fehlenden Scope (`403`), IP-Regelverletzung (`403 CLIENT_IP_FORBIDDEN`) und Widerruf (`401`) sowie die zugehörigen Auditzeilen.
- **Keine Secret-Echos:** Ungültige ISIN und Persistenzfehler echoen weder Authorization-Header noch Clientdaten noch rohe Ausnahmetexte. `INVALID_ISIN` und `FUND_STORE_UNAVAILABLE` sind konstante maschinelle Fehler ohne angreiferkontrollierte Zeichen.
- **SQL:** Der neue Code fügt keine dynamische SQL-Zusammensetzung hinzu. Die verwendeten Schritt-4-Operationen bleiben parametrisiert. Test-SQL dient nur der Kontrolle und gehört nicht zum Produktivpfad.
- **Audit:** Erfolgreiche und abgelehnte Zugriffe werden durch die gemeinsame Client-Security-Pipeline protokolliert. Die fachliche ISIN ist nicht Teil des Client-Audits; dadurch wird vermieden, beliebige Pfadwerte als Angreiferdaten in append-only Sicherheitsaudits zu übernehmen.
- **Kein neuer Netzclient:** Der Enddiff enthält weder `HttpClient`, Socket-APIs, Native-Curl-Aufrufe noch ausführbare Abruflogik. `fixture://...` ist ein nicht ausführbarer Test-/Quellschlüssel, keine Netzadresse.

## Fehler- und Randfallprüfung

| Randfall | Endverhalten | Beurteilung |
|----------|--------------|-------------|
| unbekannte gültige ISIN | persistente Registrierung, sofort `pending`, keine Daten | korrekt und nicht blockierend im Sinne fehlender externer Arbeit |
| parallele erste Anfragen | genau eine `funds`-Zeile, konsistente Antworten | durch SQLite-Eindeutigkeit und Integrationstest belegt |
| Groß-/Kleinschreibung | kanonische Großschreibung, keine Duplikate | durch wiederholte lowercase-Anfrage belegt |
| führende/folgende Leerzeichen | `400 INVALID_ISIN` | korrekt, weil der Rohwert nicht exakt zwölf ISIN-Zeichen ist |
| falsche Luhn-Prüfziffer | `400 INVALID_ISIN`, keine Registrierung | durch mehrere negative Prüfzifferbeispiele belegt |
| Client widerrufen nach erfolgreicher Nutzung | nächste Anfrage `401`, auditiert | einheitlich mit bestehender Client-Sicherheit |
| IP-Regel verletzt | `403 CLIENT_IP_FORBIDDEN`, keine Registrierung | einheitlich mit bestehender Client-Sicherheit |
| Persistenzschema für `funds` fehlt | `503 FUND_STORE_UNAVAILABLE`, kein `state` | kontrolliert und ohne Fake-Pending; Regressionstest benennt die Tabelle kontrolliert um |
| vorhandener valider Snapshot | echte Metadaten/Positionen, `available` oder `stale` je nach Zeit | keine Schätzung oder Filterung persistenter Fakten |
| vorhandener Snapshot plus `unsupported` | `unsupported`, aber `holdingsAvailable = true` und reale Snapshotmetadaten | bewusste zustandsunabhängige Datenbestandsauskunft |
| Prozessneustart | Registrierung bleibt, `pending` bleibt ohne Hintergrundjob | durch zweiten Host auf derselben SQLite-Datei belegt |
| gewaltsame Prozessbeendigung unmittelbar nach committeter Registrierung | genau eine Registrierung bleibt lesbar und wird weiterhin als `pending` ausgegeben | durch echten Betriebssystemprozess mit Post-Commit-Markierung und `Kill` belegt |

## Bewertung der kontrollierten Testseams

- **`CountingInitialRetrievalScheduler`:** Das Testdouble wird nachweislich als dieselbe DI-Instanz registriert. Vor den API-Aufrufen erhöht der Test den Zähler einmal direkt und setzt ihn zurück; dadurch ist der Zähler nicht vakuous. Danach bleiben alle API-Pfade ohne Scheduling-Aufruf. Diese Konstruktion ist bewusst konservativ: AK 5.3 verlangt, dass das Hintergrund-Testdouble bei API-Aufrufen ohne Aufruf bleibt. Deshalb wird die Grenze nicht einmal für eine scheinbar harmlose Statusabfrage aufgerufen.
- **Fixture-Snapshotimport:** Der einzige Weg zu `available` im Test ist ein direkter Import über den internen validierten Schritt-4-Kern. Das ist kein Emittentenabruf und kein öffentlicher Produktivpfad. Es prüft ausschließlich, dass die API reale bereits persistierte Daten truthful wiedergibt.
- **`ControlledTimeProvider` im `stale`-Test:** Der Zeitprovider wird host-lokal injiziert. Der Test importiert zur kontrollierten Zeit und lässt dieselbe Hostuhr um 73 Stunden vorlaufen. Die append-only-Validierungstabelle wird nicht manipuliert. Das ist eine kontrollierte Zeitsemantikprobe, kein reales Kalendergatter; ein solches ist in Schritt 5 ausdrücklich nicht anwendbar.
- **Registrierungs-Crash-Probe:** Der bestehende separate Crash-Probe-Prozess erhielt einen kleinen `register`-Modus. Er benutzt denselben produktiven `HoldingsSnapshotService.EnsureFund`, meldet erst nach synchron abgeschlossener Commit-Operation `REGISTERED` und bleibt dann absichtlich aktiv, damit der Test genau an dieser Post-Commit-Grenze den Betriebssystemprozess beenden kann. Danach prüft ein realer API-Host die lesbare `pending`-Registrierung. Die Probe erzeugt keine Snapshots und keinen Hintergrundzustand.
- **`WebApplicationFactory`:** Der Host verwendet die reale Program.cs-Middleware, Endpunktrouting, Client-Security-Pipeline, SQLite-Datei und JSON-Serialisierung. Er ist bewusst in-process und ersetzt daher nicht die externe Paket-/Testinstanzverifikation.

## Im Review gefundene und behobene Punkte

| Befund | Risiko | Korrektur |
|--------|--------|-----------|
| Die ISIN-Normalisierung trimmte umschließende Leerzeichen vor der Längenprüfung. | Ein syntaktisch zu langer Rohtext hätte als gültige ISIN registriert werden können. | Exakte Zwölf-Zeichen-Prüfung ohne Trim; negative Tests für führende und folgende Leerzeichen. |
| Der Paralleltest wärmte die Registrierung zunächst sequenziell an. | Der geforderte Race der ersten Registrierung wäre nicht wirklich geprüft worden. | Parallelaufrufe erfolgen jetzt direkt auf eine frische ISIN; Wiederholungen folgen erst danach. |
| IP-Regeln waren im Endpunkttest nicht belegt. | Ein Integrationsfehler in der einheitlichen Sicherheitskette wäre trotz Scope-/Token-Tests möglich gewesen. | `CLIENT_IP_FORBIDDEN`-Probe inklusive Audit-Assertion ergänzt. |
| `stale`/`unsupported` mit realem Snapshot waren nicht explizit belegt. | Die API hätte persistente Datenbestände in diesen Zuständen versehentlich verstecken oder falsch deuten können. | Kontrollierte Zeitprobe und explizite Unsupported-Probe ergänzt; Verhalten in Vertragsdoku abgesichert. |
| Das Scheduler-Testdouble benötigte einen Nicht-Vakuum-Nachweis. | `Calls == 0` allein hätte auch bei defektem Zähler oder falscher DI-Registrierung bestanden. | `Assert.Same` auf der DI-Instanz und positive Zählerkontrolle mit Reset ergänzt. |
| Das erste vollständige Coverage-Kommando scheiterte an einem älteren ignorierten Coverage-Artefakt mit lokalem Pfad im Arbeitsbaum. | Das war kein Produktivdefekt, aber ein Hinweis auf die Strenge des Repository-Hygiene-Tests. | Ignorierte `TestResults`-Artefakte entfernt und vollständiger Lauf sauber wiederholt; in `test-results.md` dokumentiert. |
| Die Dokumentationsbeispiele ließen zunächst vereinzelte tatsächlich gelieferte Felder aus. | Konsumenten hätten Beispiele ungenau interpretieren können. | Status- und Holdings-Beispiele enthalten jetzt dieselben Grundfelder einschließlich `message` und `evaluatedAtUtc`. |
| Erfolgreiche Zustandsantworten besaßen zunächst keine ausdrückliche Cache-Steuerung. | Spätere echte Zustandsübergänge hätten durch client- oder zwischengespeicherte `pending`-/Bestandsantworten verdeckt werden können. | Erfolgreiche Endpunktantworten erhalten `Cache-Control: no-store`; der Vertrag dokumentiert das und der Erfolgstest prüft den Header. |
| Der Betriebsnachweis zum Prozessabbruch war zunächst nur als geordneter Hostwechsel abgedeckt. | Die geforderte Abbruchsemantik unmittelbar nach Registrierung wäre interpretierbar statt direkt belegt gewesen. | Dedizierter Crash-Probe-Modus; echter Prozess wird nach Post-Commit-Markierung gewaltsam beendet und die Registrierung anschließend über die API nachgewiesen. |

## Bewusst verbleibende technische Einschränkungen

- Der `IFundInitialRetrievalScheduler` ist in Schritt 5 bewusst inert und wird nicht aufgerufen. Er ist keine versteckte Funktionalität, sondern eine explizite zukünftige Grenze für Schritt 7. Ein echter Egress-Gateway-Vertrag existiert erst ab den Adapter-Schritten; hier wäre er nur eine leere Simulation.
- `InvalidOperationException` wird im sehr kleinen Endpunkt-`try` als kontrollierter Persistenz-/Integritätsfehler auf `503` abgebildet. Das betrifft etwa inkonsistente oder beschädigte Datenbankzustände aus dem Snapshot-Core. Es werden keine Ausnahmedetails an den Client gegeben. Programmierfehler außerhalb dieses engen fachlichen Ausführungsblocks werden nicht pauschal abgefangen.
- Die Prüfung des ISIN-Länderpräfixes beschränkt sich auf zwei Buchstaben und prüft keine ISO-Allokation. Das ist dokumentiert und vermeidet einen nicht gepflegten Länderdatenbestand.
- Es gibt keine öffentliche Import- oder Adapterfunktion. Daher entsteht in der realen Schritt-5-Installation durch diese API allein weiterhin kein `available`; genau das ist der Zweck des ehrlichen Vertragsmeilensteins.

## Diff- und Repository-Hygiene

- Keine Tokens, Zugänge, echten Hostnamen, internen URLs, lokalen Maschinendetails oder instanzspezifischen Infrastrukturangaben im committed Enddiff.
- Beispiele verwenden die dokumentierte Test-ISIN `IE00B4X9L533` und nicht ausführbare `fixture://`-Quellen.
- `node_modules`, `TestResults`, Build-/Datenverzeichnisse bleiben uncommitted und ignoriert.
- `git diff --check` ist sauber; die automatisierte Repository-Hygiene-Konvention ist im finalen vollständigen Testlauf bestanden.
- Es wurden keine Produktiv- oder Testpaketabhängigkeiten ergänzt.

## Fazit

Der Enddiff hält die Sicherheits- und Datenwahrheitsgrenzen sauber ein. Die wichtigsten Fehlerfälle sind nicht nur implementiert, sondern verhaltensbasiert belegt. Die bewusst inerte Retrieval-Grenze ist nach AK 5.3 nicht aufgerufen; sie ist kein versteckter Hintergrundmechanismus. Es besteht kein lokaler Implementierungsblocker für die Übergabe zur unabhängigen Abnahme.
