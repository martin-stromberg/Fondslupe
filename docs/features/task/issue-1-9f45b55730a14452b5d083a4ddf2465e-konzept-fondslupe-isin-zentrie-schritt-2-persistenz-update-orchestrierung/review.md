# Plan-Review — Schritt 2

## Korrekturstand nach negativer unabhängiger Abnahme

Die negative Abnahme vom Zwischenstand wies zwei produktionsrelevante Abweichungen nach: Die automatische
Update-Kette war nur pro Einzeloperation gesperrt, und der von msTools erzeugte Installationspfad besaß keinen
vollständigen Rückkehrpfad. Beide Punkte sind korrigiert. Die automatische Kette läuft jetzt als
`RunAutomaticAsync` unter einer durchgehenden anwendungsseitigen Sperre; ein deterministischer Regressionstest
weist die `UPDATE_LOCK_ACTIVE`-Ablehnung eines manuellen Downloads exakt in der früheren Schrittlücke nach.
Für die Installation ersetzt Fondslupe ausschließlich die von msTools öffentlich angebotene
`IAutoUpdateScriptGenerator`-Naht durch eine eigene rollbackfähige Skripterzeugung. Die Analyse der fixierten
msTools-Version 0.11.0-rc.8 bestätigte: Es gibt keine ausreichenden Hook-Optionen für ein eigenes
Skript-Template oder vollständiges Rollback, wohl aber eine echte DI-ersetzbare Generator-Schnittstelle.
Release-Prüfung, Download-/Integritätsvalidierung, Paketablage, Lock-/Status-Reconciliation und detachiertes
Prozess-/systemd-Startmodell verbleiben bei msTools; kein Bibliothekscode wurde kopiert oder gepatcht.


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
- [x] Serialisiertes Lock-Verhalten und kontrollierter Reset nachweislich veralteter Locks — `UpdateOrchestrationService.cs`, `src/Fondslupe.Web/Updating/UpdateWorkspace.cs`; Nachweise in `UpdateOrchestrationServiceTests` und `UpdateWorkspaceLockTests`.
- [x] Durchgehend gesperrter automatischer Update-Gesamtlauf — `IUpdateOrchestration.RunAutomaticAsync`, `UpdateOrchestrationService.RunAutomaticAsync` und Aufruf durch `SelfUpdateCoordinator`; Regressionstest `AutomaticRun_HoldsContinuousLockAcrossCheckDownloadBoundary`.
- [x] Rollbackfähige Selbst-Update-Installation ohne Bibliotheksfork — `RollbackAwareUpdateScriptGenerator.cs` plus eingebettete Vorlagen `Updating/Scripts/Update-Fondslupe.ps1` und `update-fondslupe.sh`; vollständiges Move-aside-Anwendungsbackup mit Same-Volume-/Same-Filesystem-Vorprüfung und kollisionsfreiem eindeutigem Sicherungsziel, Übernahme operatorseitiger `web.config`/`appsettings.Production.json`, SHA-256-geprüftes SQLite-Backup, Neustart, Health-/Versionsprobe, Wiederherstellung von Anwendungsdateien und Datenbank, `update.failed`-Marker sowie Lock-/Deskriptor-Reinigung. Bei aktiviertem Self-Update erzwingt `UpdateConfiguration.ValidateSelfUpdatePaths` zusätzlich Daten-, Backup- und Update-Arbeitsverzeichnisse außerhalb des Anwendungsverzeichnisses, damit Move-aside nicht die eigenen Betriebsdaten oder das laufende Update-Skript mitverschiebt.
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
| 2.4 | **erfüllt lokal** | `LocalReleaseSourceContractTests` für Hash/Größe/ZIP/Downloadabbruch/Manifest; `ParallelManualAndAutomaticRequests_UseSingleLockAndRejectSecondWithoutDoubleInstall`; zusätzlich `AutomaticRun_HoldsContinuousLockAcrossCheckDownloadBoundary` für die frühere Schrittlücke; `FreshLockReset_IsRejectedAndStaleLockReset_IsAuditedWithoutDoubleInstall`; `UpdateWorkspaceLockTests`. |
| 2.5 | **erfüllt lokal** | `SettingsAndHistory_SurviveProcessLikeStoreRecreation` und `AbortedOperationBeforeInstallation_LeavesExplainedHistoryRatherThanHalfInstalledState`. |
| 2.6 | **erfüllt im Schrittumfang; externer Rest offen** | Es wird kein realer Update-Erfolg behauptet. Lokale Nachweise nutzen Fakes/Fixtures; die externe Kette ist in `pending-verification.md` registriert. |
| 2.7 | **erfüllt lokal** | Repo-lokale `.nupkg`, `NuGet.config` ohne Zugangsdaten, erfolgreicher Restore/Build/Test sowie grüner PR-Security-/Build-Lauf für den ersten Implementierungsstand; Endstand lokal erneut gebaut und getestet. |
| 2.8 | **erfüllt lokal; realer Host extern** | `RestartPlannerTests` prüfen IIS-, systemd- und Unknown-Pläne ohne maschinenlokale Werte. Echte Host-Neustarts bleiben extern. |
| 2.9 | **erfüllt lokal** | Backup-/Manifest-/Restore-/Mutations- und Unverändertheitstests in `DatabaseBackupServiceTests`, inklusive Ablehnung manipulierter, fehlender und hashloser Manifeste. |
| 2.10 | **erfüllt lokal** | `UpdateConfigurationTests.ForeignReleaseSource_IsRejected`; reale Anwendungsausführung mit `foreign-owner` endete kontrolliert mit der kanonischen-Quelle-Fehlermeldung vor Workspace-Erzeugung. |
| 2.11 | **erfüllt lokal** | `LocalReleaseSourceContractTests` verwendet die produktive `update.json`-Vertragsform und injiziert Manifest-, Pflichtfeld-, Hash-, Größen-, ZIP- und Abbruchmutationen. |
| 2.12 | **erfüllt lokal** | `UpdateConfigurationTests` und `SelfUpdateScheduleTests` für Aktivierung, UTC-Zeitplan, Intervall und Kanal `prerelease`/`stable`. |
| 2.13 | **erfüllt lokal** | `ConfiguredDailyImpulse_ReachesSameOrchestrationCoreExactlyOncePerDay`, `ParallelManualAndAutomaticRequests_UseSingleLockAndRejectSecondWithoutDoubleInstall` und insbesondere `AutomaticRun_HoldsContinuousLockAcrossCheckDownloadBoundary`: Der automatische Gesamtlauf bleibt über Check-, Download- und Apply-Grenzen unter derselben anwendungsseitigen Sperre; manuelle Operationen in der Lücke werden mit `UPDATE_LOCK_ACTIVE` auditiert abgelehnt. |
| 2.14 | **erfüllt lokal; reale Host-Endwirkung extern offen** | `AutomaticRun_DownloadFailure_IsStableAuditedAndDoesNotInstall`, `AutomaticRun_InstallationFailure_IsStableAuditedAfterMandatoryBackup` und die beiden neuen `SelfUpdateScheduleTests` für Download-/Installationsfehler beweisen stabile Fehlerzustände ohne Sofort-Retry. `RollbackAwareUpdateScriptGeneratorTests` beweisen Generator, Fail-closed-Zielprüfung, IIS-Physical-Path-Auswahl, sichere Pfadbinding-Validierung und unter Linux/CI das Verhalten nach einem Health-Fehlschlag: altes vollständiges Anwendungsverzeichnis und SHA-256-geprüftes SQLite-Backup werden zurückgeschrieben, die alte Version erneut gestartet, `update.failed` geschrieben und Lock/Deskriptor bereinigt. Echte IIS-/systemd-Neustarts und reale Updatezyklen bleiben registrierte externe Restnachweise. |

## Offene Aufgaben

Keine offenen Implementierungsaufgaben im planzugehörigen lokalen Scope.

## Hinweise

- Die externe Restliste ist nicht als Implementierungslücke zu lesen: AK 2.6 fordert ausdrücklich, den realen Nachweis nicht vorzuziehen.
- Während der Endprüfung wurde ein enger Integritätsrandfall zusätzlich geschlossen: Ein Restore akzeptiert jetzt kein Backup mehr, dessen Manifest fehlt oder keinen SHA-256-Wert enthält. Die zugehörigen Tests sind hinzugefügt und im aktuellen Lauf bestanden.
- Ehrliche Restgrenze des Rollbacks: Ein harter Betriebssystem-/Stromabbruch oder erzwungener Kill genau während des wenige Sekunden dauernden Dateiaustauschs kann das Installationsskript selbst nicht fortsetzen. In diesem Fall bleiben Move-aside-Sicherung, integritätsgesichertes Datenbankbackup, Update-Arbeitsbereich und Lock als kontrollierte Wiederherstellungsgrundlage erhalten; eine automatische Wiederherstellung nach diesem harten Abbruch wird nicht behauptet. Diese Grenze ist in `docs/installation/installation.md` ausdrücklich dokumentiert.
- Der IIS-Pfad berücksichtigt das ANCM-Hostingmodell: `app_offline.htm` wird bereits im staging-Verzeichnis mitbewegt, damit das neue Anwendungsverzeichnis nicht ohne Offline-Marker sichtbar wird; im In-Process-Modell wird nur der erzeugte dedizierte Backend-Prozess kontrolliert beendet, im Out-of-Process-Modell wird auf Backend-Beendigung gewartet. Ohne eindeutiges Service-/Executable-/IIS-Ziel wird fail-closed abgebrochen.
