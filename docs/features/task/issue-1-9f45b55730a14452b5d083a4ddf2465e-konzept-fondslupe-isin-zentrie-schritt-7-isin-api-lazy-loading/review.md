# Selbstreview — Schritt 7

## Vorgehen

Die Implementierung wurde nach dem ersten grünen Build nicht sofort als fertig behandelt, sondern
gezielt gegen die Akzeptanzkriterien und gegen typische Lügen einer Lazy-Pipeline geprüft:

- Zustandsübergänge statt nur Datenbankzeilen,
- reale Prozessabbrüche statt reiner SQL-Simulation,
- Parallelität und SQLite-Unique-Grenze,
- Netzunabhängigkeit der Tests,
- keine impliziten Massen- oder Dauerretries,
- Vertrags- und Dokumentationskonsistenz,
- Format- und Architekturscan.

## Gefundene und behobene Defekte

### 1. Testhost-Konfiguration des Workers griff zunächst nicht zuverlässig

Der erste Testlauf zeigte unerwartete `running`-/`in-progress`-Zustände in Hosts, die den Worker
ausdrücklich deaktiviert hatten. In der Folge führten solche Hosts ohne Gateway-Testdouble sogar
reale Gateway-Aufrufe aus. Ursache war die zu frühe Materialisierung von
`InitialRetrievalOptions` aus `builder.Configuration`, bevor die finale Testhost-Konfiguration
zuverlässig berücksichtigt wurde.

**Korrektur:** Die Optionsinstanz wird nun lazy über den finalen `IConfiguration`-Dienst erzeugt.
Zusätzlich ist der Worker in `UpdateApiTestHost` standardmäßig deaktiviert; nur Tests, die ihn
explizit aktivieren, tun dies zusammen mit einem Fixture-Gateway. Ein anschließender Protokollscan
der API-Vertragstests zeigte keinerlei `HttpIssuerEgressGateway`- oder Egress-Logeinträge mehr.

### 2. Falsche Erwartung des Emittenten-Anzeigenamens im End-to-End-Test

Der Test erwartete zunächst `HSBC`, obwohl die adapterseitige Selbstbeschreibung wahrheitsgemäß
`HSBC Asset Management` liefert. Das war ein Testfehler, kein Produktfehler.

**Korrektur:** Erwartung an die tatsächliche persistente Adapter-Selbstbeschreibung angepasst.

### 3. Prozessabbruchtest war zunächst zu stark SQL-simuliert

Die Recovery eines unterbrochenen `running`-Jobs wurde anfangs durch manuelles Umschreiben des
Jobzustands vorbereitet. Das prüfte zwar die Recovery-Logik, aber nicht den entscheidenden
Korrektheitsrand „Prozess stirbt, nachdem der durable running-Zustand committed wurde und während
der Adapter am Gateway wartet“.

**Korrektur:** Der Snapshot-Crash-Probe-Prozess wurde um einen Modus `run-blocking-retrieval`
erweitert. Er registriert die ISIN, erzeugt und claimt denselben durable Job, startet die echte
Adapter-Ausführung gegen ein intern niemals antwortendes Gateway-Testdouble und wird dann vom Test
real gekillt. Der Neustarttest prüft Recovery, denselben Job, Attempts = 2, genau einen
Fixture-Gateway-Abruf und `available` ohne Duplikat.

### 4. Formatverletzungen durch plattformbedingte Zeilenenden

`dotnet format --verify-no-changes` meldete zunächst zahlreiche ENDOFLINE-/Whitespace-Fehler,
überwiegend wegen durch Skriptbearbeitung entstandener CRLF-Abweichungen.

**Korrektur:** `dotnet format` wurde ausgeführt; die anschließende Verify-Prüfung ist sauber.

### 5. Host-Start konnte bei Restart-Backlog hinter synchronem Gateway hängen

Die Gateway-Stelle aus Schritt 6 ist bewusst synchron und bounded. Ohne ein frühes asynchrones
Yield hätte ein Neustart mit queued/backfilled Jobs diesen Pfad innerhalb des Hosted-Service-Starts
ausführen und das Anwendungsstartup blockieren können. Die Fixture-Tests mit asynchronem Barrier-
Gateway zeigten diesen Unterschied zunächst nicht.

**Korrektur:** Recovery/Backfill als lokale Datenbankwahrheit laufen weiterhin vor dem ersten
Serving, danach zieht `Task.Yield` die eigentliche Emittentenausführung aus dem Host-Start. Ein
Regressionstest mit synchron blockierendem Gateway-Testdouble beweist, dass der Host startet,
während derselbe durable Job im Hintergrund wartet und anschließend kontrolliert abgeschlossen wird.

### 6. Crash-Fenster nach erfolgreichem Snapshot-Import konnte einen vermeidbaren Zweitabruf auslösen

Wenn der Prozess nach dem atomischen Snapshot-Import, aber vor der Terminalmarkierung des Jobs
stirbt, würde eine reine Recovery denselben Job erneut zum Emittenten schicken, obwohl das fachliche
Ziel bereits persistent erreicht ist.

**Korrektur:** Der Worker prüft unmittelbar vor Ausführung, ob bereits ein valider Snapshot existiert,
und schließt den durable Job dann ohne erneuten Netzabruf. Ein Restart-Test mit diesem persistenten
Zustand beweist null Gateway-Aufrufe und `available`.

### 7. Anwenderdokumentation beschrieb noch den inerten Schritt-5-Vertrag

Die bestehende Hilfedatei behauptete weiterhin `registered-no-retrieval-pipeline` und einen
deaktivierten Modus. Das wäre nach Aktivierung des Lazy-Loadings eine vertragliche Falschaussage
gewesen.

**Korrektur:** `docs/help/isin-api-vertrag.md` wurde vollständig auf den aktiven Vertrag
aktualisiert: Zustände, Reason-Codes, Beispielantworten, Datennullsemantik, Fehler-, Neustart- und
Upgrade-Verhalten.

### 8. Upgrade-Backfill war für spätere administrative Sperrzustände nicht positiv genug begrenzt

Die ursprüngliche Backfill-Bedingung nahm alle nicht-`unsupported` Fonds auf. Das war mit dem
heutigen Schema funktional gleichwertig, hätte aber einen später hinzugefügten administrativen
Sperrzustand stillschweigend als abrufbar interpretieren können. Schritt 7 soll gesperrte ISIN nur
vorbereitend berücksichtigen, nicht ihre Verwaltung vorziehen.

**Korrektur:** Der Backfill ist jetzt positiv auf Fonds im `pending`-Supportzustand und bekannte
abrufbare Emittentenzustände begrenzt. Der Upgrade-Test enthält zusätzlich eine vorregistrierte
`unsupported`-ISIN und beweist, dass sie weder Job noch Gateway-Aufruf erhält.

### 9. Betriebspause unterdrückte zunächst auch ehrliche durable Recovery-/Backfill-Fakten

Die Konfiguration `Fondslupe:InitialRetrieval:Enabled=false` sollte nur die Emittentenausführung
pausieren. In der ersten Verschaltung kehrte der gesamte Hosted Service dagegen bereits vor Recovery
und Upgrade-Backfill zurück. Ein zuvor hart abgebrochener `running`-Job hätte dadurch während der
Betriebspause weiterhin falsch als aktiv `in-progress` ausgesehen, obwohl kein Worker mehr existierte.

**Korrektur:** Recovery und Upgrade-Backfill laufen jetzt auch bei pausierter Ausführung als lokale
netzfreie durable Wahrheitsübergänge; nur das Claimen und Ausführen von Emittentenarbeit wird pausiert.
Der reale Kill-Test startet zwischen Kill und aktivem Recovery-Lauf zusätzlich einen pausierten Host
und beweist den Übergang `running` → `queued` derselben einzigen Jobzeile.


### 10. Abnahmebefund: Verwerfungs-Crash-Fenster erzeugte einen zweiten Emittentenabruf

Die unabhängige Probe zeigte, dass eine bereits persistente Validierungsverwerfung
(`reference-date-too-old`) bei einem Crash vor der Job-Terminalmarkierung nicht als Endzustand
übernommen wurde. Die Recovery requeued den Job und der Worker rief den Adapter erneut auf.

**Korrektur:** `RecoverInterruptedJobs` korreliert jetzt `rejected`-Validierungsereignisse über
`occurred_utc >= started_utc` mit dem unterbrochenen Versuch. Weil genau eine Jobzeile seriell
ausgeführt wird, kann ein solches Ereignis nur zu diesem Versuch gehören; ältere vor-Schritt-7-
Verwerfungen vor dem Jobstart werden ausdrücklich nicht zugeordnet. Bei Treffer wird dieselbe Zeile
ohne Adapteraufruf und ohne zweites Validierungsereignis als `failed` geschlossen. Der Regressionstest
`ValidationRejectionCrashWindow_RecoveryAdoptsDurableRejectionWithoutSecondIssuerRequest` baut die
Prüfer-Probe nach und beweist `adapterCallsAfterRestart = 0`, `attempts = 1` und genau ein
Validierungsereignis. `HistoricalValidationRejectionBeforeAttemptStart_IsNotMisattributedToRecoveredJob`
beweist zusätzlich die negative Korrelationsgrenze für Altverwerfungen.

### 11. Abnahmebefund: Terminal `failed` hatte keinen produktiven Wiederanlaufpfad

Die frühere Entscheidung „ewig terminal“ verhinderte zwar GET-Loops, ließ aber eine ISIN nach der
für monatliche HSBC-Lieferungen normalen Zwischenlage `reference-date-too-old` praktisch dauerhaft
datenlos.

**Designentscheidung und Korrektur:** Es wurde eine zeitgesteuerte, durable Retry-Kette auf derselben
eindeutigen Jobzeile implementiert — bewusst nicht GET-getrieben. Kontrollierte Adapter- und
Validierungsfehler werden nach 1h, 2h, 4h, 8h, 16h und danach höchstens täglich erneut eingeplant.
Die tägliche Plateau-Kadenz ist an monatlicher Emittentenlieferung ausgerichtet; minütliche Retries
wären ohne fachlichen Mehrwert Emittentenmissbrauch. Wiederholte GETs verändern den Zeitpunkt nicht.
Während des Backoffs bleibt die API ehrlich `failed` und disclosure zeigt `nextRetryAtUtc`; erst beim
tatsächlichen Rearm wird dieselbe Zeile `queued`. Höchstens 40 aufeinanderfolgende kontrollierte
Fehler überspannen wegen des anfänglich exponentiellen Backoffs mehr als einen monatlichen
Lieferzyklus; danach endet die Kette ehrlich mit `retry-attempts-exhausted`. Bereits vor dieser
Korrektur vorhandene `failed`-Jobs ohne Retry-Zeitpunkt werden beim Upgrade einmal wiederaufgenommen.
Die Tests `ControlledFailure_RearmsAutomaticallyOnlyAfterBackoffAndCanBecomeAvailableWithoutGetLoop`
und `ValidationRejection_RearmsAfterBackoffWithoutGetAcceleration` beweisen sowohl den späteren
Erfolgspfad als auch den HSBC-typischen Verwerfungs-Wiederanlauf ohne GET-Beschleunigung.
`LegacyFailedJobWithoutRetryTimestamp_IsRearmedOnceAtUpgradeBoundary` sichert die einmalige
Upgrade-Aufnahme alter `failed`-Zeilen ohne dauerhafte Loop-Semantik ab.

### 12. Abnahmebefund: Recovery besaß weder Attempts-Obergrenze noch Backoff

Eine Crash-Neustartschleife konnte `attempts` unbegrenzt erhöhen und denselben Emittentenabruf immer
wiederholen.

**Korrektur:** Crash-Recoverys werden separat gezählt. Die erste Recovery bleibt aus Verfügbarkeits-
gründen sofort ausführbar; die zweite bis vierte erhalten 5 Minuten, 15 Minuten beziehungsweise
1 Stunde Backoff. Die fünfte unterbrochene Ausführung schließt terminal mit
`crash-recovery-attempts-exhausted` und `retry_exhausted`. Kontrollierte Fehler nutzen die oben
beschriebene 40er-Kette; `ControlledFailureRetryChain_HasBackoffAndFortyAttemptCeiling` und
`CrashRecovery_UsesBackoffAndStopsAtFiveInterruptedAttempts` prüfen Grenze, Backoff und dauerhaftes
Ende ohne erneutes Rearm.

### 13. Abnahmebefund R1 (Durchlauf 2): Verwerfungskorrelation war eine Wanduhr-Heuristik

Die Recovery korrelierte ein durables Validierungsverwerfungsereignis ausschließlich über
`occurred_utc >= started_utc`. Die Angreiferprobe des unabhängigen Prüfers zeigte: Springt die
System-UTC nach dem Claim und vor dem Validierungscommit zurück, liegt das durable terminale
Ergebnis scheinbar vor dem Versuch, wird nicht adoptiert und der Emittent wird ein zweites Mal
aufgerufen.

**Korrektur (strukturelle Variante c, High-Watermark):** Die Korrelation nutzt keinerlei
Zeitstempelvergleich mehr. `snapshot_validation_events` ist append-only mit streng monotonen
AUTOINCREMENT-Ids; Ereignis-Inserts erfordern den Schreib-Lock. Beim Claim wird in derselben
atomaren immediate-Transaktion wie dem Übergang nach `running` der aktuelle Maximalwert der
Ereignis-Ids des Fonds als `validation_event_high_watermark` in der Jobzeile vermerkt (Migration
`0007-attempt-correlation-watermark` in `DatabaseInitializer.cs` sowie `ClaimNextQueued` in
`FundInitialRetrievalJobStore.cs`). Ein Ereignis des beginnenden Versuchs kann niemals eine Id am
oder unter dem Wasserstand erhalten — unabhängig von jeder Uhr. Die Recovery fragt ausschließlich
`e.id > watermark AND outcome = 'rejected'` ab (`GetLatestRejectedValidationEventAfterId` in
`HoldingsSnapshotService.cs`).

**Begründung der Variantenwahl:** Variante (a), die gemeinsame Transaktion aus Validierungspersistenz
und Job-Terminalmarkierung, wurde verworfen, weil sie das Exactly-once-Fenster nicht schließt,
sondern verlagert: Stirbt der Prozess nach dem Emittentenabruf, aber vor dem Commit der gemeinsamen
Transaktion, wird alles zurückgerollt und der Emittent erneut gefragt — die Adoption des durable
terminalen Ergebnisses, die genau diesen Zweitabruf vermeidet, entfiele. Zudem müsste die
Jobkorrelation quer durch die Adapterpipeline gereicht werden. Variante (b), eine Ereignis-Id im
Job, beantwortet die Erstzuordnung nicht, weil das Ereignis zum Claim-Zeitpunkt noch nicht existiert.
Die Wasserstand-Variante (c) ist die vom Prüfer selbst nahegelegte und die einzige, die die Adoption
uhrunabhängig strukturell macht.

**Upgrade-Kante:** Für bei der Migration gerade `running` gewesene Altzeilen kann kein Wasserstand
mehr nachträglich korreliert werden; die Migration setzt ihren Wasserstand auf das dann aktuelle
Maximum, sodass ihre toten Versuche konservativ nicht adoptiert, sondern unter der begrenzten
Unterbrechungspolitik erneut ausgeführt werden — die konservative Richtung, nie ein falsches
terminales Ergebnis.

**Regressionstests:** `ValidationRejectionPersistedAfterBackwardsClockJump_IsStillAdoptedThroughTheWatermark`
baut die Prüfer-Probe mit zwei Minuten UTC-Rücksprung nach (`occurred_utc` liegt nachgewiesen vor
`started_utc`, trotzdem Adoption ohne Zweitabruf);
`ValidationRejectionOfPreviousAttempt_IsNeverAdoptedByLaterAttemptEvenWithForwardsClockJump` prüft
die Gegenrichtung; der Altbestandstest
`HistoricalValidationRejectionBeforeAttemptStart_IsNotMisattributedToRecoveredJob` verifiziert nun
zusätzlich den erfassten Wasserstand.

### 14. Abnahmebefund R2 (Durchlauf 2): Ordentliche Shutdowns umgingen die Unterbrechungsbegrenzung

Der Shutdown-Pfad `RequeueRunning` stellte laufende Jobs ohne Zähler, ohne Backoff und ohne
`next_retry_at_utc` wieder in die Queue; zehn Shutdown-Generationen erzeugten zehn Emittentenabrufe.

**Korrektur:** Ordentliche Shutdowns zählen in dieselbe Unterbrechungsserie wie Crash-Recoverys
(gemeinsame atomare `ApplyInterruptionPolicy` in `FundInitialRetrievalJobStore.cs`). Begründung der
Semantik: Der Emittentenabruf ist in beiden Fällen derselbe — die Quelle erfährt nicht, ob der Host
ordentlich oder hart verschwunden ist — also ist das Schutzbedürfnis identisch; nur die
Fehlercodierung unterscheidet ehrlich (`host-shutdown-during-retrieval` versus
`process-restart-during-retrieval`). Die erste Unterbrechung bleibt aus Verfügbarkeitsgründen
sofort, dann 5min/15min/1h; die fünfte schließt terminal. Die Politik läuft in einer einzigen
immediate-Transaktion und berührt nur Zeilen, die noch `running` sind — ein verspätetes
Shutdown-Signal kann einen bereits durable geschlossenen Versuch nie wiederbeleben.

**Regressionstest:** `OrderlyShutdownRequeues_CountIntoTheSameBoundedInterruptionSeriesAndStopAtFive`
baut die 10-Generationen-Probe nach: höchstens fünf Ausführungen, Backoff-Leiter 0/5min/15min/1h,
danach terminal ohne Rearm auch nach 30 Tagen;
`OrderlyShutdownRequeue_OfSingleInterruption_IsImmediateAndHonestlyCoded` sichert Codierung und
Sofort-Requeue der ersten Unterbrechung.

### 15. Abnahmebefund R3 (Durchlauf 2): Worker war gegen SQLite-Lock-Sättigung nicht resilient

Eine dauerhaft saturierende Schreibsperre erzeugte nach dem 30-Sekunden-Busy-Timeout eine
unbehandelte `SqliteException` im Worker; nach dem Standardverhalten von `BackgroundService` stoppt
eine solche Ausnahme den Host.

**Korrektur:** Die Worker-Schleife fängt transiente Persistenzfehler (`SQLITE_BUSY`/`SQLITE_LOCKED`,
Fehlercodes 5/6) pro Iteration kontrolliert ab und verschiebt die Arbeit auf den nächsten
Poll-Zyklus, statt inline weiterzuwarten (`FundRetrievalContracts.cs`). Begründung der Wahl: Das
30-Sekunden-Busy-Timeout ist bereits das inline-Wartebudget; weitere inline-Wiederholungen
verlängern nur die Saturierungsphase, während die durable Jobzeile ohnehin nichts verlieren kann —
der Poll ist die bereits vorhandene netzfreie Kadenz. Damit ein durch die abgebrochene Transition
verwaister `running`-Job nicht bis zum nächsten Prozessneustart hängt, läuft die Recovery jetzt am
Kopf jeder Iteration: Der Worker ist der einzige serialisierte Ausführer, daher ist jede zwischen
den Iterationen beobachtete `running`-Zeile notwendigerweise verwaist. Auch die Starttransitionen
sind gegen transiente Sperren abgefedert. Nicht-transiente Fehler (Schema-/Integritätsverletzungen)
propagieren weiterhin — fail-fast bei Korruption bleibt richtig.

**Verbindungskonfiguration:** Der Busy-Timeout entspricht dem Microsoft.Data.Sqlite-`Default Timeout`
und war damit bereits sinnvoll bei 30 Sekunden; er ist jetzt explizit und über
`Fondslupe:DatabaseBusyTimeoutSeconds` begrenzt konfigurierbar (vor allem für begrenzte Tests).
Zusätzlich aktiviert die Initialisierung WAL (`PRAGMA journal_mode=WAL`, persistente
Dateieigenschaft): Leser blockieren nie hinter dem einzelnen Schreiber und umgekehrt — genau die
Leser/Schreiber-Konkurrenz, die der Prüfer als Verstärker beschrieb. Die Verstärkungsbeobachtung
selbst wurde klein mitbehoben: `EnsureFund` besitzt jetzt einen reinen Read-fast-path für bereits
registrierte ISIN ohne Issuer-Anhängung — lesende API-Aufrufe werden echte SQLite-Leser statt
Schreibtransaktionen mit `INSERT ... ON CONFLICT` (`HoldingsSnapshotService.cs`). Das ist die kleine,
strukturell saubere Variante; ein vollständiger Umbau aller Fachlesungen wurde als nicht klein
behebbarer Teil ehrlich nicht aufgeblasen.

**Regressionstest:** `WorkerSurvivesTransientDatabaseLockSaturationAndResumesAfterRelease` hält die
Datenbank über eine zweite Verbindung dauerhaft schreibgesperrt (Busy-Timeout im Test auf eine
Sekunde verkürzt), startet den echten Worker und beweist: keine Faultierung des Worker-Tasks
während der Saturierung, und nach dem Freigeben erreicht derselbe Job seinen terminalen durable
Zustand. `DatabaseUsesWriteAheadLoggingAndAttemptCorrelationMigration` verifiziert WAL und
Migration 0007.

### 16. Prä-existente Flake im Prozess-Kill-Recoverytest gehärtet

`ProcessKillDuringIssuerRetrieval_RecoversSameDurableJobWithoutDuplicateOrMassRetrieval` zeigte eine
zeitweise Race bereits im unveränderten Baseline-Code (in Wiederholungsläufen je ein Fehler sowohl
vor als auch nach der vorliegenden Korrektur, also nicht von ihr verursacht): Der Einmal-Assert auf
`queued` unmittelbar nach dem Kill eines externen Prozesses ignoriert, dass Datei-Lock- und
WAL-Aufräumung nach Prozesstod betriebssystemseitig nicht synchron mit `WaitForExit` ist. Der
Assert ist jetzt ein begrenztes `WaitUntilAsync` auf denselben durable Zustand — keine
Vakuum-Verwässerung: Schlägt die Recovery wirklich fehl, läuft die Wartezeit ab und der Test
schlägt weiterhin fehl.

### 17. Erst-Response-Determinismus gegen die netzfreie Unsupported-Race gehärtet

Die gehärteten Suite-Wiederholungsläufe machten eine prä-existente Race sichtbar: Die
Unsupported-Auflösung ist netzfrei und schnell genug, den Fonds über `MarkFundUnsupported` bereits
unsupported zu markieren, während die allererste API-Antwort noch zusammengesetzt wird. Die zweite
mutable Zustandslesung in `RegisterScheduleAndReadFacts` konnte dann trotz soeben erzeugtem Job
bereits `unsupported` sehen — die erste Antwort war eine Race gegen den Worker, obwohl der Vertrag
und das Selbstreview sie als deterministische Scheduling-Commit-Aussage beschreiben. Dieselbe Race
existierte vor den R1-R3-Korrekturen unverändert; sie wurde erst durch die wiederholten
Vollsuite-Läufe unter Parallellast sichtbar.

**Korrektur:** Hat die aktuelle Anfrage den Job selbst erzeugt, verwendet die Antwortauswertung die
bereits gelesene Erstauswertung des Fondskerns statt einer erneuten mutable Lesung
(`FundContractService.cs`). Scheduling findet nur statt, wenn der Fonds bei dieser Erstlesung
`pending` und datenlos war — damit ist die Erstlesung die ehrliche Registrierungszeitpunkt-Tatsache,
und Folgeaufrufe werten weiterhin ausschließlich den persistenten aktuellen Zustand aus.

## Bewertung der Akzeptanzkriterien

| AK | Selbstbewertung |
|---|---|
| 7.1 | Erfüllt lokal: erste Antwort deterministisch `pending`, dann `in-progress` während kontrolliert blockiertem Gateway und `available` nach Fixture-Import; Gateway-Aufruf genau einmal. |
| 7.2 | Erfüllt: Paralleltest, SQLite-Doppelinsert-Fehlerinjektion und Zählung von Registrierung/Job/Gateway-Abruf. |
| 7.3 | Erfüllt: 1290 Fixture-Positionen, Stichtag, Abrufzeitpunkt, Quelle und Validierungsmetriken werden aus Persistenz/Validierungsereignis geliefert; keine erfundenen Felder. |
| 7.4 | Erfüllt: gültige nicht unterstützte ISIN konvergiert ohne Gateway zu stabilem `unsupported`. |
| 7.5 | Erfüllt: fehlender Scope und widerrufener Token verhindern sowohl Zugriff als auch Registrierung/Job. |
| 7.6 | Erfüllt lokal: echte Prozess-Kills nach Registrierung und während blockiertem Abruf; Neustart recovered dieselbe durable Zeile. |
| 7.7 | Nicht lokal abschließend erfüllbar: reale HSBC-Testinstanzverifikation bleibt externer Restnachweis. Lokal ist die identische Adapter-/Validierungs-/Persistenzkette mit Golden-Fixture nachgewiesen. |
| 7.8 | Erfüllt: Legacy-Registrierung mit deaktiviertem Worker wird beim Upgrade-Start genau einmal dedupliziert backfilled, auch wenn gleichzeitig eine Lazy-Anfrage eintrifft. |

## Restrisiken und bewusste Grenzen

1. **Externe HSBC-Lage:** Erreichbarkeit, Bot-Schutz und aktuelle Datei-/Stichtagsfrische können erst
   auf der Testinstanz bewertet werden. Bei veraltetem Stichtag oder geändertem Format ist ein
   kontrollierter `failed`-Zustand das korrekte Ergebnis, kein Produktdefekt.
2. **Retry-Erschöpfung ist bewusster Endpunkt:** Nach 40 aufeinanderfolgenden kontrollierten
   Fehlversuchen oder fünf unterbrochenen Crash-Ausführungen stoppt der automatische Wiederanlauf
   ehrlich. Das ist eine bewusste Emittenten- und Betriebsschutzgrenze, kein versehentliches
   Datenlosbleiben nach einer einzelnen normalen HSBC-Zwischenlieferung.
3. **In-prozess-serialisierter Worker:** Der Worker serialisiert innerhalb eines Prozesses. Die
   SQLite-Unique-Grenze verhindert Jobdubletten, ist aber kein verteilter Scheduler für mehrere
   aktive Anwendungsinstanzen. Das entspricht dem aktuellen Einprozess-/Einzelinstallationsschritt.
4. **Erstes `pending` ist eine Commit-Zeitpunkt-Aussage:** Der Worker kann den Job unmittelbar danach
   claimen. Die erste Antwort bleibt bewusst die zum Scheduling-Commit wahre queued-Tatsache;
   Folgeaufrufe zeigen den persistenten Fortschritt.
5. **Keine echte Live-Verifikation in automatisierten Tests:** Das ist projektregelkonform und wird
   nicht als Ersatz für AK 7.7 behauptet.
6. **Verbleibendes SQLite-Residuum:** Auch mit WAL bleibt SQLite eine Ein-Schreiber-Datenbank.
   Schreib/Schreib-Dauerkonkurrenz über das Busy-Timeout hinaus wird jetzt transient überstanden,
   kostet aber Worker-Iterationszeit; ein dauerhaft saturierter Bestand verzögert Erstabrufe, ohne
   den Host zu stoppen oder durable Fakten zu verlieren. Fachlesungen mit Issuer-Anhängung
   (Importpfad) bleiben bewusst Schreibtransaktionen; reine API-Lesungen sind seit der Korrektur
   echte Leser.
7. **Wanduhr bleibt Retry-Kadenz, nie Integrität:** Die Backoff-Kadenz durable Kalenderzeiten bleibt
   an die System-UTC gebunden (Prüfer-Beobachtung R5); ein Vorwärtssprung macht Backoffs früher
   fällig, ein Rückwärtssprung verzögert sie. Exactly-once-Integrität hängt seit der Wasserstand-
   Korrektur nicht mehr von der Uhr ab; die Kadenzabhängigkeit ist für Kalenderzeiten strukturell
   nur bedingt vermeidbar.

## Ergebnis des Selbstreviews

Die lokal beweisbaren Anforderungen sind implementiert und automatisiert nachgewiesen. Es sind keine
bekannten Produktdefekte offen. AK 7.7 ist ehrlich als externer Restnachweis ausgewiesen und wird
nicht durch Fixture-Tests vorgetäuscht.
