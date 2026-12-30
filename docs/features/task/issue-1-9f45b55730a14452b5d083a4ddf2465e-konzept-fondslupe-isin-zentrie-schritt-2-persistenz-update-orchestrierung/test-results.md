# Test-Ergebnisse — Schritt 2

## unbewiesen

- Der reale GitHub-Update-Nachweis, echte IIS-/systemd-Neustarts, realer nächtlicher Self-Update-Betrieb und der externe Betriebs-Backupnachweis bleiben unbewiesen und sind in `docs/projects/task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie/pending-verification.md` registriert. Diese Punkte gehören nach AK 2.6 und Projektplan ausdrücklich nicht zum lokalen Schrittumfang.
- Dieser Bericht wurde direkt im Entwicklungslauf erstellt; die zentralen Zähler stammen jedoch aus selbst ausgeführten Befehlen im Endstand.

## kaputt

Keine kaputten Tests im Endstand.

## unbekannt

Keine unbekannten Testbedingungen im lokalen Scope.

## Ergebnis

**Status:** Keine Fehler

## Fehlgeschlagene Tests

Keine.

## E2E-Abdeckung

| Szenario | Test / Testklasse | Ergebnis |
|----------|-------------------|----------|
| Persistenz überlebt prozessähnlichen Neustart; Migrationen idempotent | `DatabasePersistenceStep2Tests` | Bestanden |
| Backup erzeugt lesbare SQLite-Kopie und Integritätsmanifest | `DatabaseBackupServiceTests.CreateBackup_ProducesReadableDatabaseAndIntegrityManifest` | Bestanden |
| Restore nur in isolierte Datenbank; Quelle/Backup unverändert | `DatabaseBackupServiceTests.RestoreToIsolatedDatabase_RestoresContentWithoutChangingSourceOrBackup` | Bestanden |
| Manipuliertes Backup, fehlendes Manifest und hashloses Manifest werden abgelehnt | `DatabaseBackupServiceTests.RestoreToIsolatedDatabase_RejectsManipulatedBackupHash`, `...RejectsMissingIntegrityManifest`, `...RejectsManifestWithoutHash` | Bestanden |
| Gültige produktive `update.json`-Fixture mit RID-Auswahl, Hash-, Größen- und ZIP-Prüfung | `LocalReleaseSourceContractTests.ValidFixture_SelectsRuntimeMatchingAssetAndDownloadPassesHashSizeAndZipValidation` | Bestanden |
| Manifest-, Pflichtfeld-, Hash-, Größen-, ZIP- und Downloadabbruch-Mutationen | `LocalReleaseSourceContractTests` Mutationsfälle | Bestanden |
| Getrennte Release-Prüfung, Download und Anwendung inklusive Audit | `UpdateOrchestrationServiceTests.SeparatedOperations_CallLibraryBoundaryAndAuditTheirOwnStates` | Bestanden |
| Bibliotheksfehler und Ausnahmen erhalten stabile maschinell lesbare Anwendungsfehler | `UpdateOrchestrationServiceTests.LibraryFailure_IsTranslatedToStableMachineReadableApplicationError`, `...LibraryException_IsTranslatedInsteadOfEscaping` | Bestanden |
| Manuelle und automatische parallele Auslöser teilen eine serialisierte Sperre ohne Doppelinstallation | `UpdateOrchestrationServiceTests.ParallelManualAndAutomaticRequests_UseSingleLockAndRejectSecondWithoutDoubleInstall` | Bestanden |
| Frischer Lock wird nicht zurückgesetzt; veralteter Lock kontrolliert und auditiert zurückgesetzt | `UpdateOrchestrationServiceTests.FreshLockReset_IsRejectedAndStaleLockReset_IsAuditedWithoutDoubleInstall`; `UpdateWorkspaceLockTests` | Bestanden |
| Einstellungen und Verlauf überstehen Store-/Prozessneuerzeugung | `UpdateOrchestrationServiceTests.SettingsAndHistory_SurviveProcessLikeStoreRecreation` | Bestanden |
| Abbruch vor Installation bleibt erklärt und nicht halb installiert | `UpdateOrchestrationServiceTests.AbortedOperationBeforeInstallation_LeavesExplainedHistoryRatherThanHalfInstalledState` | Bestanden |
| Backup-Fehlschlag verhindert Update-Start mit `UPDATE_BACKUP_FAILED` | `UpdateOrchestrationServiceTests.BackupFailure_PreventsUpdateStartAndLeavesStableExplainedAudit` | Bestanden |
| Deaktivierter Impuls, täglicher Impuls genau einmal, Intervallbetrieb, Fehler kein Sofort-Retry | `SelfUpdateScheduleTests` | Bestanden |
| Kanonische Release-Quelle, fremde Quelle abgelehnt, Channel/Zeit/Intervall validiert | `UpdateConfigurationTests` plus reale Prozessausführung mit `foreign-owner` | Bestanden |
| Plattformbewusste abstrakte IIS-/systemd-Neustartpläne | `RestartPlannerTests` | Bestanden |

## Reale End-to-End-Abnahme

| Szenario | Durchgeführt über | Ergebnis |
|----------|-------------------|----------|
| Reale Anwendungsausführung: frische SQLite-Datenbank, Migrationen, `/health` | Direkt gestartete Release-Build-Datei `Fondslupe.Web.exe` mit eigenem temporärem Datenverzeichnis und Port 5198 | Bestanden |
| Reale Anwendungsausführung: zweiter Start mit demselben Datenverzeichnis | Prozess beendet, Sentinel in `operational_meta` geschrieben, gleiche Release-Build-Datei erneut gestartet, `/health` erneut gelesen, SQLite direkt kontrolliert | Bestanden |
| Reale Konfigurationsfehlerbehandlung: fremde Release-Quelle | `Fondslupe__Update__RepositoryOwner=foreign-owner` beim direkten Prozessstart | Bestanden: nicht-null Exit, kontrollierte Fehlermeldung zur kanonischen Quelle, kein Update-Workspace angelegt |
| Reale GitHub-Release-Aktualisierung | Nach AK 2.6 ausdrücklich nicht Teil dieses Schrittes; externer Restnachweis registriert | Nicht als Schritt-Abnahme bewertet |
| Reale IIS-/systemd-Neustartverifikation | Host liegt in dieser Umgebung nicht in beiden Zielmodellen vor; externer Restnachweis registriert | Nicht als Schritt-Abnahme bewertet |

### Beobachtungen der realen Ausführung

- Erster Start: `/health` lieferte HTTP 200 mit `status: ok`, `database: ok`; die Prozesslogs zeigten die angewendeten Migrationen `0001-operational-baseline` und `0002-update-orchestration` sowie ausschließlich Loopback-Listener auf `127.0.0.1:5198` und `[::1]:5198`.
- Nach dem kontrollierten Prozessende enthielt `schema_migrations` genau die IDs 1 und 2. Ein Sentinel wurde direkt in `operational_meta` geschrieben.
- Zweiter Start: `/health` erneut HTTP 200. Es wurden keine Migrationen erneut angewendet; die Migrationstabelle blieb unverändert bei zwei Einträgen, der Sentinel blieb `persisted`, `update_settings` enthielt acht wirksame nicht-geheime Konfigurationsschlüssel, `update_history` war ohne automatischen Lauf erwartungsgemäß leer.
- Nach dem zweiten kontrollierten Prozessende war Port 5198 nicht mehr listenend.
- Der Fremdquellenlauf endete mit der kontrollierten Meldung `Invalid update release source: Fondslupe updates must be checked exclusively against GitHub Releases of the canonical Fondslupe repository.` und erzeugte kein Update-Arbeitsverzeichnis.

## Sichtprüfung der Abnahme-Screenshots

**Status:** Nicht erforderlich

Begründung: Der Schritt enthält keine neue oder geänderte UI-Interaktion und daher keine UI-Abnahme-Screenshots.

## Ausführungsnachweise

| Behauptung / Nachweis | Selbst ausgeführter Befehl oder geprüftes Artefakt | Ergebnis / Beleg |
|------------------------|----------------------------------------------------|------------------|
| Vollständige .NET-Testsuite | `dotnet test Fondslupe.slnx --configuration Release --collect:"XPlat Code Coverage" --results-directory TestResults --logger:"console;verbosity=minimal"` | Exit 0; exakt `Fehler: 0, erfolgreich: 60, übersprungen: 0, gesamt: 60` |
| Coverage | Cobertura-Datei aus demselben Lauf, danach temporäre Testartefakte entfernt | `line-rate=0.8615` (672/780 Zeilen = 86,15 %) |
| Node-Release-Tooling | `node --test scripts/generate-update-manifest.test.mjs scripts/validate-release-metadata.test.mjs scripts/resolve-release-version.test.mjs` | Exit 0; `tests 22`, `pass 22`, `fail 0` |
| Formatprüfung | `dotnet format Fondslupe.slnx --verify-no-changes --verbosity minimal` nach Arbeitsbaum-Normalisierung auf LF | Exit 0, keine Formatfehler |
| Paketsicherheitsprüfung | `dotnet list Fondslupe.slnx package --vulnerable --include-transitive` | Keine anfälligen Pakete für `Fondslupe.Web` und `Fondslupe.Tests` gemeldet |
| Reale Persistenzabnahme | Direkter Start der Release-Build-Datei zweimal mit eigenem Datenverzeichnis; SQLite-Kontrolle mit Python `sqlite3`; HTTP-Abfrage mit `curl` | Bestanden wie oben beschrieben |
| Reale Fremdquellen-Fehlinjektion | Direkter Prozessstart mit `Fondslupe__Update__RepositoryOwner=foreign-owner` | Kontrollierter Startfehler mit kanonischer Quellenmeldung; kein Workspace |
| PR-Checks des ersten Implementierungsstands | `gh pr view 5 --json statusCheckRollup` beziehungsweise beobachteter `gh pr checks --watch --fail-fast`-Lauf für Commit `24997d6` | Alle sieben Kontexte erfolgreich: `pr-static-quality`, `pr-build-test`, `pr-security-scan`, `pr-package-build`, `pr-package-smoke-linux`, `pr-package-smoke-windows`, `pr-package-smoke` |

Hinweis zur Testhygiene: Ein zwischenzeitlicher lokaler Wiederholungslauf schlug einmalig nur deshalb, weil der vorherige Coverage-Lauf eine nicht versionierte `TestResults\coverage.cobertura.xml` mit lokalem Pfad erzeugt hatte und der absichtlich strenge Repository-Hygiene-Test dieses Arbeitsartefaktscannte. Nach Löschen des nicht versionierten `TestResults`-Verzeichnisses wurde der vollständige Endstand erneut ausgeführt und ist mit 60/60 grün. Das ist ein Harness-Artefakt der lokalen Windows-Entwicklungsumgebung, kein Produkt- oder Testdefekt.

## Zusammenfassung

- Gesamt: 82 automatisierte Tests (60 .NET + 22 Node)
- Bestanden: 82
- Fehlgeschlagen: 0
- Übersprungen: 0

## Testabdeckung

**Abdeckung:** 86,15 % Zeilenabdeckung (672/780) laut Cobertura des vollständigen .NET-Laufs. Die CI-Gate-Untergrenze von 50 % ist überschritten.

Dateien unter 80 % Zeilenabdeckung (aggregiert aus den Cobertura-Zeilen):

| Datei | Abdeckung |
|-------|-----------|
| `Components\Layout\MainLayout.razor` | 0,0 % (0/1) — unveränderte Schritt-1-UI-Hülle, nicht Schritt-2-Scope |
| `Components\Pages\Error.razor` | 0,0 % (0/6) — unveränderte Schritt-1-Fehlerseite, nicht Schritt-2-Scope |
| `Updating\SelfUpdateHostedService.cs` | 76,5 % (13/17) |
| `Updating\UpdateContracts.cs` | 64,3 % (27/42) — überwiegend Datenverträge/Enumerationen |
| `Updating\UpdateOrchestrationService.cs` | 70,9 % (146/206) |

## Fehlende Tests

Keine blockierenden fehlenden Tests für die planzugehörigen Schritt-2-Elemente. Die nicht neu veränderten UI-Hüllen aus Schritt 1 bleiben unverändert und sind nicht Gegenstand dieses Schritts. Für `UpdateOrchestrationService` sind die sicherheitsrelevanten Pfade (Backuppflicht, Lockablehnung, veralteter Lock, Fehlerübersetzung, persistente Historie, Abbrucherklärung) direkt getestet; Restlücken betreffen überwiegend nicht verzweigte Datenübergaben und seltene defensive Zweige.
