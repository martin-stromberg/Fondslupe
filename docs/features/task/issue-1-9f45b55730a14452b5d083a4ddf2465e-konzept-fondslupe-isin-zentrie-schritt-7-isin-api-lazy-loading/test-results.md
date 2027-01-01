# Testergebnisse — Schritt 7

## Ausgeführte Qualitätsprüfungen

| Prüfung | Ergebnis |
|---|---|
| `dotnet build` der Gesamtlösung | erfolgreich, 0 Warnungen, 0 Fehler |
| `dotnet test` Debug | **366/366 bestanden**, 0 übersprungen, 0 fehlgeschlagen |
| `dotnet test` Release | **366/366 bestanden**, 0 übersprungen, 0 fehlgeschlagen |
| `dotnet test` Release mit XPlat-Code-Coverage | **366/366 bestanden**; Line-Coverage **90,23 %**, Branch-Coverage **78,16 %** |
| fokussierter Regressionstestlauf `FundApiContractTests`/`InitialRetrievalJobStoreRetryPolicyTests` | **23/23 bestanden** |
| Protokollscan des fokussierten Regressionstestlaufs | **0** Einträge `HttpIssuerEgressGateway`, **0** Einträge `Issuer egress started`; kein produktiver Emittentennetzaufruf |
| `dotnet format --verify-no-changes --no-restore` | erfolgreich, keine Abweichungen |
| `npm install` | erfolgreich; npm meldet unverändert transitive Audit-Hinweise im Release-Tooling, kein Testfehler |
| `npm run test:release` | **33/33 bestanden** |

## Zentrale automatisierte Nachweise

### Lazy-End-to-End-Übergang (AK 7.1/7.3)

`UnknownSupportedIsin_ReturnsNonBlockingPendingThenInProgressAndAvailableAfterFixtureRetrieval`

- erste HTTP-Antwort `pending` / `initial-retrieval-queued`,
- keine Blockade durch den Emittentenabruf,
- während kontrolliert blockiertem Fixture-Gateway `in-progress`,
- nach Freigabe und erfolgreicher Validierung `available`,
- 1290 reale Fixture-Positionen aus dem HSBC-Golden-Stand,
- Emittenten-Stichtag, Abrufzeitpunkt, Quelle, Coverage, Content-Hash und Validierungsmetriken,
- erfolgreiche Antworten tragen `Cache-Control: no-store`,
- genau ein Fonds, ein durable Job, ein Snapshot und ein Gateway-Aufruf.

### Parallelität und Deduplizierung (AK 7.2)

`ParallelRequestsOfSameUnknownIsin_CreateOneRegistrationAndOneDurableJob`

- mehrere parallele HTTP-Anfragen erzeugen genau eine Registrierung und genau eine Jobzeile,
- manueller zweiter Insert in `fund_initial_retrieval_jobs` scheitert mit SQLite-Constraint,
- nach Freigabe des Fixture-Gateways entsteht genau ein Gateway-Abruf und ein Snapshot,
- Folgeaufrufe erzeugen keine weiteren Jobs oder Abrufe.

### Fehlerinjektion Adapter-Timeout

`AdapterTimeout_ProducesHonestFailedStateWithoutPartialSnapshotOrImplicitRetry`

- ehrlicher Fehlerzustand `failed` mit durablem `nextRetryAtUtc`,
- Reason-Code `initial-retrieval-failed:egress-timeout`,
- keine Snapshots, keine Positionen,
- sofortige Wiederholungsaufrufe erzeugen keinen zweiten Abruf und keinen GET-Retry.

### Fehlerinjektion Validierung

`ValidationRejection_ProducesHonestFailedStateAndKeepsStoreFreeOfPartialData`

- ehrlicher Fehlerzustand `failed` mit Validierungscode und späterem durablem Wiederanlaufzeitpunkt,
- kein Partialbestand in `fund_snapshots`/`snapshot_positions`,
- Ablehnungsereignis bleibt auditierbar.


### Abnahme-Regression B1: Verwerfungs-Crash-Fenster ohne Zweitabruf

`ValidationRejectionCrashWindow_RecoveryAdoptsDurableRejectionWithoutSecondIssuerRequest`

- reale Adapter-/Validierungskette erzeugt zuerst genau ein `rejected`-Ereignis mit
  `reference-date-too-old`, während dieselbe Jobzeile durable `running` bleibt,
- simulierter Prozesswechsel vor `MarkFailed`,
- Recovery übernimmt das persistierte Verwerfungsereignis als `failed`,
- null Gateway-Aufrufe nach dem Neustart, Attempts bleiben 1, kein zweites Validierungsereignis,
  kein Snapshot,
- API bleibt ehrlich `failed:reference-date-too-old` und zeigt den späteren `nextRetryAtUtc`.

`HistoricalValidationRejectionBeforeAttemptStart_IsNotMisattributedToRecoveredJob`

- eine vor Jobstart erzeugte historische Verwerfung wird nicht dem späteren Versuch zugeordnet,
- Recovery requeued in diesem Negativfall statt falsch terminal zu schließen.

### Abnahme-Regression B2: kontrollierter Wiederanlauf ohne GET-Loop

`ControlledFailure_RearmsAutomaticallyOnlyAfterBackoffAndCanBecomeAvailableWithoutGetLoop`

- erster Adapter-Timeout wird `failed` mit persistentem `nextRetryAtUtc`,
- 20 wiederholte Status-/Holdings-GETs erzeugen keinen zweiten Gateway-Aufruf und verändern das
  Backoff nicht,
- nach Ablauf der ersten Backoff-Stunde führt der Worker denselben Job automatisch erneut aus,
- nach simulierter Quellverbesserung wird derselbe eine Jobdatensatz mit Attempts = 2 `succeeded`
  und die API `available`.

`ValidationRejection_RearmsAfterBackoffWithoutGetAcceleration`

- HSBC-typische `reference-date-too-old`-Verwerfung bleibt zunächst `failed`,
- zehn wiederholte GETs erzeugen keinen zweiten Abruf,
- nach einer Stunde erfolgt genau ein kontrollierter zweiter Versuch; die erneute Verwerfung zählt
  `consecutive_failures = 2` und erzeugt weiterhin keinen Datenbestand.

`LegacyFailedJobWithoutRetryTimestamp_IsRearmedOnceAtUpgradeBoundary`

- eine vor der Retry-Migration entstandene `failed`-Zeile ohne `next_retry_at_utc` wird einmal
  kontrolliert wieder `queued`,
- es entsteht keine zweite Jobzeile und ohne neuen kontrollierten Fehler kein automatischer
  Dauerloop.

### Abnahme-Regression B3: Attempts- und Crash-Recovery-Begrenzung

`ControlledFailureRetryChain_HasBackoffAndFortyAttemptCeiling`

- erste Retry-Abstände 1h und 2h sind durable sichtbar,
- vor Fälligkeit wird nicht re-armed,
- bei 40 aufeinanderfolgenden kontrollierten Fehlern ist `retry_exhausted` gesetzt,
  `next_retry_at_utc` leer und auch nach einem simulierten Jahr erfolgt kein automatischer Neustart.

`CrashRecovery_UsesBackoffAndStopsAtFiveInterruptedAttempts`

- erste Crash-Recovery bleibt sofort,
- zweite Recovery ist vor Ablauf von fünf Minuten nicht claimbar,
- weitere Recoverys werden gestaffelt verzögert,
- die fünfte unterbrochene Ausführung endet mit `crash-recovery-attempts-exhausted`,
  Attempts bleiben bei 5, kein Claim und kein späteres Rearm mehr.

### Nicht unterstützter Emittent (AK 7.4)

`UnsupportedIssuer_ConvergesToStableUnsupportedWithoutGatewayUseOrFollowupFragility`

- keine Adapter-Unterstützung für die gültige Prüf-ISIN,
- null Gateway-Aufrufe,
- stabiler Zustand `unsupported` bei Wiederholung.

### Scope, Widerruf und Seiteneffekte (AK 7.5)

`DataReadScope_IsRequiredAndRevocationIsAuditedUniformly`

- unauthentisch 401,
- falscher Scope 403,
- IP-Beschränkung 403,
- Widerruf führt zu einheitlichem 401,
- positive und negative Entscheidungen sind auditiert,
- abgelehnte Aufrufe erzeugen keine Fonds-/Jobzeilen.

### Neustart mit queued Job (AK 7.6)

`RestartWithQueuedInitialJob_ReexecutesSameDurableJobAndReachesAvailable`

- queued Job überlebt den Hostwechsel,
- dieselbe durable Zeile wird ausgeführt,
- `available` nach genau einem Fixture-Abruf.

### Restart-Backlog und vermeidbare Zweitabrufe

`RestartBacklog_DoesNotBlockHostStartupBehindSynchronousIssuerGateway`

- synchron blockierendes Gateway-Testdouble modelliert die bounded Produktivbauweise,
- Host-Start wird durch die Hintergrundausführung nicht blockiert,
- derselbe durable Job läuft anschließend kontrolliert zu Ende.

`ExistingSnapshotAtRestart_ClosesQueuedJobWithoutSecondIssuerRequest`

- persistenter Sonderfall „Snapshot bereits vorhanden, Job noch queued“,
- Worker schließt denselben Job ohne erneuten Emittentenabruf,
- null Gateway-Aufrufe, keine Dublette, API-Zustand `available`.

### Realer Prozess-Kill während Emittentenabruf (AK 7.6)

`ProcessKillDuringIssuerRetrieval_RecoversSameDurableJobWithoutDuplicateOrMassRetrieval`

- separater Crash-Probe-Prozess claimt den durable Job und startet die echte Adapterausführung
  an einem intern niemals antwortenden Gateway,
- Test killt den Prozess nach Erreichen dieser Abrufgrenze,
- der durable Zustand bleibt zunächst `running`,
- ein Neustart mit pausierter Ausführung recovered dieselbe Zeile bereits netzfrei zu `queued`,
- ein anschließender aktiver Neustart führt denselben Job ab und erreicht `available`,
- Attempts = 2, aber Jobanzahl = 1 und Fixture-Gateway-Aufrufe im aktiven Neustart = 1.

### Realer Prozess-Kill nach Legacy-Registrierung (AK 7.6/7.8-Grenze)

`ProcessKillImmediatelyAfterCommittedLegacyRegistration_PreservesRegistrationAndNextLazyRequestCreatesOneJob`

- separater Prozess committed nur die Registrierung und wird gekillt,
- Registrierung überlebt,
- nächste berechtigte Lazy-Anfrage erzeugt genau einen durable Job,
- kein Snapshot wird erfunden.

### Upgrade-Backfill (AK 7.8)

`UpgradeBackfill_PreregisteredIsinGetsExactlyOneJobAndLazyQueryDuringBackfillDoesNotDuplicateIt`

- Schritt-5-artige Registrierung ohne Job,
- Upgrade-Start mit aktivem Worker erzeugt genau einen Backfill-Job,
- eine im selben Altbestand bereits `unsupported` markierte ISIN erhält keinen Backfill-Job und keinen Gateway-Abruf,
- gleichzeitige Lazy-Anfrage während des laufenden Backfills erzeugt keine Dublette,
- erfolgreicher Abschluss mit genau einem Gateway-Abruf.

### Weitere Vertrags- und Robustheitsnachweise

- vorhandener valider Snapshot wird mit Metriken ausgegeben und löst keinen Lazy-Job aus,
- `stale` behält Bestandsdaten ehrlich und löst keinen impliziten neuen Abruf aus,
- persistentes unsupported bleibt auch mit vorhandenem Snapshot erkennbar,
- ungültige ISIN-Formen und Prüfziffern liefern 400 ohne Seiteneffekte,
- Datenbankfehler liefern 503 `FUND_STORE_UNAVAILABLE` ohne vorgetäuschten Fachzustand,
- Enum-/Wire-State-Coverage für die neuen Zustände ist explizit abgesichert.

## Fehlerhistorie des Implementierungslaufs

Der erste fokussierte Lauf zeigte vier Fehler. Ursachen und Behebung:

1. Testhost-Konfiguration des Workers griff nicht zuverlässig; dadurch waren Worker in angeblich
   deaktivierten Hosts aktiv und einzelne Läufe nutzten das produktive Gateway. Durch lazy Options-
   Auflösung aus finaler `IConfiguration` und netzunabhängige Testhost-Defaults behoben.
2. Ein Test erwartete den falschen Emittenten-Anzeigenamen; an die tatsächliche Adapter-
   Selbstbeschreibung angepasst.
3. Die aus (1) folgenden Zustandsflanken (`queued`/`running`, `pending`/`in-progress`)
   verschwanden nach der Konfigurationskorrektur.
4. Die ursprüngliche Recoveryprobe wurde anschließend zusätzlich von SQL-Simulation auf einen realen
   Prozess-Kill während der Adapterausführung gehärtet.

Nach diesen Korrekturen sind alle genannten Debug- und Release-Läufe vollständig grün.

## Externer Restnachweis

AK 7.7 verlangt die reale Verifikation von HSBC `IE00B4X9L533` auf der Testinstanz. Diese kann erst
nach Owner-Merge und installierbarer Paketverfügbarkeit erfolgen. Die lokalen Fixture-Nachweise
ersetzen diesen externen Nachweis nicht; sie beweisen die vollständige lokale Adapter-,
Validierungs-, Persistenz- und API-Kette ohne externe Netznutzung.
