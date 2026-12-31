# Plan-Review — Schritt 5

## unbewiesen

- Diese Prüfung wurde im selben Entwicklungslauf erstellt und ist keine unabhängige Modell-Instanz. Sie wurde dennoch als eigene Endkontrolle gegen die Projektplan-AK 5.1 bis 5.9, den Enddiff, die tatsächlich ausgeführten Kommandos und die öffentliche Vertragsdokumentation geführt.
- AK 5.9 bleibt ein ausdrücklich externer Restnachweis. Lokale In-Process-Tests mit realem HTTP-Routing, echter SQLite-Datei und produktiver Sicherheitskette können die bereitgestellte Testinstanz, einen dort provisionierten Client und die betriebliche Beobachtung des Emittentennetzes nicht ersetzen. Der Punkt ist in `docs/projects/task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie/pending-verification.md` registriert.
- Die lokale Abnahme beweist netzunabhängig, dass dieser Milestone keine Egress- oder Hintergrundpipeline besitzt und keine solche aufruft. Die endgültige prozessbezogene Beobachtung „es entsteht auch im realen Betrieb kein Emittentennetzzugriff“ ist Teil des externen Nachweises.

## kaputt

Keine bekannten kaputten Planelemente im Endstand.

## unbekannt

Keine offenen Planfragen. Die bewussten fachlichen Ausschlüsse (kein Adapter, kein Lazy Loading, keine echten Bestände, keine Issue-Automatik) sind projektplangegeben und keine Unklarheiten.

## Ergebnis

**Status:** Lokal vollständig umgesetzt; AK 5.9 bleibt als externer Betriebsnachweis offen.

## Prüfung der Akzeptanzkriterien

| AK | Ergebnis | Nachweis im Endstand |
|----|----------|----------------------|
| 5.1 | Erfüllt | Eine unbekannte syntaktisch gültige ISIN wird über `EnsureFund` genau einmal in SQLite registriert. Beide Endpunkte antworten sofort mit `200`, `state = "pending"`, `reasonCode = "registered-no-retrieval-pipeline"`, `positions = null` beziehungsweise `latestSnapshot = null`. Test: `UnknownValidIsin_IsRegisteredOnceAndReturnsPendingWithoutInventedData`. |
| 5.2 | Erfüllt | Die Parallelprobe startet erstmals 16 gleichzeitige Statusanfragen auf einer frischen ISIN; danach werden Groß-/Kleinschreibungswiederholungen geprüft. Es bleibt genau eine `funds`-Zeile und ein konsistenter `pending`-Zustand. Test: `RepeatedAndParallelRequests_RegisterExactlyOnceAndReturnConsistentPendingState`. |
| 5.3 | Erfüllt lokal | Der Produktivcode enthält keinen HTTP-/Socket-/Native-Curl-Zugriff für diesen Vertrag und keinen neuen Hintergrunddienst. Die explizite zukünftige Scheduling-Grenze ist inert. Ein zählendes Scheduler-Testdouble ist nachweislich injiziert, funktioniert als positiver Kontrollzähler und bleibt bei allen API-Aufrufen ohne Scheduling-Aufruf. Zusätzlich bleiben Snapshot-, Positions- und Validierungstabellen bei reinen API-Registrierungen leer. |
| 5.4 | Erfüllt | Ohne real validierten Snapshot bleiben Positions- und Snapshotdaten `null`; `available` wird nicht erzeugt. Mit direkt in den internen Kern importiertem Fixture-Snapshot werden nur persistierte Werte zurückgegeben. `stale` und `unsupported` löschen vorhandene persistente Fakten nicht und behaupten keinen Abruf. Tests: `UnknownValidIsin_...`, `ExistingValidatedSnapshot_IsReportedTruthfullyInsteadOfInventedContractData`, `StaleAndUnsupportedStates_KeepExistingSnapshotFactsHonestWithoutTriggeringRetrieval`. |
| 5.5 | Erfüllt | Beide Endpunkte laufen durch `ClientAccessEvaluator` mit exakt `data:read`. Fehlendes Token, fehlender Scope, IP-Regelverletzung und Widerruf werden vor jeder ISIN-Registrierung einheitlich abgelehnt und auditiert. Test: `DataReadScope_IsRequiredAndRevocationIsAuditedUniformly`. |
| 5.6 | Erfüllt | Ein zweiter vollständig neuer Testhost auf derselben SQLite-Datei liefert nach Neustart weiterhin `pending`; zusätzlich wird ein echter Betriebssystemprozess unmittelbar nach seiner committeten Registrierungsmarkierung gewaltsam beendet und die einzelne Registrierung anschließend über die reale API als `pending` wiedergefunden. Es existiert keine Hintergrundjobtabelle und kein zu reaktivierender Auftrag. Tests: `RegistrationAndPendingState_SurviveHostRestartWithoutCreatingBackgroundWork`, `ProcessKillImmediatelyAfterCommittedRegistration_PreservesSinglePendingRegistration`. |
| 5.7 | Erfüllt | Form- und Luhn-Prüfziffer werden vor Persistenz geprüft. Fehlerhafte Werte liefern `400 INVALID_ISIN`, erzeugen keine `funds`-Zeile und erreichen keine Folgeverarbeitung. Führende/folgende Leerzeichen werden nicht stillschweigend akzeptiert. Tests: `IsinValidatorTests`, `InvalidIsinForms_ReturnDistinctBadRequestWithoutRegistrationOrRetrieval`. |
| 5.8 | Erfüllt | `docs/help/isin-api-vertrag.md` beschreibt die Zwischenversion ausdrücklich als nicht fachlich nutzbare Holdings-Datenquelle, definiert `pending` als „registriert, aber noch ohne Abrufpipeline“, erklärt `positions = null` als „kein Datenbestand“ und benennt kompatible spätere Erweiterungsgrenzen. README und Release Notes führen dieselbe Einschränkung. |
| 5.9 | Offen extern | Voraussetzungen sind Owner-Merge, installierbares Paket, Testinstanz und provisionierter Client. Der lokale Schritt ersetzt diese reale Betriebsprüfung nicht; der Restnachweis ist registriert. |

## Umgesetzte Planelemente

- [x] Zwei geschützte GET-Endpunkte unter `/api/funds/{isin}/holdings` und `/api/funds/{isin}/status` sind in `src/Fondslupe.Web/Holdings/FundApiEndpoints.cs` implementiert und in `Program.cs` registriert.
- [x] Die fachliche Vertragsbildung ist von der HTTP-Schicht getrennt in `src/Fondslupe.Web/Holdings/FundContractService.cs`.
- [x] Die ISIN-Prüfung ist eigenständig und testbar in `src/Fondslupe.Web/Holdings/IsinValidator.cs`; sie prüft exakt zwölf Zeichen, erlaubte Zeichenklassen und die Luhn-Prüfziffer.
- [x] Die bestehende SQLite-Registrierung und Zustandsableitung aus Schritt 4 werden wiederverwendet; es gibt keine zweite Fondsregistrierung oder Parallelpersistenz.
- [x] Es gibt eine ausdrücklich inerte zukünftige Scheduling-Grenze in `src/Fondslupe.Web/Holdings/FundRetrievalContracts.cs`. Sie erzeugt keine Arbeit und wird vom Vertragsmeilenstein nicht aufgerufen.
- [x] Der JSON-Vertrag ist in `src/Fondslupe.Web/Holdings/FundApiContracts.cs` maschinell stabil modelliert und enthält die Retrieval-Offenlegung `issuerRequestTriggered = false`, `backgroundJobQueued = false`, `mode = "disabled-no-retrieval-pipeline"`.
- [x] `holdingsAvailable` ist zustandsunabhängig und sagt nur aus, ob ein valider persistenter Snapshot existiert. Dadurch kann die API bei `stale` oder `unsupported` vorhandene persistente Fakten ehrlich weiter ausweisen, ohne Frische oder zukünftige Unterstützung vorzutäuschen.
- [x] Persistenzversagen wird kontrolliert als `503 FUND_STORE_UNAVAILABLE` ohne `state` und ohne Positionsdaten beantwortet. Test: `PersistenceFailure_ReturnsControlledUnavailableErrorInsteadOfFakePendingState`.
- [x] Öffentliche Dokumentation, README, Release Notes und externe Restverifikation sind aktualisiert.
- [x] Draft-PR `#10` gegen `projekt/fondslupe` existiert; die CI des Implementierungsendstands vor Lifecycle-Artefakten ist grün.

## Planabweichungen und bewusste Präzisierungen

- Die Antworten enthalten zusätzlich `holdingsAvailable`. Das ist keine Abweichung von der Datenwahrheit, sondern eine zustandsunabhängige, aus persistenten Fakten abgeleitete Auskunft. Es werden keine Daten erzeugt.
- Der Status-Endpunkt nennt den Metadatenblock `latestSnapshot`, der Holdings-Endpunkt `snapshot`. Diese Benennung ist im Konsumentenvertrag ausdrücklich dokumentiert: Status beschreibt den letzten Stand; Holdings beschreibt den Snapshot, dessen Positionen im selben Dokument enthalten wären.
- `positions` ist bei fehlendem Datenbestand `null`, nicht `[]`. Das verhindert die falsche Interpretation „leeres Portfolio“ und ist dokumentiert.
- Erfolgreiche Antworten erhalten `Cache-Control: no-store`. Das ist eine kleine zusätzliche Vertragsabsicherung, damit spätere echte Zustandsübergänge nicht durch zwischengespeicherte Antworten verdeckt werden.
- Die API besitzt selbst keinen Importpfad. Tests importieren Fixture-Snapshots direkt über den internen Schritt-4-Kern, um die truthful-read-Semantik für spätere reale Daten zu prüfen. Das simuliert keinen Emittentenabruf und verändert den Produktivumfang nicht.
- Es wurden keine Emittentenadapter, keine Egress-Gateway-Implementierung, kein Lazy Loading, keine Hintergrundjobs, keine automatische GitHub-Issue-Erstellung und keine UI ergänzt. Das entspricht den Scope-Ausschlüssen des Projektplans.

## Im eigenen Endreview gefundene und vor Abschluss korrigierte Punkte

| Befund | Bewertung | Korrektur |
|--------|-----------|-----------|
| Die Parallelprobe registrierte zunächst bereits sequenziell, bevor die parallelen Aufrufe starteten. | Der Nachweis „parallele erste Anfragen“ wäre schwächer als gefordert gewesen. | Die 16 Parallelaufrufe starten jetzt auf einer frischen ISIN; erst danach werden Wiederholungen und Kleinschreibung geprüft. |
| Die ISIN-Prüfung trimmte zunächst Leerzeichen. | Ein mehr als zwölf Zeichen langer Rohwert hätte durch umschließende Leerzeichen akzeptiert werden können, obwohl die Route keine syntaktisch gültige Zwölf-Zeichen-ISIN ist. | Keine Trim-Akzeptanz mehr; führende/folgende Leerzeichen sind ausdrücklich invalid und getestet. |
| Die Sicherheitsprobe deckte zunächst Scope und Widerruf, aber keine IP-Regel ab. | AK 5.5 verlangt die einheitliche Client-Sicherheit einschließlich der bestehenden IP-Zusatzbeschränkung. | IP-Verletzung mit `403 CLIENT_IP_FORBIDDEN` vor Registrierung ergänzt und auditiert. |
| `stale` und `unsupported` mit vorhandenem Snapshot waren zunächst nicht endpunktbezogen belegt. | Die Vertragsaussage „keine persistenten Fakten verstecken oder erfinden“ wäre nur für `pending`/`available` bewiesen gewesen. | Kontrollierte Zeitprovider-Probe für `stale` und explizite `unsupported`-Probe ergänzt. |
| Das Scheduler-Testdouble hätte ohne positive Kontrolle vakuous wirken können. | Ein Zähler, der nie nachweislich zählen kann, beweist wenig. | Der Test prüft dieselbe DI-Instanz, erhöht den Zähler einmal direkt als positive Kontrolle, setzt ihn zurück und beweist dann null Scheduling-Aufrufe durch alle API-Pfade. |
| Erfolgreiche Zustandsantworten besaßen zunächst keine ausdrückliche Cache-Steuerung. | Spätere echte Übergänge hätten durch gespeicherte `pending`- oder Bestandsantworten verdeckt werden können. | `Cache-Control: no-store` auf erfolgreichen Antworten ergänzt, dokumentiert und endpunktbezogen getestet. |

## Restrisiken und Grenzen

- Die ISIN-Prüfung prüft Struktur und Prüfziffer, aber keine tatsächlich vergebenen Wertpapierkennungen. Das ist beabsichtigt: Die Registrierung beschreibt einen Wunsch, keine Existenzbehauptung.
- Das erste Länderkürzel wird nur als zwei Buchstaben geprüft, nicht gegen die jeweils aktuelle ISO-3166-Allokation. Eine ständig aktuelle Allokationsliste wäre ein eigener Datenpflegeprozess und für diesen Vertragsmeilenstein nicht erforderlich.
- `GET` hat hier bewusst die projektplangegebene Nebenwirkung der idempotenten Registrierung. Das ist im Vertrag dokumentiert; die Operation erzeugt keine externe Arbeit.
- Die externe Testinstanz kann erst nach Merge und Paketverfügbarkeit geprüft werden. Sie bleibt offen und darf nicht als lokal abgeschlossen interpretiert werden.

## Fazit

Der Plan ist im lokal verifizierbaren Umfang vollständig erfüllt. Die zentralen Missbrauchs- und Datenwahrheitsrisiken sind durch Verhaltenstests belegt: keine Daten- oder Abrufsimulation, keine Duplikate, keine Registrierung bei ungültiger ISIN oder unberechtigtem Client, keine hängenden Hintergrundaufträge und kein vorgetäuschter Fachzustand bei Persistenzversagen. Es besteht kein Grund für eine weitere lokale Implementierungsiteration vor der unabhängigen Abnahme.
