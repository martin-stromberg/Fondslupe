# Unabhängige Abnahme — Schritt 7, Durchlauf 2: kontrollierte Wiederanläufe des Lazy-Erstabrufs

**Datum:** 2027-01-01 (UTC)  
**Prüfstand:** Pull Request #12, Head `4f20c5810b817d87c466d367801265c9bbb7909f`, Basis `projekt/fondslupe`  
**Prüferrolle:** unabhängige Abnahme; ich habe ausschließlich geprüft, keine Produktkorrektur vorgenommen und nichts committet  
**Prüfumgebung:** derselbe unabhängige losgelöste Prüf-Worktree wie in der Erstabnahme, vor den Proben exakt auf den neuen PR-Head gesetzt; eigener temporärer Harness außerhalb des Repositorys, ohne externe Netzverbindung

## Urteil

# Bestanden mit Restrisiken — lokale erneute Abnahme; AK 7.7 bleibt extern offen

Die drei Abweichungen der Erstabnahme sind im Kern tatsächlich korrigiert:

1. Das Verwerfungs-Crash-Fenster erzeugt im Normalablauf **keinen zweiten Emittentenabruf und kein zweites Validierungsereignis** mehr.
2. Kontrollierte Adapter-/Validierungsfehler erhalten eine **durable, zeitgesteuerte Retry-Kette auf derselben eindeutigen Jobzeile**; GET-Anfragen verändern weder Zeitpunkt noch Zustand.
3. Crash-Recovery ist jetzt **versuchsgezählt und gebremst** und endet bei der fünften unterbrochenen Ausführung ehrlich terminal.

Ich finde keine erneute hochgradige, abnahmeblockierende Verletzung der AK 7.1–7.8 unter den dokumentierten Betriebsannahmen. Die Implementierung ist damit aus meiner Sicht für die Fortsetzung des Milestone-Gates geeignet. Die reale HSBC-Verifikation von AK 7.7 bleibt jedoch ausdrücklich ein externer Restnachweis.

Drei mittlere Restrisiken bleiben bestehen beziehungsweise wurden durch die Angreiferproben sichtbar: die Verwerfungskorrelation ist weiterhin wandlungsanfällig gegenüber rückwärts springender System-UTC, ordentliche Shutdowns umgehen die neue Unterbrechungsbegrenzung vollständig, und ein dauerhaft lock-gesättigter SQLite-Bestand kann den ungeschützten Worker über das 30-Sekunden-Timeout hinaus in einen Host-Stopp treiben. Diese Restrisiken machen die behauptete Korrektur nicht falsch, gehören aber vor der produktiven Endbewertung bewusst entschieden oder behoben.

## Wiederholung der drei Originalproben

### 1. Parallelitäts-/Deduplizierungsprobe — weiterhin korrekt

Erneut fünf frische Datenbanken mit je 192 stark überlappenden Vertragsaufrufen:

```text
PROBE parallel round=1 degree=192 errors=0 funds=1 jobs=1 errorKinds=-
PROBE parallel round=2 degree=192 errors=0 funds=1 jobs=1 errorKinds=-
PROBE parallel round=3 degree=192 errors=0 funds=1 jobs=1 errorKinds=-
PROBE parallel round=4 degree=192 errors=0 funds=1 jobs=1 errorKinds=-
PROBE parallel round=5 degree=192 errors=0 funds=1 jobs=1 errorKinds=-
```

Bewertung: unverändert erfüllt. 960 parallele Aufrufe erzeugten jeweils genau eine Fonds- und eine Jobzeile.

### 2. HSBC-typische Validierungsverwerfung — weiterhin ehrlich `failed`, jetzt mit geplantem Wiederanlauf

```text
PROBE validation-controlled initialState=pending terminalReached=True jobState=Failed repeatedStates=1 repeatedReasons=1 reason=initial-retrieval-failed:reference-date-too-old jobs=1 adapterCalls=1 validationEvents=1 snapshots=0 nextRetry=scheduled
```

100 abwechselnde Status-/Holdings-Auswertungen erzeugten keinen zweiten Adapteraufruf, veränderten den geplanten Retry-Zeitpunkt nicht und ließen `attempts` unverändert. Die API bleibt während des Backoffs ehrlich `failed`; sie springt nicht heimlich zu `available` oder zu einem pseudofrischen Zustand.

### 3. Erfolgs-Crash-Fenster — weiterhin kein Zweitabruf

```text
PROBE crash-window scheduledCreated=True claimState=Running import=Accepted recovered=1 closedAfterRestart=True finalJob=Succeeded adapterCalls=0 jobs=1 snapshots=1
```

Bewertung: Der bereits persistente valide Snapshot wird nach dem simulierten Neustart erkannt und der Job ohne erneuten Adapteraufruf geschlossen.

## Neue Angriffs- und Zeitproben

### 4. Verwerfungs-Crash-Fenster der Erstabnahme — jetzt im Normalfall geschlossen

Exakt die frühere negative Probe wurde wiederholt: Job claimen, Validierungsverwerfung durable machen, bewusst vor `MarkFailed` „abstürzen“, dann Recovery ausführen.

```text
PROBE validation-rejection-crash-window claimState=Running firstImport=Rejected/reference-date-too-old eventsBeforeRestart=1 terminalReached=True finalJob=Failed adapterCallsAfterRestart=0 eventsAfterRestart=1 snapshots=0 attempts=1 consecutiveFailures=1 nextRetry=2027-01-01T13:00:02.0000000+00:00
```

Bewertung: Der frühere Hauptbefund B1 ist im Normalfall korrigiert. Die Recovery übernimmt die bereits persistierte Verwerfung terminal, ruft den Adapter nicht erneut auf und erzeugt kein zweites Validierungsereignis. Die spätere Wiederholung ist nun Teil der gedrosselten Retry-Kette, kein unmittelbarer Zweitabruf desselben Versuchs.

Relevante Implementierung:

- `src/Fondslupe.Web/Holdings/FundInitialRetrievalJobStore.cs:125-138` sucht die Verwerfung seit `started_utc` und übernimmt sie ohne Adapteraufruf.
- `src/Fondslupe.Web/Holdings/HoldingsSnapshotService.cs:218-235` implementiert die Untergrenze `occurred_utc >= started_utc` gegen Altverwerfungen.
- `tests/Fondslupe.Tests/Holdings/FundApiContractTests.cs:221` prüft denselben Fall mit der realen Adapter-/Validierungskette und zweitem Host.
- `tests/Fondslupe.Tests/Holdings/InitialRetrievalJobStoreRetryPolicyTests.cs:137` prüft umgekehrt, dass historische Altverwerfungen vor Versuchsbeginn nicht zugeordnet werden.

### 5. Kontrollierte Retry-Kette — vollständig durchgespielt

Ich habe die Kette nicht nur stichprobenartig, sondern mit injizierbarer Zeit bis zur Erschöpfung durchgespielt. Vor jedem fälligen Zeitpunkt wurden zusätzlich 25 GET-Auswertungen je Stufe ausgeführt.

```text
PROBE retry-chain failures=40 adapterCalls=40 events=40 jobs=1 earlyBackoffs=[1:1h,2:2h,3:4h,4:8h,5:16h,6:24h] exhaustedCode=retry-attempts-exhausted exhaustedAtSimulatedHours=847 getStable=True lateRearmAfterYear=0 finalAttempts=40
```

Bewertung:

- Backoff ist exakt 1h/2h/4h/8h/16h und ab der sechsten Stufe täglich.
- Es bleibt dieselbe eindeutige Jobzeile (`jobs=1`).
- Wiederholte `reference-date-too-old`-Verwerfungen zählen voll in die 40er-Kette. Das ist implementierungsgemäß und nachvollziehbar, weil jede Ausführung ein neuer kontrollierter Emittentenversuch ist.
- Nach 40 Fehlversuchen ist die Kette auch nach einem simulierten Jahr nicht wiederanlauffähig.
- GETs sind tatsächlich inert: Sie erzeugten weder frühere Rearms noch zusätzliche Versuche noch zusätzliche Validierungsereignisse.

Die Gesamtspanne bis zur Erschöpfung beträgt in der Simulation etwa 847 Stunden, also rund 35 Tage. Für eine regulär monatliche HSBC-Lieferung ist das grundsätzlich großzügig genug, um mindestens ein weiteres Publikationsfenster zu treffen. Es ist aber keine Garantie bei einem ausgelassenen oder stark verspäteten Monatslauf beziehungsweise bei einer längeren Netz-/Quellstörung. Siehe Befund R4.

Relevante Implementierung:

- `src/Fondslupe.Web/Holdings/FundInitialRetrievalJobStore.cs:269-302` zählt kontrollierte Fehler, plant das Backoff und setzt `retry-attempts-exhausted`.
- `src/Fondslupe.Web/Holdings/FundInitialRetrievalJobStore.cs:244-259` armt ausschließlich workerseitig fällige durable Zeilen wieder.
- `src/Fondslupe.Web/Holdings/FundRetrievalContracts.cs:162-175` implementiert die netzfreie Zeitprüfung ohne GET als Zeitquelle.
- `src/Fondslupe.Web/Holdings/FundContractService.cs:77-85` verhindert weiterhin GET-getriebene Dubletten oder Re-Arms.

### 6. Crash-Recovery-Backoff — Grenze und Terminalzustand korrekt

```text
PROBE crash-recovery-policy cycles=[1:attempts1/recovered1/Queued/crash1,2:attempts2/recovered1/Queued/crash2,3:attempts3/recovered1/Queued/crash3,4:attempts4/recovered1/Queued/crash4,5:attempts5/recovered1/Failed/crash5] finalState=Failed finalCode=crash-recovery-attempts-exhausted finalAttempts=5 jobs=1 rearmAfter30d=0
```

Bewertung: Die behauptete Kette stimmt: erste Recovery sofort, dann 5min/15min/1h; die fünfte unterbrochene Ausführung endet terminal mit `crash-recovery-attempts-exhausted`, ohne Rearm auch nach 30 simulierten Tagen. Kontrollierte Ergebnisse setzen die Crash-Serie über `consecutive_crash_recoveries = 0` in `MarkFailed` beziehungsweise die Terminalmarkierung korrekt zurück (`FundInitialRetrievalJobStore.cs:285-290`).

### 7. Angriff auf die Untergrenzen-Logik: System-UTC-Rücksprung erzeugt wieder einen Zweitabruf

Ich habe die Zeit zwischen durablem Versuchsstart und Validierungsereignis um zwei Minuten zurückgesetzt — dieselbe reale Situation wie eine nachträgliche UTC-Korrektur während eines Abrufs:

```text
PROBE clock-skew-correlation rejection=Rejected/reference-date-too-old started=2027-01-01T12:00:00.0000000+00:00 eventBeforeStart=True recoveredState=Queued recoveredCode=process-restart-during-retrieval secondClaim=True adapterCalls=2 events=1
```

Bewertung: Die neue Korrelation funktioniert nur solange die System-UTC zwischen Claim und Validierungscommit nicht rückwärts springt. Geschieht das doch, liegt das durable Verwerfungsereignis scheinbar „vor“ dem Versuch, wird nicht übernommen, und derselbe Versuch kann erneut zum Emittenten gehen. Das ist der verbleibende schmale exactly-once-Riss in der ansonsten korrekten Korrektur. Siehe Befund R1.

### 8. Ordentlicher Shutdown umgeht die neue Unterbrechungsbegrenzung vollständig

```text
PROBE graceful-shutdown-amplification adapterCalls=10 finalState=Queued attempts=10 nextRetry=immediate-or-none crashRecoveries=0
```

Bewertung: Der kontrollierte Shutdown-Pfad ruft `RequeueRunning` ohne Zähler, ohne Backoff und ohne `next_retry_at_utc` (`FundRetrievalContracts.cs:185-188`, `FundInitialRetrievalJobStore.cs:309-323`). Zehn simulierte Generationen konnten daher denselben Job zehnmal unmittelbar wieder ausführen. Das ist keine GET-Schleife und auch keine hart-kill-Crash-Recovery, aber betrieblich dieselbe Lastfläche bei einer IIS-/Dienst-Neustart- oder Recyclingschleife. Siehe Befund R2.

### 9. Upgrade- und Altbestandspfad — Migration und einmalige Wiederaufnahme bestätigt

Zwei Proben wurden getrennt ausgeführt:

```text
PROBE migration0006-upgrade migrations=6 columns=complete legacyRearmed=1 legacyState=Queued
PROBE upgrade-backfill results=[1,0,0,0] jobs=1 state=Failed migrations=6
```

Bewertung:

- Migration `0006-initial-retrieval-retry-policy` lässt sich auf einen künstlich auf Stand 0005 erzeugten Altbestand anwenden; alle vier neuen Spalten und der Retry-Index sind vorhanden (`DatabaseInitializer.cs:287-299`).
- Ein alter `failed`-Job ohne `next_retry_at_utc` wird genau einmal in `queued` überführt.
- Der Backfill vorregistrierter datenloser Fonds ist idempotent: wiederholte Restarts/Backfill-Läufe erzeugen keine zweite Zeile und verändern einen bereits claimed/terminalen Job nicht (`results=[1,0,0,0]`). Der Backfill ist ein einzelnes atomares SQL-Statement mit Unique-Grenze; ein Crash mitten darin hinterlässt entweder den vollständigen oder keinen Effekt und kann beim nächsten Start erneut ausgeführt werden.

### 10. Worker-/GET-Race: normale Parallelität konsistent, extreme Schreibsättigung bleibt ein Worker-Risiko

Gemäßigte Parallelprobe mit acht lesenden Vertragsauswertungen und gleichzeitiger workerartiger Zustandsmaschine:

```text
PROBE worker-read-race observations=106 errors=0 distinctStates=4 samples=[failed/initial-retrieval-failed:reference-date-too-old/3;in-progress/initial-retrieval-in-progress/2;in-progress/initial-retrieval-in-progress/3;pending/initial-retrieval-queued/0] errorSample=-
```

Bewertung: Die beobachteten Zustände waren atomar und fachlich zulässig. Es gab keine zerrissene Projektion, keinen erfundenen Snapshot und keine GET-bedingte Zustandsbeschleunigung.

Zusätzlich habe ich bewusst eine extreme Dauerdruckprobe ausgeführt. Dabei starben die workerseitigen Datenbankübergänge nach dem SQLite-Timeout:

```text
PROBE single-lock-collision outcome=SqliteException elapsedMs=30032 message=SQLite Error 5: 'database is locked'.
PROBE worker-read-race observations=1690 errors=1 distinctStates=1 samples=[pending/initial-retrieval-queued/0] errorSample=worker:SqliteException:SQLite Error 5: 'database is locked'.
```

Bewertung: kurze Kollisionen werden durch das vorhandene 30-Sekunden-Busy-Timeout überstanden; die moderate Parallelprobe war sauber. Ein dauerhaft saturierter Schreibkonflikt kann dennoch eine unbehandelte Ausnahme im Worker erzeugen. Siehe Befund R3.

## Befunde nach Schwere

### Mittel — R1: Die Verwerfungskorrelation bleibt eine Wanduhr-Heuristik und ist bei UTC-Rücksprung nicht exactly-once

Die Recovery korreliert nicht über einen Versuchsschlüssel, sondern ausschließlich über `occurred_utc >= started_utc`. Das erfüllt die behauptete Untergrenzenlogik und verhindert im Normalfall korrekt die Alt-Zuordnung. Die eigene Probe zeigt aber einen realen Restangriff: Springt die System-UTC nach dem Claim und vor dem Validierungscommit zurück, wird ein bereits durable terminales Ergebnis nicht erkannt und der Emittent erneut aufgerufen.

Das ist keine Datenverfälschung und kein GET-Loop; der Fehler bleibt konservativ in Richtung zusätzlicher kontrollierter Abruf. Er berührt aber genau die Exactly-once-/Lastschonungsmotivation der Korrektur. Eine robuste spätere Lösung sollte einen Versuchskorrelationswert, die Job-/Attempt-ID oder einen beim Claim erfassten append-only-Event-High-Watermark statt ausschließlich der Wanduhr verwenden.

Ich bewerte das nicht als erneuten Abnahmeblocker, weil die behauptete `started_utc`-Untergrenze implementiert ist, die produktive Zeitquelle im Normalfall dieselbe ist und die Verletzung eine zusätzliche Betriebsstörung voraussetzt. Sie ist jedoch keine bloß theoretische SQL- oder Testartefaktfrage und wurde dynamisch nachgewiesen.

### Mittel — R2: Ordentliche Shutdowns sind eine ungedeckte Wiederanlauf-Amplifikation

Der Shutdown-Pfad ist bewusst dokumentiert und fachlich verständlich: Ein ordentlich gestoppter Host soll die Arbeit nicht als Crash behandeln. Die neue Schutzgrenze spricht aber von höchstens fünf unterbrochenen Ausführungen; der Shutdown-Pfad erzeugt ebenfalls unterbrochene Ausführungen, zählt jedoch gar nicht. Dadurch bleibt eine Emittentenlastschleife möglich, wenn der Host wiederholt während desselben Abrufs kontrolliert gestoppt wird.

Die Verfügbarkeitsmotivation ist nachvollziehbar, die aktuelle Binärunterscheidung „hart=gebremst, ordentlich=sofort und unbegrenzt“ aber angreifbar. Mindestens wiederholte Shutdown-Unterbrechungen sollten in eine eigene oder gemeinsame Begrenzung einfließen; alternativ wäre eine ausdrückliche Owner-Entscheidung nötig, warum kontrollierte Restart-Stürme außerhalb der Emittenten-Schutzpolitik bleiben.

### Mittel — R3: Der Worker ist gegen langandauernde SQLite-Lock-Sättigung nicht resilient

Die normale Worker-/GET-Race-Probe war konsistent. Trotzdem ist die Implementierung der Hintergrundschicht nicht fehlerumhebend: `RearmDueFailedJobs`, `ClaimNextQueued`, die Snapshotprüfung und die Terminalmarkierungen laufen ohne begrenzte lokale Wiederholung in `ExecuteAsync`; eine nach 30 Sekunden weiterhin bestehende SQLite-Sperre erzeugt eine unbehandelte `SqliteException`. Nach dem Standardverhalten von `BackgroundService` stoppt eine solche Ausnahme den Host. Ein Host-Neustart kann dann als zusätzliche Crash-Generation gezählt werden, obwohl kein kontrolliertes Adapterergebnis vorlag.

Verstärkend beginnt jede Fachlesung in `FundContractService.cs:70` mit `EnsureFund`; `HoldingsSnapshotService.cs:31-38` öffnet dafür eine Schreibtransaktion und führt auch bei bereits vorhandener ISIN ein `INSERT ... ON CONFLICT DO NOTHING` aus (`HoldingsSnapshotService.cs:548-560`). Lesende API-Aufrufe sind damit aus SQLite-Sicht nie reine Leser. Das erklärt, warum ein berechtigter Client bei genügend paralleler Dauerlast reale Schreibkonkurrenz erzeugen kann.

Das ist kein alltäglicher Race und kein Fehler der eigentlichen Retry-Arithmetik. Es ist aber eine neue, remote beeinflussbare Betriebsrobustheitsfläche des in diesem Schritt eingeführten Workers. Mindestens Workerseitig sollten vorübergehende `SQLITE_BUSY`-Fälle begrenzt/netzfrei erneut statt den Host zu stoppen behandelt werden; separat wäre ein echter Read-fast-path für bereits registrierte ISIN sinnvoll.

### Niedrig / fachliche Restentscheidung — R4: 40 Versuche sind für monatliches HSBC plausibel, aber ein echter Endpunkt ohne automatischen Weg zurück

Die Kette erreicht die Erschöpfung in der Simulation nach etwa 35 Tagen und 40 tatsächlich ausgeführten kontrollierten Versuchen. Für regulär monatliche HSBC-Dateien ist das deutlich mehr als ein Publikationszyklus und daher nicht knapp bemessen. Trotzdem bleiben reale Ausnahmen: ein ausgelassener Monat, eine stark verspätete Publikation oder eine länger andauernde Netz-/Quellstörung können das Budget aufbrauchen. Danach existiert in Schritt 7 kein produktiver, auditierter Re-arm-Pfad; die ISIN bleibt ohne Datenbank-/Betriebseingriff oder einen späteren Verwaltungsschritt dauerhaft datenlos.

Das ist keine Implementierungsabweichung: Genau dieser Endpunkt ist dokumentiert und war Teil der behaupteten Korrektur. Ich bewerte ihn deshalb nicht als Defekt, sondern als bewusst zu akzeptierende fachliche Schutz-/Verfügbarkeitsabwägung. Für die spätere produktive Endbewertung sollte ein kontrollierter administrativer Wiederanlauf oder ein ausdrücklich verantworteter Betriebsprozess existieren.

### Beobachtung — R5: Wanduhrmanipulation beeinflusst generell die Retry-Kadenz

Die injizierbare Zeit zeigte die beabsichtigte Beschleunigung der Kette. In Produktion ist dieselbe Logik an die System-UTC gebunden: ein Vorwärtssprung macht Backoffs sofort fällig, ein Rückwärtssprung verzögert sie. Das liegt außerhalb eines normalen Client-Angriffsmodells und ist für durable Kalenderzeiten nur bedingt vermeidbar. Es verstärkt aber die Notwendigkeit, Zeitkorrelation nicht als exactly-once-Wahrheit zu missbrauchen (R1).

## Ehrlichkeits- und Vertragsregressionen

Keine Regression gefunden:

- Der erfolgreiche `pending` → `in-progress` → `available`-Pfad bleibt im End-to-End-Test mit blockiertem Fixture-Gateway nicht blockierend und zählt genau einen Gateway-Abruf (`tests/Fondslupe.Tests/Holdings/FundApiContractTests.cs:25`).
- `unsupported` bleibt netzfrei terminal und erzeugt keinen Retry.
- `data:read` bleibt notwendig; negative/widerrufene Aufrufe erzeugen keine Registrierung und keinen Job (`FundApiContractTests.cs:618`).
- Persistenzfehler bleiben 503/`FUND_STORE_UNAVAILABLE` und werden nicht als `pending` verkauft.
- `positions:null` bedeutet weiterhin Datenlosigkeit; bei `failed` werden keine Positionen erfunden.
- Die Inkonsistenz `succeeded` ohne Snapshot bleibt ausdrücklich ein Fehlerzustand.
- Die Disclosure zeigt jetzt `nextRetryAtUtc`, `attempts` und `lastErrorCode` (`FundApiContracts.cs:3-18`, Projektion in `FundApiContracts.cs:35-57`). Das ist maschinell ehrlich; ein erneut queued Job wirkt nicht mehr wie ein unverbrauchter Erstversuch.
- Während des Backoffs bleibt der Fachzustand `failed`; erst nach dem workerseitigen Rearm wird `pending` projiziert. Die jeweilige Jobzeile wird atomar gelesen, daher gab es in der moderaten Race-Probe keine hybriden oder erfundenen Zustände.

## Nicht-vakuöse Parallel- und Positivtests

Die nicht-vakuösen Schritt-7-Tests bleiben nicht-vakuös:

- `FundApiContractTests.cs:25` wartet den echten Gateway-Eintritt ab und beweist `pending` → `in-progress` → `available` mit genau einem Gateway-Aufruf.
- `FundApiContractTests.cs:105` prüft parallele Anfragen plus direkten SQLite-Doppelinsert.
- `FundApiContractTests.cs:221` prüft das reale Verwerfungs-Crash-Fenster über zwei Hostgenerationen.
- `FundApiContractTests.cs:273` und `FundApiContractTests.cs:326` prüfen GET-Inertheit und zeitgesteuertes Wiederanlaufen mit der realen Adapter-/Fixture-Kette.
- `InitialRetrievalJobStoreRetryPolicyTests.cs:11`, `:63`, `:118` und `:137` prüfen Crash-Grenze, 40er-Kette, Legacy-Rearm und historische Untergrenze direkt am Store.

## Scan- und Positivlistenarchitektur

Der neue Diff enthält keine Änderung an Adapter-Metadatenscan, Positivlisten, Architekturtests oder Schmuggelproben. Der Worker ruft weiterhin nur den bestehenden `IssuerAdapterRetrievalService` und baut keinen eigenen Netzweg. Die vollständige Suite einschließlich Architektur- und Netznutzungsguards ist in allen drei Modi grün. Es gibt keine Anzeichen einer verwässerten Scan-/Positivlistenarchitektur.

## Selbst ausgeführte Qualitätsnachweise

| Prüfung | Eigenes Ergebnis auf `4f20c58` |
|---|---|
| `dotnet test --no-restore --configuration Debug` | **366/366 bestanden**, 0 übersprungen, 0 fehlgeschlagen |
| `dotnet test --no-restore --configuration Release` | **366/366 bestanden**, 0 übersprungen, 0 fehlgeschlagen |
| `dotnet test --no-restore --configuration Release --collect:"XPlat Code Coverage"` | **366/366 bestanden**; Line Coverage **90,23 %**, Branch Coverage **78,25 %** |
| `npm install` | erfolgreich; weiterhin 38 transitive Audit-Hinweise, davon 4 high — unverändert ein Release-Tooling-Hygienehinweis, kein Schritt-7-Testfehler |
| `npm run test:release` | **33/33 bestanden** |
| `dotnet format --verify-no-changes --no-restore` | erfolgreich, keine Abweichungen |
| `gh pr checks 12` | 7/7 grün: `pr-static-quality`, `pr-build-test`, `pr-security-scan`, `pr-package-build`, `pr-package-smoke-linux`, `pr-package-smoke-windows`, `pr-package-smoke` |
| PR-Zustand | Head exakt `4f20c5810b817d87c466d367801265c9bbb7909f`, `mergeStateStatus: CLEAN`, `mergeable: MERGEABLE`; weiterhin Draft, passend zum Milestone-Gate |

## AK-Matrix 7.x gegen `project-plan.md`

| AK | Befund Durchlauf 2 | Bewertung |
|---|---|---|
| 7.1 Unbekannte unterstützte ISIN: nicht blockierend `pending`, nach Fixture-Erstabruf `available` | Implementierungsseitiger End-to-End-Test weiterhin grün; eigene Parallel-/Crashproben zeigen konsistente durable Zustände. | **erfüllt lokal** |
| 7.2 Parallele Anfragen nur eine Registrierung und höchstens ein Erstabrufauftrag | Eigene 5×192-Probe fehlerfrei; Unique-Grenze weiterhin direkt getestet. | **erfüllt lokal** |
| 7.3 Erfolgreicher Snapshot mit Positionen, Stichtag, Abrufzeitpunkt, Quelle und Validierungsmetriken; keine Erfindung ohne Snapshot | Unverändert durch Vertragstests und Gesamtsuite bestätigt; `positions:null`/fehlende Daten bleiben ehrlich. | **erfüllt lokal** |
| 7.4 Nicht unterstützter Emittent stabil `unsupported`, API verfügbar | Kein Retry und kein Netzzugriff bei Unsupported; keine Folgefragilität gefunden. | **erfüllt lokal** |
| 7.5 `data:read` nötig und hinreichend, kein Zugriff ohne Scope | Scope-/Revocation-/Audit-Tests grün; negative Aufrufe erzeugen weder Fonds noch Job. | **erfüllt lokal** |
| 7.6 Neustart während ausstehendem Erstabruf führt nicht zu dauerhaft hängendem `pending` | Queued-/running-Recovery, Crash-Backoff, terminale kontrollierte Erschöpfung und Verwerfungsadoption funktionieren. Restrisiken: UTC-Rücksprung, ordentliche Shutdown-Schleife, SQLite-Lock-Robustheit. | **erfüllt lokal, mit mittleren Restrisiken** |
| 7.7 Reale HSBC-Verifikation `IE00B4X9L533`: `pending` → `available` ohne manuellen Eingriff | Weiterhin extern offen. Die lokale Ursache der früheren praktischen Unerreichbarkeit ist beseitigt: Nach kontrolliertem Fehler ist ein zeitlich gedrosselter automatisierter späterer Übergang prinzipiell möglich. | **extern offen, lokal nicht mehr konzeptuell blockiert** |
| 7.8 Vorregistrierte Schritt-5-ISIN erhalten genau einen deduplizierten Erstabruf und durchlaufen den normalen Pfad | Backfill idempotent, Migration 0006 auf Altbestand eigenständig geprüft, Legacy-`failed` wird einmal wiederaufgenommen; Unique-Grenze bleibt wirksam. | **erfüllt lokal** |

## Schlussbewertung

Die Korrektur ist substanziell und nicht nur testkosmetisch. Die zentrale Betriebsantwort lautet jetzt: ein kontrollierter HSBC-/Validierungsfehler bleibt ehrlich `failed`, erzeugt keine clientgetriebene Schleife, wird aber zeitverzögert auf derselben durable Jobzeile wieder aufgenommen; nach dokumentiertem Budget endet das ehrlich terminal. Das Verwerfungs-Crash-Fenster ist im normalen Zeitverlauf geschlossen, und die Crash-Recovery ist nicht mehr unbegrenzt.

Meine unabhängige Bewertung lautet daher **bestanden mit Restrisiken** für die lokale erneute Abnahme. Die Restrisiken R1–R3 sind mittlere technische Härtungs- beziehungsweise Betriebsfragen und keine erneute Verkehrung der zentralen Zustands-Ehrlichkeit. Sie sollten vor der finalen produktiven Gesamtbewertung entschieden oder behoben werden. AK 7.7 kann erst die reale Testinstanz endgültig beweisen.
