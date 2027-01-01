# Test-Ergebnisse — Schritt 2

## Korrekturstand nach dritter (finaler) negativer unabhängiger Abnahme

Die dritte Abnahme (`acceptance-schritt-2.md`, Abweichung 1) wies nach, dass die fixierte msTools-Bibliothek
0.11.0-rc.8 veraltete Installationslocks bei **jedem** Orchestrierungseinstieg — ausdrücklich auch bei einer
reinen Statusabfrage — in ihrer internen Statusreconciliation still und unauditiert löscht, und dass die
Fondslupe-Statusschnittstelle die Bibliothek auch dann aufrief, wenn sie selbst denselben Lock gerade als
blockierend meldete. Dadurch verschwand der dokumentierte fail-closed-Zustand bereits durch reines Lesen des
Status; der kontrollierte Resetpfad fand anschließend nichts mehr vor.

Korrektur: Der Statuspfad ist jetzt von der Bibliotheksreconciliation entkoppelt. Solange ein Installationslock
oder eine nicht importierte Installationsergebnis-Evidenz existiert, betritt `GetStatusAsync` die Bibliothek
gar nicht erst, sondern beantwortet den Status aus der nachweislich nebeneffektfreien Bibliothekszustandsablage
(`AutoUpdateStatusService.EnsureLoadedAsync`/`GetSnapshot` — reine Zustandsdatei-Lesung ohne Reconciliation)
und der eigenen Lock-Evidenz der Paketablage. Der maschinell lesbare Code unterscheidet jetzt den frischen
Sperrzustand (`UPDATE_LOCK_ACTIVE`) vom veralteten, kontrolliert aufzulösenden Zustand (`UPDATE_LOCK_STALE`);
der physische Lock bleibt unangetastet, bis ausschließlich der auditierte Resetpfad ihn entfernt. Zusätzlich
wurde die statuslesende Nachschau nach abgeschlossenen Operationen (`SafeGetStatusAsync`) denselben Regeln
unterworfen, damit auch ein während eines langlaufenden Bibliotheksschritts über die Veraltungshorizont
gelangter frischer Lock nicht unauditiert gelöscht werden kann. Die Ablehnungspfade von Check/Download/Apply
und des automatischen Gesamtlaufs wurden erneut verifiziert: Sie lehnen vor der Bibliotheksgrenze ab und
betreten die Bibliothek bei vorhandenem Lock niemals; `ResetLockAsync` verwendet ausschließlich die
nebeneffektfreien Paketablagen-Leser und bleibt der einzige, auditierte Entfernungspfad veralteter Locks.

Endstand dieser dritten Korrektur: **88/88 .NET-Tests und 22/22 Node-Tests bestanden**. Der neue integrierte
Regressionstest verwendet die realen msTools-Instanzen hinter der realen Orchestrierungsgrenze und einen real
bibliothekserzeugten, über die Veraltungshorizont vorgespulten Lock. Er ist nachweislich nicht vakuum: Eine
gezielte Mutationsprobe, die den Statuspfad wieder in die Bibliothek treten ließ, wurde exakt an der
Lock-Existenz-Assertion rot.

## Korrekturstand nach zweiter negativer unabhängiger Abnahme

Die zweite Abnahme (`acceptance-schritt-2.2.md`) beanstandete zwei produktive Restpunkte:
Die Sperre endete bereits beim detachierten Installationsstart und schützte den noch unentschiedenen
Health-/Rollback-Zeitraum nicht prozessübergreifend; außerdem löschte der Datenbank-Rollback die zuvor
geschriebenen Backup-/Apply-Auditeinträge, ohne dass der echte Skriptendzustand wiederhergestellt wurde.
Dieser Bericht wurde deshalb erneut fortgeschrieben; die Zähler und Nachweise unten sind auf den neuen Endstand
aktualisiert. Endstand dieser zweiten Korrektur: **87/87 .NET-Tests und 22/22 Node-Tests bestanden**.
Die beiden Restpunkte sind durch neue nicht-vakuum Tests abgedeckt: ein betriebssystemgestützter
prozessübergreifender Operationsmutex plus fail-closed-Prüfung des frischen msTools-Installationslocks vor
jedem Check/Download/Apply und vor automatischen Impulsen, sowie ein vom Installationsskript atomar
geschriebener, rollback-sicherer Ergebnis-Marker mit idempotenter Reconciliation von Backup-, Apply- und
Rollback-Audit auch in einer restaurierten Alt-Datenbank. Der verhaltensbasierte Linux-Skripttest ist im lokalen
Windows-Lauf statisch abgesichert und wird in der Ubuntu-CI dynamisch ausgeführt; die Skriptvorlagen wurden
zusätzlich lokal syntaktisch geprüft.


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
| Der automatische Gesamtlauf hält die anwendungsseitige Sperre durchgehend über die Schrittgrenze Check→Download; ein manueller Download in dieser Lücke wird mit `UPDATE_LOCK_ACTIVE` abgelehnt | `UpdateOrchestrationServiceTests.AutomaticRun_HoldsContinuousLockAcrossCheckDownloadBoundary` | Bestanden |
| Automatischer Download-Fehlschlag ist stabil auditiert und erreicht keine Installation | `UpdateOrchestrationServiceTests.AutomaticRun_DownloadFailure_IsStableAuditedAndDoesNotInstall`; `SelfUpdateScheduleTests.FailedAutomaticDownload_IsAuditedAndNotRepeatedBeforeNextScheduledImpulse` | Bestanden |
| Automatischer Installations-Fehlschlag ist nach zwingendem Backup stabil auditiert und erzeugt keine Sofortwiederholung | `UpdateOrchestrationServiceTests.AutomaticRun_InstallationFailure_IsStableAuditedAfterMandatoryBackup`; `SelfUpdateScheduleTests.FailedAutomaticInstallation_IsAuditedAndNotRepeatedBeforeNextScheduledImpulse` | Bestanden |
| Der automatische Gesamtlauf hält zusätzlich einen OS-gestützten prozessübergreifenden Operationsmutex; ein von einem echten externen Probe-Prozess gehaltener Mutex wird mit `UPDATE_LOCK_ACTIVE` abgelehnt und nach Prozessende ist dieselbe Operation wieder zulässig | `UpdateOrchestrationServiceTests.HeldApplicationCrossProcessOperationLock_RejectsOperationsAcrossProcessBoundary` | Bestanden |
| Eine ungehaltene `fondslupe-update-operation.lock`-Datei ist nach Prozessverlust nur Diagnoseevidenz und kein hängender Mutex | `UpdateOrchestrationServiceTests.UnheldApplicationOperationLockFile_IsDiagnosticOnlyAndDoesNotBlockAfterProcessLoss` | Bestanden |
| Ein frischer msTools-Installationslock blockiert Check, Download und Apply bereits vor der Bibliotheksgrenze | `UpdateOrchestrationServiceTests.FreshDiskInstallationLock_RejectsCheckDownloadAndApplyBeforeLibraryBoundary` | Bestanden |
| Ein frischer installationsseitiger Lock unterdrückt auch den automatischen Impuls, ohne Retry-/Ablehnungsflut im Verlauf | `SelfUpdateScheduleTests.FreshCrossProcessInstallationLock_SuppressesAutomaticImpulseWithoutRetryAuditLoop` | Bestanden |
| Ein erfolgreicher detachiert beendeter Installationsmarker ergänzt das finale Apply-Audit idempotent, ohne das bereits erhaltene Backup-Audit zu duplizieren | `UpdateOrchestrationServiceTests.SuccessfulDetachedInstallationMarker_ReconcilesFinalApplyWithoutDuplicatingPreservedBackup` | Bestanden |
| Eine Operation, die exakt im noch unreconcilierten Markerfenster eintritt, wird konservativ abgelehnt; die nächste Operation startet erst nach vollständigem Import sauber | `UpdateOrchestrationServiceTests.OperationEnteringWhileResultMarkerPending_IsRejectedButReconcilesForNextOperation` | Bestanden |
| Ein malformed/unlesbarer Ergebnis-Marker ist fail-closed und blockiert, bis der Betreiber die unaufgelöste Evidenz entfernt | `UpdateOrchestrationServiceTests.MalformedResultMarker_FailsClosedUntilOperatorRemovesUnresolvedEvidence` | Bestanden |
| Nach einem realen Datenbank-Rollback rekonstruiert der Marker Backup-, Apply- und Rollback-Audit genau einmal, auch nach prozessähnlicher Neuerzeugung | `UpdateOrchestrationServiceTests.RollbackDetachedInstallationMarker_ReconcilesCompleteAuditExactlyOnceAfterDatabaseRestore` | Bestanden |
| Rollbackfähige Windows-/Linux-Skripterzeugung an der `IAutoUpdateScriptGenerator`-Naht, inklusive Same-Volume-/Same-Filesystem-Vorprüfung, kollisionsfreiem Move-aside-Vollbackup, Health-/Versionsprüfung, Datenbankrestore und Lock-/Marker-Reconciliation | `RollbackAwareUpdateScriptGeneratorTests.WindowsServiceScript_ContainsFullBackupHealthCheckRollbackAndLockReconciliation`, `WindowsIisScript_UsesOfflineFileAndDoesNotRequireApplicationPoolControl`, `LinuxSystemdScript_ContainsFullBackupHealthCheckRollbackAndLockReconciliation` | Bestanden |
| Fehlgeschlagener Linux-Installationslauf nach Dateiaustausch stellt vorherigen Anwendungsdateibestand und SQLite-Backup wieder her, schreibt `update.failed`, protokolliert die Stop/Start/Stop/Start-Rückkehrsequenz des Service-Doubles und räumt Lock/Deskriptor | `RollbackAwareUpdateScriptGeneratorTests.LinuxScriptExecution_HealthFailureAfterExchange_RestoresPreviousApplicationAndWritesFailureMarker` | Bestanden; zusätzlich manuell in Bash mit Fake-`systemctl` ausgeführt, verbindliche dynamische .NET-Ausführung in der Ubuntu-CI |
| Fehlende oder unsichere Installationsziele werden fail-closed abgelehnt | `RollbackAwareUpdateScriptGeneratorTests.LinuxScriptGeneration_WithoutSystemdServiceTarget_FailsClosed`, `WindowsScriptGeneration_WithoutServiceExecutableOrIisTarget_FailsClosed` | Bestanden |
| Unter IIS wird ein vorhandener vollqualifizierter physischer Site-Pfad als austauschendes Anwendungsverzeichnis verwendet | `RollbackAwareUpdateScriptGeneratorTests.WindowsIisScript_UsesQualifiedIisPhysicalPathAsApplicationRootWhenAvailable` | Bestanden |
| Aktiviertes Self-Update mit Daten-, Backup- oder Update-Arbeitsverzeichnis innerhalb des Anwendungsverzeichnisses wird startseitig fail-closed abgelehnt; deaktivierte Entwicklungsablage bleibt zulässig | `UpdateConfigurationTests.EnabledSelfUpdate_WithOperationalPathsInsideApplicationDirectory_IsRejectedBeforeUnsafeMoveAside`, `EnabledSelfUpdate_WithOperationalPathsOutsideApplicationDirectory_IsAccepted`, `DisabledSelfUpdate_WithDevelopmentInternalDataLayout_RemainsAllowed` | Bestanden |
| Update-Arbeitsbereich oder Datenbank-Backup innerhalb des austauschenden Anwendungsverzeichnisses wird zusätzlich an der Generatornaht fail-closed abgelehnt, bevor ein unsafe Self-Move startet | `RollbackAwareUpdateScriptGeneratorTests.ScriptGeneration_WithWorkspaceInsideApplicationDirectory_FailsBeforeUnsafeSelfMove`, `ScriptGeneration_WithDatabaseBackupInsideApplicationDirectory_FailsBeforeUnsafeSelfMove` | Bestanden |
| Frischer Lock wird nicht zurückgesetzt; veralteter Lock kontrolliert und auditiert zurückgesetzt | `UpdateOrchestrationServiceTests.FreshLockReset_IsRejectedAndStaleLockReset_IsAuditedWithoutDoubleInstall`; `UpdateWorkspaceLockTests` | Bestanden |
| Ein real bibliothekserzeugter, über die Veraltungshorizont vorgespulter msTools-Lock überlebt wiederholte Statuslesungen physisch unverändert; der Status meldet den veralteten Zustand ehrlich mit `UPDATE_LOCK_STALE`; Check bleibt mit `UPDATE_LOCK_ACTIVE` fail-closed vor der Bibliotheksgrenze; erst der kontrollierte Reset entfernt den Lock mit Auditzeile, danach betritt die Prüfung die reale Bibliothek wieder | `UpdateOrchestrationServiceTests.StaleLibraryLock_SurvivesStatusReadsUntilControlledAuditedReset_RealLibraryProbe` (reale msTools-Instanzen hinter der realen Orchestrierungsgrenze; Mutationsprobe nachweislich rot) | Bestanden |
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
| Vollständige .NET-Testsuite | `dotnet test Fondslupe.slnx --configuration Release --collect:"XPlat Code Coverage" --results-directory TestResults --logger:"console;verbosity=minimal"` | Exit 0; exakt `Fehler: 0, erfolgreich: 87, übersprungen: 0, gesamt: 87` |
| Coverage | Cobertura-Datei aus demselben Lauf, danach temporäre Testartefakte entfernt | `line-rate=0.8835` (1267/1434 Zeilen = 88,35 %) |
| Node-Release-Tooling | `node --test scripts/generate-update-manifest.test.mjs scripts/validate-release-metadata.test.mjs scripts/resolve-release-version.test.mjs` | Exit 0; `tests 22`, `pass 22`, `fail 0` |
| Formatprüfung | `dotnet format Fondslupe.slnx --verify-no-changes --verbosity minimal` nach Arbeitsbaum-Normalisierung auf LF | Exit 0, keine Formatfehler |
| Paketsicherheitsprüfung | `dotnet list Fondslupe.slnx package --vulnerable --include-transitive` | Keine anfälligen Pakete für `Fondslupe.Web` und `Fondslupe.Tests` gemeldet |
| Reale Persistenzabnahme | Direkter Start der Release-Build-Datei zweimal mit eigenem Datenverzeichnis; SQLite-Kontrolle mit Python `sqlite3`; HTTP-Abfrage mit `curl` | Bestanden wie oben beschrieben |
| Reale Fremdquellen-Fehlinjektion | Direkter Prozessstart mit `Fondslupe__Update__RepositoryOwner=foreign-owner` | Kontrollierter Startfehler mit kanonischer Quellenmeldung; kein Workspace |
| PR-Checks des ersten Implementierungsstands | `gh pr view 5 --json statusCheckRollup` beziehungsweise beobachteter `gh pr checks --watch --fail-fast`-Lauf für Commit `24997d6` | Alle sieben Kontexte erfolgreich: `pr-static-quality`, `pr-build-test`, `pr-security-scan`, `pr-package-build`, `pr-package-smoke-linux`, `pr-package-smoke-windows`, `pr-package-smoke` |
| Korrektur-Endstand vollständige .NET-Testsuite mit Coverage | `dotnet test Fondslupe.slnx --configuration Release --collect:"XPlat Code Coverage" --results-directory TestResults --logger:"console;verbosity=minimal"` | Exit 0; `Fehler: 0, erfolgreich: 87, übersprungen: 0, gesamt: 87`; `line-rate=0.8835`, `branch-rate=0.7397` |
| Korrektur-Endstand Format und Diff-Whitespace | `dotnet format Fondslupe.slnx --verify-no-changes -v:minimal`; `git diff --check` | Exit 0 ohne Befund |
| Dritter Korrektur-Endstand vollständige .NET-Testsuite mit Coverage | dotnet test Fondslupe.slnx --configuration Release mit XPlat-Code-Coverage | Exit 0; Fehler 0, erfolgreich 88, übersprungen 0, gesamt 88; line-rate 0,8737, branch-rate 0,727; temporäres TestResults-Verzeichnis danach entfernt |
| Anti-Vakuum-Mutationsprobe des neuen Regressionstests | Statuspfad gezielt wieder in den Bibliotheksorchestrierer treten lassen, gefilterter Testlauf, Mutation anschließend vollständig zurückgebaut | Test rot exakt an der Lock-Existenz-Assertion (Actual False für das physische Lock-Überleben); im unmutierten Endstand 88/88 grün |
| Dritter Korrektur-Endstand Format und Node-Tests | dotnet format Fondslupe.slnx --verify-no-changes; node --test der drei Release-Skripttestdateien | Format Exit 0; Node pass 22, fail 0 |
| Manuelle Rollback-Skriptprobe | temporäres Bash-/Datei-Probenensemble mit Fake-`systemctl`, Loopback-Health-Fehler und vollständig ersetztem Skript | Exit 1 des Update-Skripts wie erwartet; alte Anwendungsdatei/Konfiguration und alte Datenbank wiederhergestellt, `update.failed` sowie ein vollständiges `update-installation-result.json` mit `rollbackAttempted=true` und `rollbackSucceeded=true` geschrieben, Lock/Deskriptor erst danach entfernt |
| Skriptsyntax der rollbackfähigen Vorlagen | `bash -n src/Fondslupe.Web/Updating/Scripts/update-fondslupe.sh`; PowerShell-Parser für `Update-Fondslupe.ps1` | Beide syntaktisch gültig |
| NuGet-Sicherheitsscan im Korrekturstand | `dotnet list Fondslupe.slnx package --vulnerable --include-transitive` | Keine anfälligen Pakete gemeldet |

Hinweis zur Testhygiene: Ein zwischenzeitlicher lokaler Wiederholungslauf vor der Abnahme schlug einmalig nur deshalb, weil der vorherige Coverage-Lauf eine nicht versionierte `TestResults\coverage.cobertura.xml` mit lokalem Pfad erzeugt hatte und der absichtlich strenge Repository-Hygiene-Test dieses Arbeitsartefaktscannte. Nach Löschen des nicht versionierten `TestResults`-Verzeichnisses wurde der vollständige Endstand erneut ausgeführt und ist mit 87/87 grün. Das ist ein Harness-Artefakt der lokalen Windows-Entwicklungsumgebung, kein Produkt- oder Testdefekt.

## Zusammenfassung

- Gesamt: 110 automatisierte Tests (88 .NET + 22 Node)
- Bestanden: 110
- Fehlgeschlagen: 0
- Übersprungen: 0

## Testabdeckung

**Abdeckung:** 87,37 % Zeilenabdeckung laut Cobertura des vollständigen .NET-Laufs der dritten Korrektur (line-rate 0,8737, branch-rate 0,727). Die CI-Gate-Untergrenze von 50 % ist überschritten.

Dateien unter 80 % Zeilenabdeckung (aggregiert aus den Cobertura-Zeilen):

| Datei | Abdeckung |
|-------|-----------|
| `Components\Layout\MainLayout.razor` | 0,0 % (0/1) — unveränderte Schritt-1-UI-Hülle, nicht Schritt-2-Scope |
| `Components\Pages\Error.razor` | 0,0 % (0/6) — unveränderte Schritt-1-Fehlerseite, nicht Schritt-2-Scope |
| `Updating\SelfUpdateHostedService.cs` | 76,5 % (13/17) |
| `Updating\UpdateOrchestrationService.cs` | 76,3 % (580/760) — Zuwachs durch die neuen blockierten Statuspfade, die der integrierte Regressionstest gezielt ausübt |

## Fehlende Tests

Keine blockierenden fehlenden Tests für die planzugehörigen Schritt-2-Elemente. Die nicht neu veränderten UI-Hüllen aus Schritt 1 bleiben unverändert und sind nicht Gegenstand dieses Schritts. Für `UpdateOrchestrationService` sind die sicherheitsrelevanten Pfade (Backuppflicht, Lockablehnung, veralteter Lock, Fehlerübersetzung, persistente Historie, Abbrucherklärung) direkt getestet; Restlücken betreffen überwiegend nicht verzweigte Datenübergaben und seltene defensive Zweige.
