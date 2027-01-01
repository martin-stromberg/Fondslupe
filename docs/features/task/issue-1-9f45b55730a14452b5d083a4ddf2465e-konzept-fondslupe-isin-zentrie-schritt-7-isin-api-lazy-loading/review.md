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

## Ergebnis des Selbstreviews

Die lokal beweisbaren Anforderungen sind implementiert und automatisiert nachgewiesen. Es sind keine
bekannten Produktdefekte offen. AK 7.7 ist ehrlich als externer Restnachweis ausgewiesen und wird
nicht durch Fixture-Tests vorgetäuscht.
