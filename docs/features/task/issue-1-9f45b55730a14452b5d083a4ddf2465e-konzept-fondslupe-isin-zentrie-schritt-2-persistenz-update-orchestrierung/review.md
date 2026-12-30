# Plan-Review — Schritt 2

## Korrekturstand nach dritter (finaler) negativer unabhängiger Abnahme

Die dritte Abnahme (`acceptance-schritt-2.md`, Abweichung 1) bewies mit einer integrierten Probe aus realen
msTools-Instanzen hinter der realen Orchestrierungsgrenze: Die fixierte Bibliothek 0.11.0-rc.8 löscht in
`ReconcileStatusAsync` veraltete Installationslocks bei jedem Orchestrierungseinstieg — auch bei reinem
`GetStatusAsync` — still und unauditiert, und die Fondslupe-Statusschnittstelle rief die Bibliothek unbedingt
auf, nachdem sie denselben Lock gerade als blockierend ermittelt hatte. Der kontrollierte Resetpfad war dadurch
entwaffnet und die dokumentierte Sperrzusage für veraltete Locks faktisch unhaltbar.

Die kleinräumige Korrektur entkoppelt den Statuspfad von der Bibliotheksreconciliation
(`UpdateOrchestrationService.GetStatusAsync` plus neue `CreateBlockedStatusSnapshotAsync`): Solange die eigene
Reconciler-Erkenntnis einen Installationslock oder nicht importierte Ergebnisevidenz meldet, wird der
Bibliotheksorchestrierer gar nicht erst betreten. Der blockierte Status wird stattdessen aus der dekompiliert
als nebeneffektfrei verifizierten `AutoUpdateStatusService`-Zustandsablage (reine Zustandsdatei-Lesung, keine
Reconciliation, kein Lock-Zugriff) und den physischen Lock-Evidenzen der Paketablage beantwortet; der
maschinell lesbare Code unterscheidet frisch (`UPDATE_LOCK_ACTIVE`) von veraltet/kontrolliert aufzulösen
(`UPDATE_LOCK_STALE`). Zusätzlich unterliegt die statuslesende Nachschau nach Bibliotheksoperationen
(`SafeGetStatusAsync`) jetzt derselben Lock-Evidenzen-Prüfung, weil ein während eines langlaufenden Schritts
über die Veraltungshorizont gelangter Lock dort denselben unauditierten Löschneffekt auslösen könnte.
Die Ablehnungspfade von Check/Download/Apply und des automatischen Laufs wurden erneut statisch verifiziert:
Die Lock-Prüfung liegt vor jedem Bibliothekseintritt; `ResetLockAsync` nutzt ausschließlich nebeneffektfreie
Paketablagen-Leser plus den eigenen auditierten `DeleteLockAsync`-Aufruf und bleibt der einzige
Entfernungspfad. Die dokumentierte Garantie in `docs/installation/installation.md` bleibt unverändert bestehen
und ist jetzt erst wahr; der Statuspfad ist dort präzisiert.

## Korrekturstand nach zweiter negativer unabhängiger Abnahme

Die erste Korrektur hatte die Check→Download-Schrittlücke geschlossen und einen echten Datei-/Datenbank-Rollbackpfad
eingeführt. Die zweite unabhängige Abnahme (`acceptance-schritt-2.2.md`) wies zwei verbleibende produktive
Abweichungen nach: Erstens endete diese Sperre bereits beim detachierten Installationsstart, sodass ein neu
gestarteter Prozess während Health-Probe oder Rollback erneut Updateoperationen annehmen konnte. Zweitens
restaurierte der Datenbank-Rollback auch die unmittelbar zuvor geschriebene Backup-/Apply-Auditierung weg,
ohne den echten Skriptendzustand später in `update_history` nachzutragen.

Beide Punkte sind jetzt korrigiert. Die Orchestrierung besitzt zusätzlich zur prozessinternen Serialisierung den
OS-gestützten Mutex `fondslupe-update-operation.lock` im Update-Arbeitsbereich. Vor jedem Check/Download/Apply
und vor jedem automatischen Impuls wird außerdem der plattenbasierte msTools-Installationszustand geprüft; ein
frischer Lock deckt den kompletten detachierten Austausch-, Neustart-, Health- und Rollback-Zeitraum auch im
neuen Anwendungsprozess ab und führt zu `UPDATE_LOCK_ACTIVE`. Der reine Lockdatei-Rest des eigenen
Operationsmutex ist nach Prozessverlust bewusst keine hängende Sperre, weil der eigentliche Mutex die
OS-Dateisperre ist. `AutoUpdate:HealthTimeoutSeconds` ist zudem auf 600 Sekunden festgelegt, damit der begrenzte Health-/Backend-Wartezeitraum und der rollbacksichere Austausch nicht vorzeitig als veralteter Lock missdeutet werden.

Für die Auditierung schreiben die rollbackfähigen Installationsskripte den Endzustand atomar als
`update-installation-result.json` außerhalb der SQLite-Datei, bevor Lock und Paketdeskriptor freigegeben werden.
Der `Apply`-Endzustand wird beim bloßen detachierten Start nicht mehr als vermeintlich endgültiger Eintrag
persistiert. `UpdateInstallationReconciler` importiert den Marker beim nächsten Start und vor jedem neuen
Updateeinstieg idempotent mit deterministischen Backup-/Apply-/Rollback-Audit-IDs. Dadurch übersteht die
vollständige Verlaufssicht auch die Wiederherstellung der älteren Datenbankdatei; fehlende Einträge werden genau
einmal ergänzt, vorhandene nicht dupliziert. malformed oder nicht importierbare Marker bleiben fail-closed
blockierend statt unbemerkt verworfen zu werden.


## unbewiesen

- Diese Prüfung wurde wegen fehlender technischer Unteragentenfähigkeit direkt im selben Entwicklungslauf erstellt; sie ist keine unabhängige Modell-Instanz. Die Fundstellen wurden dennoch im Endstand gegen Plan, Code und Tests gegengeprüft.
- Reale GitHub-Release-Aktualisierung, echte IIS-/systemd-Neustarts, realer nächtlicher Self-Update-Betrieb und der externe Betriebs-Backupnachweis bleiben bewusst unbewiesen und sind in `docs/projects/task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie/pending-verification.md` registriert. Das ist plankonform und kein offenes Implementierungselement dieses Schritts.

## kaputt

Keine bekannten kaputten Planelemente im Endstand.

## unbekannt

Keine offenen Planfragen.

## Ergebnis

**Status:** Vollständig umgesetzt

## Umgesetzte Planelemente

- [x] Repo-lokale NuGet-Quelle mit fixiertem `msTools.Updater.0.11.0-rc.8.nupkg` — vorhanden in `NuGet.config` und `external/msTools.Updater/msTools.Updater.0.11.0-rc.8.nupkg`; Referenz in `src/Fondslupe.Web/Fondslupe.Web.csproj`.
- [x] Betriebs-/Updatekonfiguration ohne maschinenlokale Werte — `src/Fondslupe.Web/Updating/UpdateConfiguration.cs`, `src/Fondslupe.Web/appsettings.json`, `src/Fondslupe.Web/Infrastructure/FondslupePaths.cs`.
- [x] SQLite-Migration 2 für `update_settings` und append-only `update_history` — `src/Fondslupe.Web/Infrastructure/DatabaseInitializer.cs` Migration `0002-update-orchestration`.
- [x] Integritätsgesicherter Backup-/Restore-Service — `src/Fondslupe.Web/Infrastructure/DatabaseBackupService.cs`; Restore nur in isoliertes Ziel, Quelle, Backup und bestehende Ziele werden nicht überschrieben; fehlendes oder hashloses Manifest wird seit der Endprüfungskorrektur abgelehnt.
- [x] Anwendungseigene Update-Orchestrierungsgrenze — `src/Fondslupe.Web/Updating/IUpdateOrchestration.cs` und `UpdateOrchestrationService.cs`; keine öffentliche HTTP-Update-Steuerung.
- [x] Maschinell lesbare Verträge und stabile Fehlercodes — `src/Fondslupe.Web/Updating/UpdateContracts.cs`; Codes wie `UPDATE_LOCK_ACTIVE`, `UPDATE_BACKUP_FAILED`, `UPDATE_ORCHESTRATION_EXCEPTION` sowie kontrollierte `UPSTREAM_*`-Übersetzungen.
- [x] Persistenter Update-Verlauf und wirksame nicht-geheime Einstellungen — `src/Fondslupe.Web/Updating/UpdateHistoryStore.cs`.
- [x] Serialisiertes prozessinternes und prozessübergreifendes Lock-Verhalten sowie kontrollierter Reset nachweislich veralteter Locks — `UpdateOrchestrationService.cs`, `src/Fondslupe.Web/Updating/CrossProcessUpdateOperationLock.cs`, `src/Fondslupe.Web/Updating/UpdateWorkspace.cs`; frische msTools-Installationslocks werden vor der Bibliotheksgrenze fail-closed berücksichtigt, Nachweise in `UpdateOrchestrationServiceTests`, `SelfUpdateScheduleTests` und `UpdateWorkspaceLockTests`.
- [x] Durchgehend gesperrter automatischer Update-Gesamtlauf — `IUpdateOrchestration.RunAutomaticAsync`, `UpdateOrchestrationService.RunAutomaticAsync` und Aufruf durch `SelfUpdateCoordinator`; Regressionstest `AutomaticRun_HoldsContinuousLockAcrossCheckDownloadBoundary`.
- [x] Rollbackfähige Selbst-Update-Installation ohne Bibliotheksfork — `RollbackAwareUpdateScriptGenerator.cs` plus eingebettete Vorlagen `Updating/Scripts/Update-Fondslupe.ps1` und `update-fondslupe.sh`; vollständiges Move-aside-Anwendungsbackup mit Same-Volume-/Same-Filesystem-Vorprüfung und kollisionsfreiem eindeutigem Sicherungsziel, Übernahme operatorseitiger `web.config`/`appsettings.Production.json`, SHA-256-geprüftes SQLite-Backup, Neustart, Health-/Versionsprobe, Wiederherstellung von Anwendungsdateien und Datenbank, `update.failed`-Marker sowie atomarem rollback-sicherem `update-installation-result.json` vor Lock-/Deskriptor-Reinigung. Bei aktiviertem Self-Update erzwingt `UpdateConfiguration.ValidateSelfUpdatePaths` zusätzlich Daten-, Backup- und Update-Arbeitsverzeichnisse außerhalb des Anwendungsverzeichnisses, damit Move-aside nicht die eigenen Betriebsdaten oder das laufende Update-Skript mitverschiebt.
- [x] Rollback-sichere Startup-/Betriebs-Reconciliation des Installationsendzustands — `src/Fondslupe.Web/Updating/UpdateInstallationAudit.cs`, `UpdateInstallationReconciler.cs`, `UpdateHistoryStore.RecordIfAuditEventAbsent` und Startup-Aufruf in `src/Fondslupe.Web/Program.cs`; deterministische Audit-IDs importieren Backup, finales Apply-Ergebnis und Rollback idempotent auch nach Wiederherstellung der Alt-Datenbank.
- [x] Kanonische GitHub-Release-Quelle des Fondslupe-Repos — `Program.cs` verwendet `UseGithubSource(UpdateConfiguration.ExpectedRepositoryOwner, UpdateConfiguration.ExpectedRepositoryName)`; fremde Owner/Repositories werden in `UpdateConfiguration.Load` abgelehnt.
- [x] Konfigurierbarer automatischer Self-Update-Impuls über denselben Orchestrierungskern — `SelfUpdateCoordinator.cs`, `SelfUpdateHostedService.cs`, `SelfUpdateScheduleEvaluator.cs`; msTools-eigene Hosted Services sind deaktiviert.
- [x] Plattformbewusste abstrakte Neustartplanung — `src/Fondslupe.Web/Updating/RestartPlan.cs`; keine Hostnamen, lokalen Pfade oder Zugangsdaten.
- [x] Lokale Fake-/Fixture-Vertrags- und Mutationstests — `tests/Fondslupe.Tests/Updating/LocalReleaseSourceContractTests.cs` und die übrigen Update-/Backup-Testdateien.
- [x] Installations-/Betriebsdokumentation, Anwenderhilfe, README und Release Notes — `docs/installation/installation.md`, `docs/help/grundgeruest.md`, `README.md`, `docs/RELEASE_NOTES.md`.

## Akzeptanzkriterien im Endstand

| AK | Stand | Nachweis |
|----|-------|----------|
| 2.1 | **erfüllt lokal** | `DatabasePersistenceStep2Tests.RepeatedInitialize_AfterProcessLikeRecreation_PreservesOperationalDataAndMigrationCount`; zusätzlich reale Anwendungsausführung mit zwei Starts: Migrationen 1/2 blieben einmalig, Sentinel und acht Update-Einstellungen blieben erhalten. |
| 2.2 | **erfüllt lokal** | `DatabaseBackupServiceTests` (7 Tests); Dokumentation in `docs/installation/installation.md` und `docs/help/grundgeruest.md`. |
| 2.3 | **erfüllt lokal** | `UpdateOrchestrationServiceTests.SeparatedOperations_CallLibraryBoundaryAndAuditTheirOwnStates`, `LibraryFailure_IsTranslatedToStableMachineReadableApplicationError`, `LibraryException_IsTranslatedInsteadOfEscaping`. |
| 2.4 | **erfüllt lokal** | `LocalReleaseSourceContractTests` für Hash/Größe/ZIP/Downloadabbruch/Manifest; `ParallelManualAndAutomaticRequests_UseSingleLockAndRejectSecondWithoutDoubleInstall`; zusätzlich `AutomaticRun_HoldsContinuousLockAcrossCheckDownloadBoundary` für die frühere Schrittlücke; `FreshDiskInstallationLock_RejectsCheckDownloadAndApplyBeforeLibraryBoundary` und `HeldApplicationCrossProcessOperationLock_RejectsOperationsAcrossProcessBoundary` für den detachierten bzw. prozessübergreifenden Zeitraum; `FreshLockReset_IsRejectedAndStaleLockReset_IsAuditedWithoutDoubleInstall`; `StaleLibraryLock_SurvivesStatusReadsUntilControlledAuditedReset_RealLibraryProbe` (reale msTools-Instanzen, nicht-vakuum per Mutationsprobe); `UpdateWorkspaceLockTests`. |
| 2.5 | **erfüllt lokal** | `SettingsAndHistory_SurviveProcessLikeStoreRecreation`, `AbortedOperationBeforeInstallation_LeavesExplainedHistoryRatherThanHalfInstalledState`, `SuccessfulDetachedInstallationMarker_ReconcilesFinalApplyWithoutDuplicatingPreservedBackup` und `RollbackDetachedInstallationMarker_ReconcilesCompleteAuditExactlyOnceAfterDatabaseRestore`. |
| 2.6 | **erfüllt im Schrittumfang; externer Rest offen** | Es wird kein realer Update-Erfolg behauptet. Lokale Nachweise nutzen Fakes/Fixtures; die externe Kette ist in `pending-verification.md` registriert. |
| 2.7 | **erfüllt lokal** | Repo-lokale `.nupkg`, `NuGet.config` ohne Zugangsdaten, erfolgreicher Restore/Build/Test sowie grüner PR-Security-/Build-Lauf für den ersten Implementierungsstand; Endstand lokal erneut gebaut und getestet. |
| 2.8 | **erfüllt lokal; realer Host extern** | `RestartPlannerTests` prüfen IIS-, systemd- und Unknown-Pläne ohne maschinenlokale Werte. Echte Host-Neustarts bleiben extern. |
| 2.9 | **erfüllt lokal** | Backup-/Manifest-/Restore-/Mutations- und Unverändertheitstests in `DatabaseBackupServiceTests`, inklusive Ablehnung manipulierter, fehlender und hashloser Manifeste. |
| 2.10 | **erfüllt lokal** | `UpdateConfigurationTests.ForeignReleaseSource_IsRejected`; reale Anwendungsausführung mit `foreign-owner` endete kontrolliert mit der kanonischen-Quelle-Fehlermeldung vor Workspace-Erzeugung. |
| 2.11 | **erfüllt lokal** | `LocalReleaseSourceContractTests` verwendet die produktive `update.json`-Vertragsform und injiziert Manifest-, Pflichtfeld-, Hash-, Größen-, ZIP- und Abbruchmutationen. |
| 2.12 | **erfüllt lokal** | `UpdateConfigurationTests` und `SelfUpdateScheduleTests` für Aktivierung, UTC-Zeitplan, Intervall und Kanal `prerelease`/`stable`. |
| 2.13 | **erfüllt lokal** | `ConfiguredDailyImpulse_ReachesSameOrchestrationCoreExactlyOncePerDay`, `ParallelManualAndAutomaticRequests_UseSingleLockAndRejectSecondWithoutDoubleInstall`, `AutomaticRun_HoldsContinuousLockAcrossCheckDownloadBoundary`, `FreshDiskInstallationLock_RejectsCheckDownloadAndApplyBeforeLibraryBoundary`, `HeldApplicationCrossProcessOperationLock_RejectsOperationsAcrossProcessBoundary` und `FreshCrossProcessInstallationLock_SuppressesAutomaticImpulseWithoutRetryAuditLoop`: Der automatische Gesamtlauf bleibt prozessintern durchgehend gesperrt; die noch unentschiedene detachierte Installation wird zusätzlich über den frischen msTools-Lock und den OS-gestützten Operationsmutex prozessübergreifend abgedeckt. |
| 2.14 | **erfüllt lokal; reale Host-Endwirkung extern offen** | `AutomaticRun_DownloadFailure_IsStableAuditedAndDoesNotInstall`, `AutomaticRun_InstallationFailure_IsStableAuditedAfterMandatoryBackup` und die `SelfUpdateScheduleTests` für Download-/Installationsfehler beweisen stabile Fehlerzustände ohne Sofort-Retry. `RollbackAwareUpdateScriptGeneratorTests` beweisen Generator, Fail-closed-Zielprüfung, IIS-Physical-Path-Auswahl, sichere Pfadbinding-Validierung und unter Linux/CI das Verhalten nach einem Health-Fehlschlag: altes vollständiges Anwendungsverzeichnis und SHA-256-geprüftes SQLite-Backup werden zurückgeschrieben, die alte Version erneut gestartet, `update.failed` und das rollback-sichere Ergebnis-Marker-Artefakt geschrieben und Lock/Deskriptor erst danach bereinigt. `RollbackDetachedInstallationMarker_ReconcilesCompleteAuditExactlyOnceAfterDatabaseRestore` beweist die vollständige nicht-duplizierte Auditierung nach Datenbank-Rollback. Echte IIS-/systemd-Neustarts und reale Updatezyklen bleiben registrierte externe Restnachweise. |

## Offene Aufgaben

Keine offenen Implementierungsaufgaben im planzugehörigen lokalen Scope.

## Hinweise

- Die externe Restliste ist nicht als Implementierungslücke zu lesen: AK 2.6 fordert ausdrücklich, den realen Nachweis nicht vorzuziehen.
- Während der Endprüfung wurde ein enger Integritätsrandfall zusätzlich geschlossen: Ein Restore akzeptiert jetzt kein Backup mehr, dessen Manifest fehlt oder keinen SHA-256-Wert enthält. Die zugehörigen Tests sind hinzugefügt und im aktuellen Lauf bestanden.
- Ehrliche Restgrenze des Rollbacks: Ein harter Betriebssystem-/Stromabbruch oder erzwungener Kill genau während des wenige Sekunden dauernden Dateiaustauschs kann das Installationsskript selbst nicht fortsetzen. In diesem Fall bleiben Move-aside-Sicherung, integritätsgesichertes Datenbankbackup, Update-Arbeitsbereich und Lock als kontrollierte Wiederherstellungsgrundlage erhalten; eine automatische Wiederherstellung nach diesem harten Abbruch wird nicht behauptet. Diese Grenze ist in `docs/installation/installation.md` ausdrücklich dokumentiert.
- Der IIS-Pfad berücksichtigt das ANCM-Hostingmodell: `app_offline.htm` wird bereits im staging-Verzeichnis mitbewegt, damit das neue Anwendungsverzeichnis nicht ohne Offline-Marker sichtbar wird; im In-Process-Modell wird nur der erzeugte dedizierte Backend-Prozess kontrolliert beendet, im Out-of-Process-Modell wird auf Backend-Beendigung gewartet. Ohne eindeutiges Service-/Executable-/IIS-Ziel wird fail-closed abgebrochen.
