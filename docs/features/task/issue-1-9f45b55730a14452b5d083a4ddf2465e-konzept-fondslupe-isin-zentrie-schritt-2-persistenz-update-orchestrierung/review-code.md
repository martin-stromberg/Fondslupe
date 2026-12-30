# Code-Review — Schritt 2

## unbewiesen

- Diese Prüfung wurde wegen fehlender technischer Unteragentenfähigkeit direkt im selben Entwicklungslauf erstellt; sie ist keine unabhängige Modell-Instanz. Der Endstand wurde dennoch anhand des Diffs, der Strukturregeln, automatisierter Konventionstests und manueller Kernlektüre geprüft.
- Die tatsächliche reale Wirkung von `msTools.Updater` gegen GitHub-Releases und echte Host-Neustarts ist in diesem Schritt bewusst nicht Gegenstand des Code-Reviews; sie bleibt externer Restnachweis.

## kaputt

Keine kaputten Endzustände im geprüften Code gefunden.

## unbekannt

Keine offenen codebezogenen Fragen.

## Ergebnis

**Status:** Keine Befunde

## Befunde

Keine blockierenden Befunde im Endstand.

## Während der Endprüfung behobener Randfall

Vor der finalen Freigabe wurde ein enger Integritätsrandfall gefunden und sofort geschlossen: `DatabaseBackupService.RestoreToIsolatedDatabaseAsync` akzeptierte ein Backup theoretisch auch dann, wenn das Integritätsmanifest fehlte oder keinen `databaseSha256`-Wert enthielt. Das hätte einen unvollständigen Export wieder einlesen können. Der Endstand lehnt fehlende und hashlose Manifeste kontrolliert ab; `DatabaseBackupServiceTests.RestoreToIsolatedDatabase_RejectsMissingIntegrityManifest` und `...RejectsManifestWithoutHash` belegen das Verhalten im grünen 60/60-Lauf.

## Geprüfte Qualitäts- und Sicherheitsaspekte

- **Fehlerbehandlung:** Orchestrierungsfehler werden in stabile maschinell lesbare Ergebnisse übersetzt (`UPDATE_LOCK_ACTIVE`, `UPDATE_BACKUP_FAILED`, `UPDATE_ORCHESTRATION_EXCEPTION`, kontrollierte `UPSTREAM_*`-Übersetzungen). Exceptions werden nicht still verschluckt; Abbruch-/Cancellation-Pfade bleiben unterscheidbar.
- **Parallelität/Locks:** Die anwendungseigene `SemaphoreSlim`-Sperre serialisiert alle manuellen und automatischen Operationen. Eine zweite Anforderung wird auditiert abgelehnt statt doppelt zu installieren. Frische msTools-Locks werden nicht implizit gelöscht; nur nachweislich veraltete Locks können über die Grenze kontrolliert zurückgesetzt werden.
- **Persistenz:** SQLite-Statements sind parameterisiert; Migrationen bleiben idempotent. `Pooling=False` verhindert die zuvor beobachteten Windows-Dateisperren der Test-/Backuppfade. Verlaufs- und Einstellungsdaten enthalten keine Secrets.
- **Backup-/Restore-Sicherheit:** Online-Backup plus SHA-256/Größen-/Migrationsmanifest; Restore ausschließlich in ein nicht existierendes, ausdrücklich isoliertes Ziel. Quelle, Backup und bestehende Ziele werden nicht überschrieben.
- **Update-Kapselung:** `msTools.Updater` wird nicht öffentlich exponiert. Es gibt weiterhin nur den unveränderten `/health`-Endpunkt; keine neue ungeschützte Update-HTTP-API. Die automatische Steuerung ruft denselben internen Orchestrierungskern, den spätere berechtigte Zugänge verwenden sollen.
- **Konfiguration:** Die GitHub-Release-Quelle ist kanonisch und validiert. Aktivierung, Kanal, UTC-Zeit/Intervall und Workspace sind installationslokal konfigurierbar; keine Hostnamen, Tokens oder maschinenlokalen Pfade im Repository.
- **Toter Code/Stil:** Keine TODO/FIXME/HACK-Marker, keine `NotImplementedException`-Stubs, keine synchronen `.Wait()`/`.Result`-Aufrufe und keine `async void`-Methoden im Produktivcode gefunden.
- **Struktur:** Produktcode liegt unter `src/Fondslupe.Web/`, Tests unter `tests/Fondslupe.Tests/`, Dokumentation unter den vorgesehenen `docs/`-Bereichen. Die Ablagen entsprechen `AGENTS.md`.

## Strukturprüfung

- Quellen: `AGENTS.md` vollständig gelesen; Diff `14dc933..24997d6` sowie die Endstand-Änderungen der Endprüfung geprüft.
- Abdeckung:
  - Produktcode in `src/Fondslupe.Web/Infrastructure/` und `src/Fondslupe.Web/Updating/`: Vorgabe `src/<Projektname>/` erfüllt.
  - Testcode in `tests/Fondslupe.Tests/Infrastructure/` und `tests/Fondslupe.Tests/Updating/`: Vorgabe `tests/<Projektname>.Tests/` erfüllt.
  - Betriebsdokumentation in `docs/installation/`, Hilfe in `docs/help/`, Release Notes in `docs/RELEASE_NOTES.md`, Lifecycle-Artefakte im Feature-Verzeichnis: Vorgaben erfüllt.
  - Repo-lokale NuGet-Quelle in `external/msTools.Updater/`: fachlich durch den verbindlichen Projektplan (Variante B, versionierte repo-lokale `.nupkg` ohne Zugangsdaten) gedeckt; in `AGENTS.md` fehlt bislang eine ausdrückliche Zeile für solche repo-lokalen Paketquellen.

## Nicht blockierende, auftragsfremde Hinweise

- `AGENTS.md` benennt noch keine ausdrückliche Strukturkonvention für versionierte repo-lokale NuGet-Paketquellen. Die aktuelle Ablage `external/msTools.Updater/` ist durch den Projektplan begründet und funktional korrekt; eine spätere Governance-Ergänzung könnte diesen Artefakttyp ausdrücklich aufnehmen. Dieser Hinweis ist kein Korrekturauftrag und ändert den Status nicht.
- `UpdateOrchestrationService.SafeGetStatusAsync` fängt Statuslesefehler nach einer bereits ausgeführten Bibliotheksoperation bewusst ab, damit ein Statuslesefehler das eigentliche Operationsergebnis nicht überschreibt. Das ist akzeptabel, aber bei künftigen UI-/Diagnose-Schritten sollte der Verlust dieser Zusatzdiagnose sichtbar gemacht werden.

## Geprüfte Dateien

- `NuGet.config`
- `external/msTools.Updater/msTools.Updater.0.11.0-rc.8.nupkg` (Paketmetadaten/Nuspec und XML-Dokumentation)
- `src/Fondslupe.Web/Fondslupe.Web.csproj`
- `src/Fondslupe.Web/Program.cs`
- `src/Fondslupe.Web/appsettings.json`
- `src/Fondslupe.Web/Infrastructure/DatabaseBackupService.cs`
- `src/Fondslupe.Web/Infrastructure/DatabaseInitializer.cs`
- `src/Fondslupe.Web/Infrastructure/FondslupePaths.cs`
- `src/Fondslupe.Web/Updating/IUpdateOrchestration.cs`
- `src/Fondslupe.Web/Updating/RestartPlan.cs`
- `src/Fondslupe.Web/Updating/SelfUpdateCoordinator.cs`
- `src/Fondslupe.Web/Updating/SelfUpdateHostedService.cs`
- `src/Fondslupe.Web/Updating/SelfUpdateScheduleEvaluator.cs`
- `src/Fondslupe.Web/Updating/UpdateConfiguration.cs`
- `src/Fondslupe.Web/Updating/UpdateContracts.cs`
- `src/Fondslupe.Web/Updating/UpdateHistoryStore.cs`
- `src/Fondslupe.Web/Updating/UpdateOrchestrationService.cs`
- `src/Fondslupe.Web/Updating/UpdateWorkspace.cs`
- `tests/Fondslupe.Tests/TestDatabase.cs`
- `tests/Fondslupe.Tests/Infrastructure/DatabaseBackupServiceTests.cs`
- `tests/Fondslupe.Tests/Infrastructure/DatabasePersistenceStep2Tests.cs`
- `tests/Fondslupe.Tests/Updating/LocalReleaseSourceContractTests.cs`
- `tests/Fondslupe.Tests/Updating/RestartPlannerTests.cs`
- `tests/Fondslupe.Tests/Updating/SelfUpdateScheduleTests.cs`
- `tests/Fondslupe.Tests/Updating/UpdateConfigurationTests.cs`
- `tests/Fondslupe.Tests/Updating/UpdateOrchestrationServiceTests.cs`
- `tests/Fondslupe.Tests/Updating/UpdateWorkspaceLockTests.cs`
- `tests/Fondslupe.Tests/Updating/UpdateWorkspaceTests.cs`
- `docs/installation/installation.md`
- `docs/help/grundgeruest.md`
- `README.md`
- `docs/RELEASE_NOTES.md`
- `docs/projects/task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie/pending-verification.md`
