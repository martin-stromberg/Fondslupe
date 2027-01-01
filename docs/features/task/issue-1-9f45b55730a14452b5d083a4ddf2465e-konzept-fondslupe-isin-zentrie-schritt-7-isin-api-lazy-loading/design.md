# Design — Schritt 7

## Architekturüberblick

Schritt 7 besteht aus vier klar getrennten Verantwortlichkeiten:

1. **HTTP-/Vertragsschicht** (`FundApiEndpoints`, `FundContractService`)
   - validiert Authentifizierung/Scope über die bestehende Pipeline,
   - validiert und kanonisiert die ISIN,
   - registriert sie idempotent,
   - löst bei Datenlosigkeit den Lazy-Erstabruf aus,
   - liest anschließend ausschließlich persistente Fakten und bildet sie auf den API-Vertrag ab.

2. **Durable Job-Schicht** (`FundInitialRetrievalJobStore`, Migration `0005-initial-retrieval-jobs`)
   - persistente Tabelle `fund_initial_retrieval_jobs`,
   - `fund_id` eindeutig und damit letzte Deduplizierungsgrenze,
   - Zustände `queued`, `running`, `succeeded`, `failed`, `unsupported`,
   - atomisches Claimen, Terminalmarkierung, Recovery und Upgrade-Backfill.

3. **Scheduling/Worker-Schicht** (`FundInitialRetrievalScheduler`, `InitialFundRetrievalHostedService`)
   - durable-first: erst Commit der Jobzeile, dann Wake-up-Hint,
   - bounded in-memory Channel nur als Wecksignal, niemals als Wahrheit,
   - genau ein serialisierter Worker,
   - Recovery unterbrochener `running`-Jobs beim Start,
   - einmaliger Backfill datenloser Legacy-Registrierungen,
   - Ausführung ausschließlich über `IssuerAdapterRetrievalService`.

4. **Adapter-/Snapshot-Ausführung** (Schritt 6/4, unverändert als Fachkern)
   - explizite Emittentenerkennung,
   - einzige serielle Egress-Stelle,
   - Normalisierung,
   - Pflichtvalidierung,
   - append-only Persistenz.

## Zentrale Entwurfsentscheidungen

### Durable-first statt Queue-first

Die API persistiert den Erstabruf zuerst. Der in-memory Channel wird danach nur noch als Hinweis
beschrieben. Dadurch kann ein Prozessabbruch nicht die Lage erzeugen, dass ein Auftrag zwar in einer
flüchtigen Queue lag, aber nach Neustart verschwunden ist. Umgekehrt ist ein verlorener Wake-up-Hint
unkritisch, weil der Worker beim Start ohnehin persistente queued Jobs abarbeitet und ein erneuter
API-Aufruf erneut signalisieren kann.

### Eindeutigkeit in SQLite, nicht im Speicher

Parallelität wird nicht durch lokale Locks oder Dictionaries „gewährleistet“. Die Datenbank besitzt
eine eindeutige `fund_id` in der Jobtabelle. Ein manueller doppelter Insert scheitert nachweislich
mit SQLite-Constraint. Damit gilt dieselbe Grenze für:

- parallele HTTP-Anfragen,
- wiederholte Anfragen,
- Upgrade-Backfill,
- Neustart/Recovery.

### Serialisierung als Anti-Massenabfrage-Grenze

Es gibt bewusst nur einen Initial-Retrieval-Worker. Die Gateway-Stelle aus Schritt 6 serialisiert
zusätzlich prozessweit. Lazy Loading kann daher selbst bei vielen gleichzeitig neuen ISIN keine
parallele Massenabfrage beim Emittenten erzeugen. Der Durchsatz wird bewusst zugunsten der
Emittenten- und Betriebswahrheit begrenzt.

### Kein implizites Retry terminaler fachlicher Fehler

`failed` ist ein ehrlicher Endzustand des initialen Lazy-Abrufs. Ein Adapter-Timeout, ein
Formatfehler oder eine Validierungsablehnung erzeugt keinen dauerhaften automatischen Retry-Sturm.
Ein Neustart recovered nur nichtterminal unterbrochene `running`-Jobs. Diese Entscheidung verhindert
sowohl Massenabfragen als auch das kaschierte Wiederholen fehlerhafter Emittentenformate. Ein
späterer Tageslauf oder ein explizites operatives Wiederanlaufkonzept ist ein eigener Schritt.

### API liest nach Scheduling erneut persistente Fakten

Nach dem Scheduling entscheidet die API nicht aufgrund von Wunschdenken oder lokalen Annahmen,
sondern liest den persistenten Kernzustand, den neuesten validen Snapshot und den durable Job erneut.
Dadurch bleiben parallele Worker-Übergänge sichtbar. Für die allererste Antwort eines neu erzeugten
Jobs wird bewusst die Scheduling-Tatsache `queued` dargestellt; sie erfüllt AK 7.1 deterministisch
und ist zum Commit-Zeitpunkt wahr. Folgeaufrufe zeigen `in-progress`, sobald der durable Zustand
gewechselt ist.

### `positions: null` bleibt semantisch reserviert

`positions: null` bedeutet „kein valider Datenbestand“. Es bedeutet nicht „leeres Portfolio“ und
wird auch nicht durch ein leeres Array ersetzt. Ein leerer Snapshot ist validierungsseitig ungültig.
Damit bleibt die Antwort für Konsumenten eindeutig.

### Keine geschätzten Emittenten- oder Positionsdaten

`issuerKey`/`issuerDisplayName` werden nur aus persistenten Import-/Erkennungsfakten geliefert.
Positionsfelder, die HSBC nicht liefert, bleiben `null`. Validierungsmetriken werden aus dem
akzeptierten Validierungsereignis gelesen, nicht neu berechnet oder ergänzt. Fehlt das Ereignis zu
einem angeblich validen Snapshot, bricht der Service kontrolliert ab statt Metriken zu erfinden.

## Zustandsmapping

| Persistente Fakten | API-Zustand | Reason-Code |
|---|---|---|
| kein Snapshot, Job queued | `pending` | `initial-retrieval-queued` |
| kein Snapshot, Job running | `in-progress` | `initial-retrieval-in-progress` |
| kein Snapshot, Job failed | `failed` | `initial-retrieval-failed:<code>` |
| kein Snapshot, Job unsupported oder Kern unsupported | `unsupported` | `unsupported:<code>` beziehungsweise `unsupported` |
| valider Snapshot frisch | `available` | `valid-snapshot-fresh` |
| valider Snapshot außerhalb Frischefenster | `stale` | `valid-snapshot-stale` |
| Job succeeded, aber kein Snapshot | `failed` | `initial-retrieval-inconsistent-missing-snapshot` |
| registriert, aber ausnahmsweise kein Job | `pending` | `registered-no-initial-retrieval-job` |

Die letzte Zeile ist eine ehrliche Schutzaussage für historische/inkonsistente Datenlagen, keine
normale Lazy-Neuregistrierung.

## Recovery und Upgrade

Beim Worker-Start:

1. `running` → `queued` derselben Zeile mit kontrolliertem Fehlerhinweis
   `process-restart-during-retrieval`; die Attempts bleiben erhalten und dokumentieren die
   Wiederholung desselben Jobs.
2. Backfill: Registrierte Fonds im ausdrücklich abrufoffenen `pending`-Supportzustand ohne Snapshot
   und ohne Job erhalten eine queued Zeile. Persistente `unsupported`-Fonds/Emittenten sowie
   zukünftige nicht-pending administrative Zustände bleiben ausgeschlossen; damit erbt eine spätere
   ISIN-Sperre keine unbeabsichtigte Netznutzung. `ON CONFLICT(fund_id) DO NOTHING` verhindert
   Rennen mit einer gleichzeitigen Lazy-Anfrage.
3. Danach arbeitet der Worker die älteste queued Zeile seriell ab. Vor einem Emittentenabruf
   prüft er erneut, ob inzwischen bereits ein valider Snapshot existiert. In diesem Fall wird der
   Job ohne zweiten Netzabruf geschlossen; das deckt insbesondere das Crash-Fenster zwischen
   erfolgreicher Snapshot-Persistenz und Terminalmarkierung des Jobs ab.

Recovery und Backfill sind lokale Datenbankübergänge und laufen vor dem ersten asynchronen Yield
des Workers. Dadurch meldet ein neu startender Host keine veraltete `running`-Zeile als noch aktive
Ausführung. Der eigentliche Emittentenabruf beginnt erst nach einem `Task.Yield`, damit ein Restart
mit Backlog nicht den synchronen begrenzten Gateway-Pfad innerhalb des Host-Starts ausführt und die
Anwendung unnötig blockiert.

Ein ordentlicher Shutdown requeued den aktuell laufenden Job. Ein harter Kill lässt `running`
stehen; die nächste Startup-Recovery korrigiert denselben Datensatz. In beiden Fällen entsteht keine
zweite Jobzeile.

## Konfiguration und Testbarkeit

`Fondslupe:InitialRetrieval:Enabled` erlaubt eine operative/testseitige Pause der Emittenten-
Ausführung. Die Optionsinstanz wird lazy aus der finalen `IConfiguration` aufgebaut, damit Testhost-
Konfigurationen zuverlässig greifen. Produktiv ist die Ausführung standardmäßig aktiv. Die Pause
unterdrückt weder Recovery noch Upgrade-Backfill, weil beides lokale durable Wahrheitsübergänge ohne
Netznutzung sind; sie verhindert ausschließlich das Claimen/Ausführen von Emittentenarbeit. Tests
nutzen standardmäßig eine pausierte Ausführung und aktivieren sie nur zusammen mit einem Fixture-
Gateway. Dadurch ist ein versehentlicher realer Netzabruf in netzunabhängigen Tests strukturell
ausgeschlossen.

## Vertragserweiterung

Status- und Holdings-Antworten enthalten zusätzlich:

- `issuerKey`, `issuerDisplayName`,
- `lastSuccessfulRetrievalAtUtc`,
- `validationMetrics`,
- Snapshot-Metadaten inklusive `issuerReferenceDate`, `retrievedAtUtc`, Quelle, Coverage,
  Content-Hash und Positionsanzahl.

Der Modus der Retrieval-Disclosure ist stabil `lazy-initial-retrieval`.
`issuerRequestTriggered` ist erst true, wenn die Ausführung tatsächlich begonnen oder abgeschlossen
wurde; ein nur queued Job behauptet keinen Emittentenabruf.

## Sicherheits- und Architekturgrenzen

- Die Scope-/Tokenprüfung bleibt vor jeder Registrierung und jedem Scheduling.
- Die ISIN-Prüfziffer wird vor Persistenz und Scheduling geprüft.
- Adapter und Scan-Architektur aus Schritt 6 bleiben unverändert; neue Schritt-7-Komponenten bauen
  keine eigene Netzwerkverbindung auf.
- Der Worker greift nicht direkt auf HTTP zu, sondern nur auf den bestehenden
  `IssuerAdapterRetrievalService`.
- Kein Test führt reale Emittentennetzaufrufe aus.

## Bekannte bewusste Grenzen

- Mehrere gleichzeitig deployed Anwendungsprozesse mit derselben SQLite-Datei sind nicht das
  Zielbetriebsmodell. Die Unique- und Transaktionsgrenzen verhindern Dubletten auch dann weitgehend,
  aber die Worker-Serialisierung ist pro Prozess und kein verteilter Scheduler.
- Ein terminaler `failed`-Erstabruf benötigt eine spätere fachliche Wiederanlaufentscheidung.
- Die reale HSBC-Erreichbarkeit und Bot-Schutz-Lage kann erst auf der Testinstanz nach Merge bewertet
  werden.
