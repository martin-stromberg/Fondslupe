# Plan-Check — Schritt 7: ISIN-API mit Lazy Loading

## Vollständigkeitsprüfung gegen die Akzeptanzkriterien

| AK | Planabdeckung | Geplanter/primärer Nachweis |
|---|---|---|
| 7.1 | Arbeitspakete 1–4 bauen durable Lazy-Auslösung, serielle Adapterausführung und ehrliche Zustandsprojektion. | `UnknownSupportedIsin_ReturnsNonBlockingPendingThenInProgressAndAvailableAfterFixtureRetrieval` |
| 7.2 | UNIQUE-`fund_id` plus `INSERT ... ON CONFLICT` ist die Deduplizierungsgrenze; Registrierung bleibt idempotent. | `ParallelRequestsOfSameUnknownIsin_CreateOneRegistrationAndOneDurableJob` inklusive direktem UNIQUE-Negativnachweis |
| 7.3 | Arbeitspaket 3 kopiert Positionen, Snapshot-Metadaten, Emittent, letzten erfolgreichen Abruf und Validierungsmetriken ausschließlich aus persistierten Fakten. | End-to-End-Fixturetest sowie `ExistingValidatedSnapshot_IsReportedWithMetricsAndDoesNotCreateLazyJob` |
| 7.4 | Adapterauflösung markiert fail-closed `unsupported`; der terminale Job wird nicht implizit erneut ausgeführt. | `UnsupportedIssuer_ConvergesToStableUnsupportedWithoutGatewayUseOrFollowupFragility` |
| 7.5 | Bestehende einheitliche Client-Scope-Prüfung bleibt vor Registrierung und Jobauslösung. | `DataReadScope_IsRequiredAndRevocationIsAuditedUniformly` plus bestehende Sicherheitstests |
| 7.6 | Startup-Recovery, Shutdown-Requeue, Backfill und Crash-Fenster-Behandlung sind eigene Arbeitspakete. | `RestartWithQueuedInitialJob_ReexecutesSameDurableJobAndReachesAvailable`, `ProcessKillDuringIssuerRetrieval_RecoversSameDurableJobWithoutDuplicateOrMassRetrieval`, `ExistingSnapshotAtRestart_ClosesQueuedJobWithoutSecondIssuerRequest` |
| 7.7 | Nicht lokal ersetzbar; externe Testinstanzprüfung wird registriert statt behauptet. | `pending-verification.md`; lokale Golden-Fixture-Kette nur als technischer Vorabnachweis |
| 7.8 | Upgrade-Backfill beim ersten Start und idempotente Lazy-Nachplanung spätestens bei Anfrage. | `UpgradeBackfill_PreregisteredIsinGetsExactlyOneJobAndLazyQueryDuringBackfillDoesNotDuplicateIt` inklusive unsupported-Ausschluss, `ProcessKillImmediatelyAfterCommittedLegacyRegistration_PreservesRegistrationAndNextLazyRequestCreatesOneJob` |

## Betriebsnachweise im Plan

| Injektion/Randfall | Abdeckung |
|---|---|
| Adapter-Timeout | kontrollierter terminaler `failed`-Zustand, kein Partialsnapshot, keine impliziten Retries |
| Validierungsfehler | kontrollierter `failed`-Zustand mit Verwerfungsereignis |
| parallele gleiche ISIN | eine Registrierung, ein durable Auftrag, genau ein Gateway-Aufruf |
| Prozessabbruch nach Registrierung | registrierter Fonds bleibt erhalten; nächster Start/Anfrage erzeugt genau einen Auftrag |
| Prozessabbruch während Abruf | `running` wird ohne Dublette als derselbe Auftrag recovered |
| widerrufener Token | einheitliche 401/403-Sicherheitsgrenze vor Registrierung/Abruf |
| doppelte Auftragseinreihenfolge | SQLite-UNIQUE-Verletzung am direkten Insert nachgewiesen |
| Upgrade vorregistrierter ISIN | genau ein Backfill-/Lazy-Auftrag auch im Race |
| Persistenzfehler | `503 FUND_STORE_UNAVAILABLE`, kein falsches `pending` |
| Host-Start mit Backlog und synchron gebundenem Gateway | `RestartBacklog_DoesNotBlockHostStartupBehindSynchronousIssuerGateway` |

## Nichtfunktionale Prüfung

- **Netzunabhängigkeit:** Alle automatisierten Nachweise nutzen Fixtures/Testdoubles oder localhost;
  kein Test ruft den realen HSBC-Endpunkt auf.
- **Lastschonung:** ein serialisierter Worker, ein Auftrag je Fonds, keine Fondslisten-Scans, keine
  parallelen Massenabfragen.
- **Atomarität:** Validierung verhindert Partialsnapshots; Jobzustände sind persistent und terminal
  unterscheidbar.
- **Deterministische Tests:** Zustandsflanken werden durch Barrieren und explizit deaktivierte beziehungsweise
  kontrollierte Worker vermieden, nicht durch zufällige Sleeps.
- **Öffentliches Repository:** Der Plan benötigt keine Tokens, Hostnamen, IP-Adressen oder lokalen
  Testinstanzdetails.

## Erkannte Planrisiken und Gegenmaßnahmen

1. **Race zwischen erstem Response-Zustand und schnellem Worker** — Die erste Antwort wird bewusst
   aus der Scheduling-Transaktion als durable queued/pending projiziert; Folgezustände bleiben
   persistent aktuell.
2. **Synchron gebundener Produktiv-Gateway** — Startup-Yield und Regressionstest verhindern, dass
   Backlog-Verarbeitung den Host-Start blockiert.
3. **Crash nach Import vor Jobabschluss** — Worker prüft vor jedem Netzabruf erneut auf einen validen
   Snapshot und schließt den Job dann ohne zweiten Abruf.
4. **Terminale Fehler vs. Wiederanlauf** — Nur unterbrochene nichtterminale Jobs werden requeued;
   `failed`/`unsupported` bleiben stabil und werden nicht durch Lesen erneut ausgelöst.
5. **Veraltete reale HSBC-Quelle** — Lokale Fixture-Verifikation bleibt davon unabhängig; AK 7.7 wird
   nicht vorweggenommen. Ein kontrollierter realer Validierungsfehler wäre keine Erfüllung von AK 7.7.

## Ergebnis

Der Plan deckt alle lokal verifizierbaren Akzeptanzkriterien und geforderten Fehler-Injektionen ab.
AK 7.7 ist bewusst als externer Restnachweis ausgenommen und wird nicht durch lokale Tests ersetzt.
