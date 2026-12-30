# Code-Review — Schritt 2

## unbewiesen

- Diese Prüfung wurde direkt im selben Entwicklungslauf erstellt; sie ist keine unabhängige Modell-Instanz. Der Endstand wurde dennoch anhand der zweiten Abnahme, des Diffs, der Strukturregeln, automatisierter Konventionstests und manueller Kernlektüre geprüft.
- Die reale Wirkung gegen GitHub-Releases sowie echte IIS-/systemd-Hostneustarts bleibt bewusst externer Restnachweis und ist nicht Gegenstand dieses lokalen Code-Reviews.

## kaputt

Keine kaputten Endzustände im geprüften Code gefunden.

## unbekannt

Keine offenen codebezogenen Fragen.

## Ergebnis

**Status:** Keine Befunde

## Befunde

Keine blockierenden Befunde im Endstand.

## Zweiter Korrekturfokus

Die zweite Abnahme beanstandete die Locklücke nach dem detachierten Installationsstart und den Verlust der Backup-/Apply-Auditierung nach einem Datenbank-Rollback. Der Endstand schließt beide Punkte produktiv:

- `CrossProcessUpdateOperationLock` hält eine echte OS-Dateisperre in `fondslupe-update-operation.lock`; eine ungehaltene Restdatei ist nur Diagnose und kein Stale-Lock.
- Vor Check/Download/Apply und vor automatischen Impulsen wird der msTools-Installationszustand fail-closed geprüft. Frische Locks decken Austausch, Neustart, Health-Probe und Rollback auch im neuen Prozess ab.
- `AutoUpdate:HealthTimeoutSeconds` ist auf 600 Sekunden festgelegt, damit der begrenzte Health-/Backend-Wartezeitraum und der rollbacksichere Austausch nicht vorzeitig als veralteter Lock missdeutet werden.
- Das Installationsskript schreibt `update-installation-result.json` atomar, bevor Lock und Paketdeskriptor freigegeben werden. Der finale Apply-Endzustand wird nicht mehr verfrüht beim bloßen Skriptstart als endgültig auditiert.
- `UpdateInstallationReconciler` importiert diesen Marker beim Start und vor Updateeinstiegen idempotent. `UpdateHistoryStore.RecordIfAuditEventAbsent` nutzt deterministische Event-IDs über eine atomare SQLite-Einfügeprüfung, sodass Backup-, Apply- und Rollbackzeilen auch nach einer Datenbankrückkehr genau einmal rekonstruiert werden.
- Der prozessübergreifende Mutex ist nicht nur statisch behauptet: Der Regressionstest sperrt dieselbe Datei mit einem echten externen `Fondslupe.UpdateLockProbe`-Prozess und verlangt die Ablehnung im Anwendungsprozess.

## Geprüfte Qualitäts- und Sicherheitsaspekte

- **Fehlerbehandlung:** Orchestrierungsfehler werden in stabile maschinell lesbare Ergebnisse übersetzt (`UPDATE_LOCK_ACTIVE`, `UPDATE_BACKUP_FAILED`, `UPDATE_ORCHESTRATION_EXCEPTION`, kontrollierte `UPSTREAM_*`-Übersetzungen). malformed oder nicht importierbare Ergebnis-Marker bleiben blockierende Evidenz statt still verworfen zu werden.
- **Parallelität/Locks:** Prozessinterne Serialisierung, OS-gestützter prozessübergreifender Operationsmutex und msTools-Installationslock greifen ineinander. Frische msTools-Locks werden nicht implizit gelöscht; nur nachweislich veraltete Locks können über die kontrollierte Reset-Operation entfernt werden.
- **Persistenz:** SQLite-Statements sind parameterisiert; Migrationen bleiben idempotent. `Pooling=False` verhindert die zuvor beobachteten Windows-Dateisperren der Test-/Backuppfade. Verlaufs- und Einstellungsdaten enthalten keine Secrets.
- **Backup-/Restore-Sicherheit:** Online-Backup plus SHA-256/Größen-/Migrationsmanifest; Restore ausschließlich in ein nicht existierendes, ausdrücklich isoliertes Ziel. Quelle, Backup und bestehende Ziele werden nicht überschrieben. Der rollbackfähige Update-Sonderpfad ist dokumentiert und hashgeprüft.
- **Update-Kapselung:** `msTools.Updater` wird nicht öffentlich exponiert. Es gibt weiterhin nur den unveränderten `/health`-Endpunkt; keine neue ungeschützte Update-HTTP-API. Die automatische Steuerung ruft denselben internen Orchestrierungskern, den spätere berechtigte Zugänge verwenden sollen.
- **Konfiguration:** Die GitHub-Release-Quelle ist kanonisch und validiert. Aktivierung, Kanal, UTC-Zeit/Intervall und Workspace sind installationslokal konfigurierbar; keine Hostnamen, Tokens oder maschinenlokalen Pfade im Repository.
- **Toter Code/Stil:** Keine TODO/FIXME/HACK-Marker, keine `NotImplementedException`-Stubs und keine `async void`-Methoden im Produktivcode gefunden. Die einzige synchrone Startup-Reconciliation in `Program.cs` ist bewusst vor dem Hoststart platziert, damit keine Health-/Updatezustände vor dem Importvorgang akzeptiert werden.
- **Struktur:** Produktcode liegt unter `src/Fondslupe.Web/`, Tests und der kleine externe Lock-Probe unter `tests/`, Dokumentation unter den vorgesehenen `docs/`-Bereichen. Die Ablagen entsprechen `AGENTS.md`.

## Strukturprüfung

- Produktcode in `src/Fondslupe.Web/Infrastructure/` und `src/Fondslupe.Web/Updating/`: Vorgabe `src/<Projektname>/` erfüllt.
- Testcode in `tests/Fondslupe.Tests/` und Hilfsprobe in `tests/Fondslupe.UpdateLockProbe/`: Vorgabe für testseitige Artefakte erfüllt; die Probe enthält keine Produktlogik und dient nur dem echten Prozessgrenztest.
- Betriebsdokumentation in `docs/installation/`, Hilfe in `docs/help/`, Release Notes in `docs/RELEASE_NOTES.md`, Lifecycle-Artefakte im Feature-Verzeichnis: Vorgaben erfüllt.
- Repo-lokale NuGet-Quelle in `external/msTools.Updater/`: weiterhin durch den verbindlichen Projektplan gedeckt, ohne Zugangsdaten.

## Nicht blockierende, auftragsfremde Hinweise

- `AGENTS.md` benennt weiterhin keine ausdrückliche Strukturkonvention für versionierte repo-lokale NuGet-Paketquellen. Die aktuelle Ablage `external/msTools.Updater/` ist durch den Projektplan begründet und funktional korrekt.
- Der explizit generierte Windows-Executable-Modus wurde zusätzlich verbessert: Der vom Skript gestartete neue Backend-Prozess wird für einen Rollback nun per PID erfasst und kontrolliert beendet. Die verbindlichen Zielprofile bleiben dennoch IIS und Linux-Dienstbetrieb; reale Hostwirkungen bleiben externe Restnachweise.

## Geprüfte Dateien

- `NuGet.config`
- `external/msTools.Updater/msTools.Updater.0.11.0-rc.8.nupkg` (Paketmetadaten/Nuspec und XML-Dokumentation)
- `src/Fondslupe.Web/Fondslupe.Web.csproj`
- `src/Fondslupe.Web/Program.cs`
- `src/Fondslupe.Web/appsettings.json`
- `src/Fondslupe.Web/Infrastructure/DatabaseBackupService.cs`
- `src/Fondslupe.Web/Infrastructure/DatabaseInitializer.cs`
- `src/Fondslupe.Web/Infrastructure/FondslupePaths.cs`
- `src/Fondslupe.Web/Updating/CrossProcessUpdateOperationLock.cs`
- `src/Fondslupe.Web/Updating/IUpdateOrchestration.cs`
- `src/Fondslupe.Web/Updating/RestartPlan.cs`
- `src/Fondslupe.Web/Updating/RollbackAwareUpdateScriptGenerator.cs`
- `src/Fondslupe.Web/Updating/Scripts/Update-Fondslupe.ps1`
- `src/Fondslupe.Web/Updating/Scripts/update-fondslupe.sh`
- `src/Fondslupe.Web/Updating/SelfUpdateCoordinator.cs`
- `src/Fondslupe.Web/Updating/SelfUpdateHostedService.cs`
- `src/Fondslupe.Web/Updating/SelfUpdateScheduleEvaluator.cs`
- `src/Fondslupe.Web/Updating/UpdateConfiguration.cs`
- `src/Fondslupe.Web/Updating/UpdateContracts.cs`
- `src/Fondslupe.Web/Updating/UpdateHistoryStore.cs`
- `src/Fondslupe.Web/Updating/UpdateInstallationAudit.cs`
- `src/Fondslupe.Web/Updating/UpdateInstallationReconciler.cs`
- `src/Fondslupe.Web/Updating/UpdateOrchestrationService.cs`
- `src/Fondslupe.Web/Updating/UpdateWorkspace.cs`
- `tests/Fondslupe.Tests/TestDatabase.cs`
- `tests/Fondslupe.Tests/Infrastructure/DatabaseBackupServiceTests.cs`
- `tests/Fondslupe.Tests/Infrastructure/DatabasePersistenceStep2Tests.cs`
- `tests/Fondslupe.Tests/Updating/LocalReleaseSourceContractTests.cs`
- `tests/Fondslupe.Tests/Updating/RestartPlannerTests.cs`
- `tests/Fondslupe.Tests/Updating/RollbackAwareUpdateScriptGeneratorTests.cs`
- `tests/Fondslupe.Tests/Updating/SelfUpdateScheduleTests.cs`
- `tests/Fondslupe.Tests/Updating/UpdateConfigurationTests.cs`
- `tests/Fondslupe.Tests/Updating/UpdateOrchestrationServiceTests.cs`
- `tests/Fondslupe.Tests/Updating/UpdateWorkspaceLockTests.cs`
- `tests/Fondslupe.Tests/Updating/UpdateWorkspaceTests.cs`
- `tests/Fondslupe.UpdateLockProbe/Program.cs`
- `docs/installation/installation.md`
- `docs/help/grundgeruest.md`
- `README.md`
- `docs/RELEASE_NOTES.md`
- `docs/projects/task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie/pending-verification.md`
