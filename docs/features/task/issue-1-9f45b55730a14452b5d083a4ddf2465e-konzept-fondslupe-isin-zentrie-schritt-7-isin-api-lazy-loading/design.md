# Design — Schritt 7

## Architekturüberblick

Schritt 7 besteht aus vier klar getrennten Verantwortlichkeiten:

1. **HTTP-/Vertragsschicht** (`FundApiEndpoints`, `FundContractService`)
   - validiert Authentifizierung/Scope über die bestehende Pipeline,
   - validiert und kanonisiert die ISIN,
   - registriert sie idempotent,
   - löst bei Datenlosigkeit den Lazy-Erstabruf aus,
   - liest anschließend ausschließlich persistente Fakten und bildet sie auf den API-Vertrag ab.

2. **Durable Job-Schicht** (`FundInitialRetrievalJobStore`, Migrationen `0005-initial-retrieval-jobs`
   und `0006-initial-retrieval-retry-policy`)
   - persistente Tabelle `fund_initial_retrieval_jobs`,
   - `fund_id` eindeutig und damit letzte Deduplizierungsgrenze,
   - Zustände `queued`, `running`, `succeeded`, `failed`, `unsupported`,
   - durable Retry-Wahrheiten (`next_retry_at_utc`, `consecutive_failures`,
     `consecutive_crash_recoveries`, `retry_exhausted`),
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

### Kontrollierter Wiederanlauf statt GET-Loop oder dauerhafter Datenlosigkeit

`failed` bleibt der ehrliche Beobachtungszustand einer gescheiterten Ausführung, ist aber nicht mehr
automatisch das Ende jeder produktiven Wiederanlaufmöglichkeit. Die Korrektur der Abnahmeabweichung
wählt eine **zeitgesteuerte, durable und attempts-begrenzte Wiederanlaufsemantik**:

1. Ein kontrollierter Adapter- oder Validierungsfehler plant denselben eindeutigen Jobdatensatz mit
   `next_retry_at_utc` erneut. Es entsteht niemals eine zweite Jobzeile.
2. Das Backoff beginnt bei einer Stunde und verdoppelt sich bis zur Obergrenze von 24 Stunden
   (1h, 2h, 4h, 8h, 16h, danach täglich). Die tägliche Plateau-Kadenz ist bewusst an der
   Betriebsrealität der Emittentenlieferung ausgerichtet: HSBC aktualisiert erfahrungsgemäß etwa
   monatlich; tägliches erneutes Prüfen findet eine neue Lieferung zeitnah, während minütliche
   Wiederholungen keine zusätzliche fachliche Information brächten und den Emittenten unnötig
   belasteten.
3. Höchstens 40 aufeinanderfolgende kontrollierte Fehlausführungen bilden eine Retry-Kette. Wegen des
   anfänglich exponentiellen Backoffs überspannt diese Grenze mehr als einen monatlichen
   Lieferzyklus. Danach wird `retry_exhausted` gesetzt, kein neuer Versuch mehr geplant und der
   Reason-Code `retry-attempts-exhausted` mit dem letzten Fachfehler im kontrollierten Meldungstext
   ausgegeben. Ein Erfolg beendet den initialen Job ohnehin terminal; Crash- und kontrollierte
   Fehlerzähler sind getrennt.
4. GET-Anfragen armen niemals selbst erneut. Sie können daher beliebig oft wiederholt werden, ohne
   das Backoff zu beschleunigen oder einen Emittenten-Loop zu erzeugen. Der Worker prüft stattdessen
   zeitgesteuert durable fällige Retry-Zeitpunkte. Diese Wahl passt zur Lazy-Semantik: Die erste
   berechtigte Anfrage hat die ISIN als gewünschten Datenbestand registriert; danach ist der kontrollierte
   Wiederanlauf eine Betriebsaufgabe des Produkts und keine clientseitige Wiederholungspflicht.
5. Während des Backoffs bleibt die API ehrlich `failed` und disclosure zeigt `nextRetryAtUtc`.
   Erst wenn der Zeitpunkt erreicht ist und dieselbe Zeile wieder `queued` wird, darf die API
   `pending` melden, weil dann tatsächlich eine neue Ausführung durable eingeplant ist. Dies ist kein
   stilles Zurückspringen: Der Verlauf bleibt über Attempts, Fehlerzähler und den Fehlergrund sichtbar.

`unsupported` bleibt davon vollständig ausgenommen, weil fehlende Emittentenunterstützung keine
transiente Quelllage ist. Bereits vor dieser Korrektur terminal fehlgeschlagene Jobs besitzen keinen
Retry-Zeitpunkt; sie werden beim Upgrade einmal kontrolliert wiederaufgenommen, damit die reale
bestehende HSBC-Registrierung nicht durch die alte Designlücke dauerhaft datenlos bleibt.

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

1. Für jeden unterbrochenen `running`-Job prüft die Recovery zuerst das append-only
   Validierungsjournal. Ein `rejected`-Ereignis zählt nur dann als Ergebnis dieses Versuchs, wenn
   `occurred_utc >= started_utc` desselben durable Versuchs liegt. Weil genau eine Jobzeile seriell
   ausgeführt wird, ist diese Zeit-/Zustandskorrelation eindeutig; vor dem Jobstart liegende
   Altverwerfungen (insbesondere vor-Schritt-7-Ereignisse) werden nicht fälschlich dem Versuch
   zugeordnet. Eine so korrelierte Verwerfung ist bereits ein persistentes terminales Fachergebnis:
   Die Recovery übernimmt sie als `failed` **ohne erneuten Adapteraufruf** und ohne ein zweites
   Validierungsereignis. Erst die spätere, zeitlich gedrosselte neue Retry-Kette darf wieder zum
   Emittenten gehen.
2. Liegt kein solches Ergebnis vor, war der Abbruch vor einem kontrollierten Ausgang. Dann wird
   `running` → `queued` derselben Zeile mit `process-restart-during-retrieval` überführt. Die erste
   Crash-Recovery bleibt sofort ausführbar, damit ein einzelner Prozessabbruch die Erstbeschaffung
   nicht unnötig verzögert. Wiederholte Crash-Generationen erhalten Backoff: nach der zweiten
   Recovery 5 Minuten, nach der dritten 15 Minuten, nach der vierten 1 Stunde. Die fünfte
   unterbrochene Ausführung markiert denselben Job terminal als `failed` mit
   `crash-recovery-attempts-exhausted` und `retry_exhausted`. Damit kann eine Dienst-/IIS-
   Neustartschleife keine unbegrenzte Emittentenlast erzeugen; ein kontrolliertes Adapter- oder
   Validierungsergebnis beendet die Crash-Zählung, weil der Prozess eben nicht vor jedem
   kontrollierten Ausgang abgestürzt ist.
3. Backfill: Registrierte Fonds im ausdrücklich abrufoffenen `pending`-Supportzustand ohne Snapshot
   und ohne Job erhalten eine queued Zeile. Persistente `unsupported`-Fonds/Emittenten sowie
   zukünftige nicht-pending administrative Zustände bleiben ausgeschlossen; damit erbt eine spätere
   ISIN-Sperre keine unbeabsichtigte Netznutzung. `ON CONFLICT(fund_id) DO NOTHING` verhindert
   Rennen mit einer gleichzeitigen Lazy-Anfrage.
4. Danach arbeitet der Worker die älteste fällige queued Zeile seriell ab. Vor einem Emittentenabruf
   prüft er erneut, ob inzwischen bereits ein valider Snapshot existiert. In diesem Fall wird der
   Job ohne zweiten Netzabruf geschlossen; das deckt insbesondere das Crash-Fenster zwischen
   erfolgreicher Snapshot-Persistenz und Terminalmarkierung des Jobs ab. Noch nicht fällige
   Recovery-Zeitpunkte werden nicht geclaimt; der Worker prüft Fälligkeit periodisch ohne externe
   Netznutzung.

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
Netznutzung sind; sie verhindert ausschließlich das Claimen/Ausführen von Emittentenarbeit.
`Fondslupe:InitialRetrieval:DueJobPollIntervalMilliseconds` steuert nur die netzfreie lokale
Fälligkeitsprüfung des Workers (Standard 60000 ms, technisch begrenzt auf 100 ms bis 1 h), nicht das
fachliche Emittenten-Backoff. Tests nutzen standardmäßig eine pausierte Ausführung und aktivieren sie
nur zusammen mit einem Fixture-Gateway. Dadurch ist ein versehentlicher realer Netzabruf in
netzunabhängigen Tests strukturell ausgeschlossen.

## Vertragserweiterung

Status- und Holdings-Antworten enthalten zusätzlich:

- `issuerKey`, `issuerDisplayName`,
- `lastSuccessfulRetrievalAtUtc`,
- `validationMetrics`,
- Snapshot-Metadaten inklusive `issuerReferenceDate`, `retrievedAtUtc`, Quelle, Coverage,
  Content-Hash und Positionsanzahl.

Der Modus der Retrieval-Disclosure ist stabil `lazy-initial-retrieval`.
`issuerRequestTriggered` ist erst true, wenn die Ausführung tatsächlich begonnen oder abgeschlossen
wurde; ein neu queued Job ohne Attempt behauptet keinen Emittentenabruf. Bei einem kontrollierten
Fehler mit geplantem Wiederanlauf enthält die Disclosure zusätzlich `nextRetryAtUtc`; dasselbe Feld
dokumentiert auch eine verzögerte Crash-Recovery. `null` bei `failed` bedeutet ehrlich, dass der
dokumentierte automatische Retry-Haushalt erschöpft ist oder kein Retry existiert. `attempts` und `lastErrorCode` bleiben ebenfalls sichtbar, damit ein erneut
eingereihter Versuch nicht als unverbrauchter Erstversuch wirkt.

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
- Die reale HSBC-Erreichbarkeit und Bot-Schutz-Lage kann erst auf der Testinstanz nach Merge bewertet
  werden.
