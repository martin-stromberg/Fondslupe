# Finalverifikation – Schritt-2-Finalkorrektur Statuslesung/veralteter msTools-Lock

Geprüfter Stand: Branch `task/issue-1-9f45b55730a14452b5d083a4ddf2465e-konzept-fondslupe-isin-zentrie-schritt-2-persistenz-update-orchestrierung`, Commit `814a93b2a28c8650b70ba3140679935bbc2e7c5d`. Fokus ausschließlich auf der autorisierten Finalkorrektur; keine Vollabnahme. Ich habe keine Produkt-, Test- oder Workflowdatei geändert, nichts committet und den Branch nicht gewechselt.

## 1. Logische Prüfung der Korrektur

**Ergebnis: bestanden.**

- `GetStatusAsync` fragt zuerst `UpdateInstallationReconciler.GetBlockingReasonAsync` ab und verzweigt bei jedem erkannten Lock-/Marker-Blockierzustand in `CreateBlockedStatusSnapshotAsync`, bevor `_updater.GetStatusAsync` erreicht werden kann (`src/Fondslupe.Web/Updating/UpdateOrchestrationService.cs:50-63`). Nur wenn zuvor weder Lock noch unreconcilierte Installationsergebnis-Evidenz erkannt wurde, wird der Bibliotheksorchestrierer betreten.
- `CreateBlockedStatusSnapshotAsync` betritt den Orchestrierer nicht. Es liest optionalen Bibliothekszustand ausschließlich über `AutoUpdateStatusService.EnsureLoadedAsync`/`GetSnapshot` und kombiniert ihn mit der physischen Lock-Evidenz des Paket-Speichers; frisch/veraltet wird als `UPDATE_LOCK_ACTIVE` beziehungsweise `UPDATE_LOCK_STALE` gemeldet (`UpdateOrchestrationService.cs:102-138`). Der physische Lock wird dort nicht geschrieben oder gelöscht.
- `SafeGetStatusAsync` prüft vor einem Bibliotheksaufruf ebenfalls zuerst die physische Lock-Evidenz und benutzt bei vorhandenem Lock denselben nebeneffektfreien Statusservice; nur ohne vorhandenen Lock wird `_updater.GetStatusAsync` aufgerufen (`UpdateOrchestrationService.cs:578-598`).
- `CheckAsync`, `DownloadAsync`, `ApplyAsync` und auch der automatische Lauf laufen über die Sperr-/Vorprüfungsstrecke; `CreateCrossProcessLockRejectionIfNeededAsync` wird vor `ExecuteOperationCoreAsync` und damit vor jeder Bibliotheksoperation ausgewertet (`UpdateOrchestrationService.cs:140-190`, `341-378`, `460-468`).
- `DeleteLockAsync` kommt im Produktcode genau einmal vor, im kontrollierten und auditierten `ResetLockAsync`-Pfad (`UpdateOrchestrationService.cs:223-320`, insbesondere `:298`). Dieser Pfad lehnt frische Locks ab und entfernt nur nachweislich veraltete Locks nach vorheriger Marker-Reconciliation.

Ich habe keinen deterministischen Pfad gefunden, über den eine reine Statuslesung bei bereits vorhandenem Lock- oder Markerzustand noch die Bibliotheks-Reconciliation erreicht. Die Bibliothek wird im Statuspfad nur nach vorherigem negativem Lock-/Markerbefund betreten; genau das war die autorisierte kleinräumige Korrektur der Abweichung aus `acceptance-schritt-2.md`.

## 2. Regressionstest selbst ausgeführt und auf Vakuum geprüft

**Ergebnis: bestanden; Test ist nicht vakuum.**

Selbst ausgeführt:

```text
dotnet test Fondslupe.slnx --configuration Release --filter "FullyQualifiedName~StaleLibraryLock_SurvivesStatusReadsUntilControlledAuditedReset_RealLibraryProbe" --no-restore
Bestanden! Fehler: 0, erfolgreich: 1, übersprungen: 0, gesamt: 1
```

Der Test instanziiert reale msTools-0.11.0-rc.8-Klassen (`FileSystemAutoUpdatePackageStore`, `FileSystemAutoUpdateStateStore`, `AutoUpdateStatusService`, `AutoUpdateOrchestrator`) hinter dem realen `UpdateOrchestrationService` und einer realen SQLite-Betriebsdatenbank (`tests/Fondslupe.Tests/Updating/UpdateOrchestrationServiceTests.cs:368-405`). Der Lock wird real erzeugt und über die Veraltungshorizont gealtert (`:405-411`).

Die Assertions würden bei unauditiertem Löschen rot: unmittelbar nach zwei Statuslesungen wird `File.Exists(packageStore.LockPath)` als wahr erwartet, beide Snapshots müssen `IsLocked` und `UPDATE_LOCK_STALE` melden (`:415-424`). Anschließend muss auch eine abgelehnte Prüfung den Lock erhalten (`:426-429`), erst `ResetLockAsync` darf ihn entfernen und eine `LockReset`-Auditzeile mit `lockCreatedAtUtc` erzeugen (`:431-437`). Die Nachprüfung nach dem Reset muss wieder in die reale Bibliothek laufen und darf kein Lock-Reject mehr sein (`:439-444`). Ein Wiederaufruf der Bibliothek im blockierten Statuspfad würde den realen Reconciler den Lock löschen lassen und damit mindestens die Lock-Existenz-Assertion brechen.

## 3. Vollständige lokale Suiten

**Ergebnis: bestanden; behauptete Zahlen stimmen.**

Selbst ausgeführt:

```text
dotnet test Fondslupe.slnx --configuration Release --no-restore
Bestanden! Fehler: 0, erfolgreich: 88, übersprungen: 0, gesamt: 88
```

```text
node --test scripts/generate-update-manifest.test.mjs scripts/validate-release-metadata.test.mjs scripts/resolve-release-version.test.mjs
tests 22 / pass 22 / fail 0 / skipped 0
```

Damit reproduzieren sich die behaupteten **88/88 .NET-Tests** und **22/22 Node-Tests** auf dem geprüften Head.

## 4. PR-Checks

**Ergebnis: bestanden.**

`gh pr checks 5 --repo martin-stromberg/Fondslupe` zeigt auf Head `814a93b2a28c8650b70ba3140679935bbc2e7c5d` alle sieben Checks erfolgreich:

- `pr-static-quality`: pass
- `pr-build-test`: pass
- `pr-security-scan`: pass
- `pr-package-build`: pass
- `pr-package-smoke-linux`: pass
- `pr-package-smoke-windows`: pass
- `pr-package-smoke`: pass

Zusätzlich geprüft: PR #5 ist Draft, `mergeStateStatus` ist `CLEAN`, lokaler `HEAD` und PR-Head sind identisch (`814a93b2a28c8650b70ba3140679935bbc2e7c5d`).

## 5. Dokumentations-Stichprobe `installation.md`

**Ergebnis: bestanden.**

`docs/installation/installation.md:171-191` beschreibt konsistent zum Code:

- Check/Download/Apply/automatischer Lauf lehnen bei frischem oder nicht kontrolliert aufgelöstem msTools-Lock vor der Bibliotheksgrenze mit `UPDATE_LOCK_ACTIVE` ab (`:171-176`).
- Nur der kontrollierte, auditierte Resetpfad darf einen nachweislich veralteten Lock entfernen (`:177-179`).
- Die Dokumentation benennt ausdrücklich den bibliotheksinternen Nebeneffekt von msTools 0.11.0-rc.8 und sagt, dass die Orchestrierungsgrenze die Bibliothek bei vorhandenem Installationslock oder nicht importierter Ergebnis-Evidenz nicht betritt (`:181-185`).
- Der blockierte Status wird aus nebeneffektfreier Zustandsablage plus eigener Lock-Evidenz beantwortet; `UPDATE_LOCK_ACTIVE` und `UPDATE_LOCK_STALE` werden unterschieden und der physische Lock bleibt bis zum auditierten Reset unangetastet (`:186-191`).

Das entspricht den geprüften Codepfaden und dem Regressionstest.

## Gesamturteil

**Korrektur bestätigt.**

Die in `acceptance-schritt-2.md` beschriebene produktionsrelevante Umgehung — eine veraltete msTools-Sperre wird bereits durch die erste Betreiber-Statuslesung still und unauditiert entfernt — ist im geprüften Commit geschlossen: Der blockierte Statuspfad erreicht den Bibliotheksorchestrierer nicht mehr, der physische Lock überlebt wiederholte Statuslesungen nachweislich, Check bleibt fail-closed, und einziger Entfernungspfad ist der kontrollierte auditierte Reset. Regressionstest, Vollsuites, PR-Checks und Dokumentationsstichprobe sind auf dem geprüften Head konsistent und erfolgreich.
