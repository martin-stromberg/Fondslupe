using System.Diagnostics;
using System.Text.Json;
using Fondslupe.Web.Infrastructure;
using Fondslupe.Web.Updating;
using msTools.Updater;

namespace Fondslupe.Tests.Updating;

public sealed class UpdateOrchestrationServiceTests : TempDirectoryTest
{
    private (UpdateOrchestrationService Service, FakeUpdater Updater, UpdateHistoryStore Store) CreateService(FakeUpdater? updater = null, string name = "orchestration", bool invalidBackupDirectory = false, IAutoUpdatePackageStore? packageStore = null, Func<UpdateOperationKind, CancellationToken, Task>? transitionHook = null)
    {
        var dataDirectory = Path.Combine(TempRoot, name, "data");
        var backupDirectory = Path.Combine(TempRoot, name, "backups");
        if (invalidBackupDirectory)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(backupDirectory)!);
            File.WriteAllText(backupDirectory, "blocking-file");
        }

        var database = TestDatabase.CreateInitializer(dataDirectory);
        database.Initialize();
        var configuration = TestDatabase.CreateConfiguration(dataDirectory, new Dictionary<string, string?> { ["Fondslupe:BackupDirectory"] = backupDirectory });
        var backupService = new DatabaseBackupService(database, configuration);
        var store = new UpdateHistoryStore(database);
        updater ??= new FakeUpdater();
        packageStore ??= CreatePackageStore(Path.Combine(TempRoot, name, "update-workspace"));
        return (new UpdateOrchestrationService(updater, store, backupService, packageStore, CreateStatusService(packageStore), transitionHook), updater, store);
    }

    [Fact]
    public async Task SeparatedOperations_CallLibraryBoundaryAndAuditTheirOwnStates()
    {
        var (service, updater, _) = CreateService();

        var check = await service.CheckAsync(UpdateTriggerKind.Manual);
        var download = await service.DownloadAsync(UpdateTriggerKind.Manual);
        var apply = await service.ApplyAsync(UpdateTriggerKind.Manual);

        Assert.Equal(1, updater.CheckCalls);
        Assert.Equal(1, updater.DownloadCalls);
        Assert.Equal(1, updater.InstallCalls);
        Assert.Equal(nameof(UpdateOperationKind.Check), check.Operation.ToString());
        Assert.Equal("UpdateAvailable", check.State);
        Assert.Equal("ReadyToInstall", download.State);
        Assert.Equal("Installing", apply.State);
        // Check, Download and the mandatory Backup are immediate database audit events. The Apply row is
        // deliberately deferred while msTools reports only InstallationStarted: the detached installer result
        // marker is the authoritative final Apply outcome and is reconciled after the process restart.
        Assert.Equal(3, service.GetHistory().Count);
        Assert.Equal(1, service.GetHistory().Count(h => h.Operation == UpdateOperationKind.Backup));
        Assert.DoesNotContain(service.GetHistory(), h => h.Operation == UpdateOperationKind.Apply);
        Assert.All(service.GetHistory().Where(h => h.Operation == UpdateOperationKind.Backup), h => Assert.Contains("sha256", h.DetailsJson));
    }

    [Fact]
    public async Task LibraryFailure_IsTranslatedToStableMachineReadableApplicationError()
    {
        var updater = new FakeUpdater
        {
            CheckResultFactory = () => new AutoUpdateResult(
                AutoUpdateOutcome.Failed,
                AutoUpdateState.Failed,
                AutoUpdateResultCode.Failed,
                "checksum mismatch",
                new AutoUpdateError(AutoUpdateErrorCode.HashMismatch, "checksum mismatch", null, null)),
        };
        var (service, _, _) = CreateService(updater, "failure");

        var result = await service.CheckAsync(UpdateTriggerKind.Manual);

        Assert.Equal("Failed", result.Outcome);
        Assert.Equal("UPSTREAM_HASHMISMATCH", result.ApplicationErrorCode);
        var entry = Assert.Single(service.GetHistory());
        Assert.Equal("UPSTREAM_HASHMISMATCH", entry.ApplicationErrorCode);
    }

    [Fact]
    public async Task LibraryException_IsTranslatedInsteadOfEscaping()
    {
        var updater = new FakeUpdater
        {
            CheckHandler = _ => throw new InvalidOperationException("synthetic source failure"),
        };
        var (service, _, _) = CreateService(updater, "exception");

        var result = await service.CheckAsync(UpdateTriggerKind.Manual);

        Assert.Equal("Failed", result.Outcome);
        Assert.Equal("UPDATE_ORCHESTRATION_EXCEPTION", result.ApplicationErrorCode);
        Assert.Contains("synthetic source failure", result.Message);
    }

    [Fact]
    public async Task ParallelManualAndAutomaticRequests_UseSingleLockAndRejectSecondWithoutDoubleInstall()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var updater = new FakeUpdater
        {
            InstallHandler = async _ =>
            {
                started.SetResult();
                await release.Task;
                return Success(AutoUpdateState.Success, AutoUpdateResultCode.Success);
            },
        };
        var (service, _, _) = CreateService(updater, "parallel");

        var first = service.ApplyAsync(UpdateTriggerKind.Manual);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var second = await service.CheckAsync(UpdateTriggerKind.Automatic);

        Assert.Equal("UPDATE_LOCK_ACTIVE", second.ApplicationErrorCode);
        Assert.Equal(0, updater.CheckCalls);
        release.SetResult();
        await first.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(1, updater.InstallCalls);
        var history = service.GetHistory();
        Assert.Equal(3, history.Count);
        Assert.Contains(history, h => h.Operation == UpdateOperationKind.Backup && h.Outcome == "Success");
        Assert.Contains(history, h => h.Trigger == UpdateTriggerKind.Automatic && h.ApplicationErrorCode == "UPDATE_LOCK_ACTIVE");
        Assert.Contains(history, h => h.Operation == UpdateOperationKind.Apply && h.Outcome == "Success");
    }

    [Fact]
    public async Task AutomaticRun_HoldsContinuousLockAcrossCheckDownloadBoundary()
    {
        UpdateOrchestrationService? service = null;
        var manualProbe = new TaskCompletionSource<UpdateOperationResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        Task ProbeAtStepBoundary(UpdateOperationKind nextOperation, CancellationToken cancellationToken)
        {
            if (nextOperation != UpdateOperationKind.Download)
            {
                return Task.CompletedTask;
            }

            return ProbeManualDownload();

            async Task ProbeManualDownload()
            {
                var probe = await service!.DownloadAsync(UpdateTriggerKind.Manual, cancellationToken);
                manualProbe.SetResult(probe);
            }
        }

        var created = CreateService(name: "continuous-run-lock", transitionHook: ProbeAtStepBoundary);
        service = created.Service;
        var updater = created.Updater;

        var automaticRun = service.RunAutomaticAsync();
        var manual = await manualProbe.Task.WaitAsync(TimeSpan.FromSeconds(5));

        // Anti-vacuum probe: any accepted manual operation is a red test. The required behavior is the explicit
        // UPDATE_LOCK_ACTIVE rejection while the automatic run is between its check and download steps.
        Assert.Equal("UPDATE_LOCK_ACTIVE", manual.ApplicationErrorCode);
        Assert.Equal("Skipped", manual.Outcome);
        Assert.Equal(UpdateTriggerKind.Manual, manual.Trigger);

        var final = await automaticRun.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal("Installing", final.State);
        Assert.Equal(1, updater.CheckCalls);
        Assert.Equal(1, updater.DownloadCalls);
        Assert.Equal(1, updater.InstallCalls);
        var history = service.GetHistory();
        Assert.Contains(history, h => h.Operation == UpdateOperationKind.Download
            && h.Trigger == UpdateTriggerKind.Manual
            && h.ApplicationErrorCode == "UPDATE_LOCK_ACTIVE");
        Assert.Contains(history, h => h.Operation == UpdateOperationKind.Download
            && h.Trigger == UpdateTriggerKind.Automatic
            && h.State == "ReadyToInstall");
    }

    [Fact]
    public async Task AutomaticRun_DownloadFailure_IsStableAuditedAndDoesNotInstall()
    {
        var updater = new FakeUpdater
        {
            DownloadResultFactory = () => new AutoUpdateResult(
                AutoUpdateOutcome.Failed,
                AutoUpdateState.Failed,
                AutoUpdateResultCode.Failed,
                "synthetic download interruption",
                new AutoUpdateError(AutoUpdateErrorCode.DownloadFailed, "synthetic download interruption", null, null)),
        };
        var (service, _, _) = CreateService(updater, "automatic-download-failure");

        var result = await service.RunAutomaticAsync();

        Assert.Equal("Failed", result.Outcome);
        Assert.Equal("UPSTREAM_DOWNLOADFAILED", result.ApplicationErrorCode);
        Assert.Equal(1, updater.CheckCalls);
        Assert.Equal(1, updater.DownloadCalls);
        Assert.Equal(0, updater.InstallCalls);
        var entry = service.GetHistory().Single(h => h.Operation == UpdateOperationKind.Download);
        Assert.Equal("UPSTREAM_DOWNLOADFAILED", entry.ApplicationErrorCode);
        Assert.Equal(UpdateTriggerKind.Automatic, entry.Trigger);
    }

    [Fact]
    public async Task AutomaticRun_InstallationFailure_IsStableAuditedAfterMandatoryBackup()
    {
        var updater = new FakeUpdater
        {
            InstallResultFactory = () => new AutoUpdateResult(
                AutoUpdateOutcome.Failed,
                AutoUpdateState.Failed,
                AutoUpdateResultCode.Failed,
                "synthetic installation script failure",
                new AutoUpdateError(AutoUpdateErrorCode.InstallationFailed, "synthetic installation script failure", null, null)),
        };
        var (service, _, _) = CreateService(updater, "automatic-installation-failure");

        var result = await service.RunAutomaticAsync();

        Assert.Equal("Failed", result.Outcome);
        Assert.Equal("UPSTREAM_INSTALLATIONFAILED", result.ApplicationErrorCode);
        Assert.Equal(1, updater.CheckCalls);
        Assert.Equal(1, updater.DownloadCalls);
        Assert.Equal(1, updater.InstallCalls);
        var history = service.GetHistory();
        Assert.Contains(history, h => h.Operation == UpdateOperationKind.Backup && h.Outcome == "Success");
        var entry = history.Single(h => h.Operation == UpdateOperationKind.Apply);
        Assert.Equal("UPSTREAM_INSTALLATIONFAILED", entry.ApplicationErrorCode);
        Assert.Equal(UpdateTriggerKind.Automatic, entry.Trigger);
    }

    [Fact]
    public async Task SettingsAndHistory_SurviveProcessLikeStoreRecreation()
    {
        var dataDirectory = Path.Combine(TempRoot, "restart", "data");
        var database = TestDatabase.CreateInitializer(dataDirectory);
        database.Initialize();
        var store = new UpdateHistoryStore(database);
        var settings = new UpdateSettingsSnapshot(true, 60, "02:30", "stable", false, "martin-stromberg", "Fondslupe", "update-work");
        store.SaveSettingsSnapshot(settings, DateTimeOffset.UtcNow);
        var updater = new FakeUpdater();
        var configuration = TestDatabase.CreateConfiguration(dataDirectory, new Dictionary<string, string?> { ["Fondslupe:BackupDirectory"] = Path.Combine(dataDirectory, "backups") });
        var restartPackageStore = CreatePackageStore(Path.Combine(dataDirectory, "update-workspace"));
        var service = new UpdateOrchestrationService(updater, store, new DatabaseBackupService(database, configuration), restartPackageStore, CreateStatusService(restartPackageStore));
        await service.ApplyAsync(UpdateTriggerKind.Automatic);

        var rollbackDescriptorPath = Path.Combine(dataDirectory, "update-workspace", RollbackAwareUpdateScriptGenerator.DatabaseRollbackFileName);
        Assert.True(File.Exists(rollbackDescriptorPath));
        var rollbackDescriptor = await File.ReadAllTextAsync(rollbackDescriptorPath);
        Assert.Contains("backupPath", rollbackDescriptor);
        Assert.Contains("databasePath", rollbackDescriptor);

        var recreatedDatabase = TestDatabase.CreateInitializer(dataDirectory);
        recreatedDatabase.Initialize();
        var recreatedStore = new UpdateHistoryStore(recreatedDatabase);

        var persistedSettings = recreatedStore.GetSettingsSnapshot();
        Assert.Equal("true", persistedSettings["selfUpdateEnabled"]);
        Assert.Equal("stable", persistedSettings["channel"]);
        var history = recreatedStore.GetHistory();
        var backupEntry = Assert.Single(history);
        Assert.Equal(UpdateOperationKind.Backup, backupEntry.Operation);
        Assert.Equal(UpdateTriggerKind.Automatic, backupEntry.Trigger);
        Assert.Contains("installationAttemptId", backupEntry.DetailsJson);
    }

    [Fact]
    public async Task AbortedOperationBeforeInstallation_LeavesExplainedHistoryRatherThanHalfInstalledState()
    {
        var updater = new FakeUpdater
        {
            InstallResultFactory = () => new AutoUpdateResult(
                AutoUpdateOutcome.Canceled,
                AutoUpdateState.ReadyToInstall,
                AutoUpdateResultCode.Canceled,
                "canceled before installation",
                null),
        };
        var (service, _, _) = CreateService(updater, "abort");

        var result = await service.ApplyAsync(UpdateTriggerKind.Manual);

        Assert.Equal("Canceled", result.Outcome);
        Assert.Equal("ReadyToInstall", result.State);
        var history = service.GetHistory();
        Assert.Equal(2, history.Count);
        var entry = history.Single(h => h.Operation == UpdateOperationKind.Apply);
        Assert.Equal("Canceled", entry.Outcome);
        Assert.DoesNotContain("Installing", entry.State);
        Assert.Contains(history, h => h.Operation == UpdateOperationKind.Backup && h.Outcome == "Success");
    }


    [Fact]
    public async Task BackupFailure_PreventsUpdateStartAndLeavesStableExplainedAudit()
    {
        var (service, updater, _) = CreateService(name: "backup-failure", invalidBackupDirectory: true);

        var result = await service.ApplyAsync(UpdateTriggerKind.Automatic);

        Assert.Equal("Failed", result.Outcome);
        Assert.Equal("UPDATE_BACKUP_FAILED", result.ApplicationErrorCode);
        Assert.Equal(0, updater.InstallCalls);
        var history = service.GetHistory();
        Assert.Equal(2, history.Count);
        Assert.Contains(history, h => h.Operation == UpdateOperationKind.Backup && h.ApplicationErrorCode == "UPDATE_BACKUP_FAILED");
        Assert.Contains(history, h => h.Operation == UpdateOperationKind.Apply && h.ApplicationErrorCode == "UPDATE_BACKUP_FAILED");
    }


    [Fact]
    public async Task FreshLockReset_IsRejectedAndStaleLockReset_IsAuditedWithoutDoubleInstall()
    {
        var workspace = Path.Combine(TempRoot, "reset-lock", "workspace");
        var time = new MutableTimeProvider(new DateTimeOffset(2026, 1, 5, 2, 30, 0, TimeSpan.Zero));
        var packageStore = CreatePackageStore(workspace, time);
        await packageStore.EnsureAsync(CancellationToken.None);
        Assert.True(await packageStore.TryCreateLockAsync(CancellationToken.None));
        var (service, updater, _) = CreateService(name: "reset-lock", packageStore: packageStore);

        var freshCheck = await service.CheckAsync(UpdateTriggerKind.Manual);
        var freshReset = await service.ResetLockAsync(UpdateTriggerKind.Manual);

        Assert.Equal("UPDATE_LOCK_ACTIVE", freshCheck.ApplicationErrorCode);
        Assert.Equal(0, updater.CheckCalls);
        Assert.Equal("UPDATE_LOCK_ACTIVE", freshReset.ApplicationErrorCode);
        Assert.True(File.Exists(packageStore.LockPath));

        time.Advance(TimeSpan.FromDays(30));
        var staleCheck = await service.CheckAsync(UpdateTriggerKind.Manual);
        var staleReset = await service.ResetLockAsync(UpdateTriggerKind.Manual);
        var checkAfterControlledReset = await service.CheckAsync(UpdateTriggerKind.Manual);

        Assert.Equal("UPDATE_LOCK_ACTIVE", staleCheck.ApplicationErrorCode);
        Assert.Equal("Success", staleReset.Outcome);
        Assert.False(File.Exists(packageStore.LockPath));
        Assert.Equal("UpdateAvailable", checkAfterControlledReset.State);
        Assert.Equal(1, updater.CheckCalls);
        Assert.Equal(0, updater.InstallCalls);
        var history = service.GetHistory();
        Assert.Equal(2, history.Count(h => h.Operation == UpdateOperationKind.ResetLock));
        Assert.Contains(history, h => h.State == "LockReset" && h.DetailsJson != null && h.DetailsJson.Contains("lockCreatedAtUtc"));
    }

    [Fact]
    public async Task FreshDiskInstallationLock_RejectsCheckDownloadAndApplyBeforeLibraryBoundary()
    {
        var workspace = Path.Combine(TempRoot, "fresh-disk-lock", "workspace");
        var packageStore = CreatePackageStore(workspace);
        await packageStore.EnsureAsync(CancellationToken.None);
        Assert.True(await packageStore.TryCreateLockAsync(CancellationToken.None));
        var (service, updater, _) = CreateService(name: "fresh-disk-lock", packageStore: packageStore);

        var check = await service.CheckAsync(UpdateTriggerKind.Manual);
        var download = await service.DownloadAsync(UpdateTriggerKind.Manual);
        var apply = await service.ApplyAsync(UpdateTriggerKind.Manual);
        var status = await service.GetStatusAsync();

        Assert.Equal("UPDATE_LOCK_ACTIVE", check.ApplicationErrorCode);
        Assert.Equal("UPDATE_LOCK_ACTIVE", download.ApplicationErrorCode);
        Assert.Equal("UPDATE_LOCK_ACTIVE", apply.ApplicationErrorCode);
        Assert.Equal(0, updater.CheckCalls);
        Assert.Equal(0, updater.DownloadCalls);
        Assert.Equal(0, updater.InstallCalls);
        Assert.True(status.IsLocked);
        Assert.Equal("UPDATE_LOCK_ACTIVE", status.LastErrorCode);
        Assert.DoesNotContain(service.GetHistory(), h => h.Operation == UpdateOperationKind.Backup);
        Assert.Equal(3, service.GetHistory().Count(h => h.ApplicationErrorCode == "UPDATE_LOCK_ACTIVE"));
    }

    [Fact]
    public async Task StaleLibraryLock_SurvivesStatusReadsUntilControlledAuditedReset_RealLibraryProbe()
    {
        // Integrated probe with the real msTools 0.11.0-rc.8 instances behind the real orchestration boundary,
        // mirroring the acceptance probe: the library's own unconditional status reconciliation would delete a
        // stale lock on every orchestrator entry. If the status path (or any rejection path) enters the library
        // while the lock exists, the File.Exists assertions below turn red — the test is not vacuum-proofable.
        const string name = "stale-lock-real-library-probe";
        var workspace = Path.Combine(TempRoot, name, "update-workspace");
        var time = new MutableTimeProvider(new DateTimeOffset(2026, 1, 5, 2, 30, 0, TimeSpan.Zero));
        var options = new AutoUpdateOptions { DownloadPath = workspace, HealthTimeoutSeconds = 600 };
        var packageStore = new FileSystemAutoUpdatePackageStore(new FixtureEnvironment(workspace), options, time);
        var stateStore = new FileSystemAutoUpdateStateStore(packageStore);
        var versionProvider = new FixtureInstalledVersionProvider();
        var statusService = new AutoUpdateStatusService(stateStore, versionProvider);
        var orchestrator = new AutoUpdateOrchestrator(
            options,
            new AutoUpdateEvents(),
            statusService,
            packageStore,
            new AutoUpdatePackageValidator(),
            versionProvider,
            new NeverUsedInstaller(),
            new NeverUsedHostTerminator(),
            time);
        var dataDirectory = Path.Combine(TempRoot, name, "data");
        var database = TestDatabase.CreateInitializer(dataDirectory);
        database.Initialize();
        var configuration = TestDatabase.CreateConfiguration(dataDirectory, new Dictionary<string, string?> { ["Fondslupe:BackupDirectory"] = Path.Combine(TempRoot, name, "backups") });
        var store = new UpdateHistoryStore(database);
        var service = new UpdateOrchestrationService(
            orchestrator,
            store,
            new DatabaseBackupService(database, configuration),
            packageStore,
            statusService);

        // The installation lock is created by the real library itself, then aged beyond the staleness horizon.
        await packageStore.EnsureAsync(CancellationToken.None);
        Assert.True(await packageStore.TryCreateLockAsync(CancellationToken.None));
        Assert.True(File.Exists(packageStore.LockPath));
        time.Advance(TimeSpan.FromHours(2));
        var lockCreatedAt = await packageStore.GetLockCreatedAtAsync(CancellationToken.None);
        Assert.True(lockCreatedAt.HasValue);
        Assert.True(packageStore.IsLockStale(lockCreatedAt.Value));

        var firstStatus = await service.GetStatusAsync();
        var secondStatus = await service.GetStatusAsync();

        // Anti-vacuum core: both reading status calls report the blocked stale state honestly, and the physical
        // lock survives them untouched. An unaudited library-side deletion turns every assertion here red.
        Assert.True(File.Exists(packageStore.LockPath));
        Assert.True(firstStatus.IsLocked);
        Assert.Equal("UPDATE_LOCK_STALE", firstStatus.LastErrorCode);
        Assert.Contains("stale", firstStatus.LastError, StringComparison.OrdinalIgnoreCase);
        Assert.True(secondStatus.IsLocked);
        Assert.Equal("UPDATE_LOCK_STALE", secondStatus.LastErrorCode);
        Assert.Equal(lockCreatedAt.Value, firstStatus.LockCreatedAtUtc);

        // Update operations remain fail-closed while the stale lock is unresolved — before the library boundary.
        var rejectedCheck = await service.CheckAsync(UpdateTriggerKind.Manual);
        Assert.Equal("UPDATE_LOCK_ACTIVE", rejectedCheck.ApplicationErrorCode);
        Assert.True(File.Exists(packageStore.LockPath));

        // Only the controlled audited reset path removes the stale lock.
        var reset = await service.ResetLockAsync(UpdateTriggerKind.Manual);
        Assert.Equal("Success", reset.Outcome);
        Assert.Equal("LockReset", reset.State);
        Assert.False(File.Exists(packageStore.LockPath));
        var resetEntry = Assert.Single(store.GetHistory(), h => h.Operation == UpdateOperationKind.ResetLock && h.State == "LockReset");
        Assert.Contains("lockCreatedAtUtc", resetEntry.DetailsJson);

        // After the audited reset the orchestration enters the library again instead of rejecting with the lock
        // code. Without a configured release source the real library check fails at the source boundary, which
        // proves the entry into the library rather than a lock rejection.
        var checkAfterReset = await service.CheckAsync(UpdateTriggerKind.Manual);
        Assert.NotEqual("UPDATE_LOCK_ACTIVE", checkAfterReset.ApplicationErrorCode);
        Assert.StartsWith("UPSTREAM_", checkAfterReset.ApplicationErrorCode);
    }

    [Fact]
    public async Task HeldApplicationCrossProcessOperationLock_RejectsOperationsAcrossProcessBoundary()
    {
        const string name = "held-cross-process-operation-lock";
        var workspace = Path.Combine(TempRoot, name, "update-workspace");
        var packageStore = CreatePackageStore(workspace);
        var (service, updater, _) = CreateService(name: name, packageStore: packageStore);
        var lockPath = CrossProcessUpdateOperationLock.GetPath(workspace);
        var externalLockProcess = await StartExternalLockProbeAsync(lockPath);
        try
        {
            var rejected = await service.CheckAsync(UpdateTriggerKind.Automatic);

            Assert.Equal("UPDATE_LOCK_ACTIVE", rejected.ApplicationErrorCode);
            Assert.Equal(0, updater.CheckCalls);
            Assert.True(File.Exists(lockPath));
        }
        finally
        {
            await StopExternalLockProbeAsync(externalLockProcess);
        }

        var acceptedAfterRelease = await service.CheckAsync(UpdateTriggerKind.Automatic);
        Assert.Equal("UpdateAvailable", acceptedAfterRelease.State);
        Assert.Equal(1, updater.CheckCalls);
    }

    [Fact]
    public async Task UnheldApplicationOperationLockFile_IsDiagnosticOnlyAndDoesNotBlockAfterProcessLoss()
    {
        const string name = "unheld-cross-process-operation-lock-file";
        var workspace = Path.Combine(TempRoot, name, "update-workspace");
        Directory.CreateDirectory(workspace);
        var packageStore = CreatePackageStore(workspace);
        var lockPath = CrossProcessUpdateOperationLock.GetPath(workspace);
        await File.WriteAllTextAsync(lockPath, JsonSerializer.Serialize(new
        {
            operation = "Check",
            trigger = "Manual",
            processId = int.MaxValue,
            processStartTimeUtcTicks = 0L,
            createdAtUtc = DateTimeOffset.UtcNow,
        }));
        var (service, updater, _) = CreateService(name: name, packageStore: packageStore);

        var accepted = await service.CheckAsync(UpdateTriggerKind.Manual);

        Assert.Equal("UpdateAvailable", accepted.State);
        Assert.Equal(1, updater.CheckCalls);
        Assert.True(File.Exists(lockPath));
    }

    [Fact]
    public async Task SuccessfulDetachedInstallationMarker_ReconcilesFinalApplyWithoutDuplicatingPreservedBackup()
    {
        const string name = "success-marker-reconciliation";
        var workspace = Path.Combine(TempRoot, name, "update-workspace");
        var packageStore = CreatePackageStore(workspace);
        var (service, _, store) = CreateService(name: name, packageStore: packageStore);

        var applyHandoff = await service.ApplyAsync(UpdateTriggerKind.Automatic);
        Assert.Equal("InstallationStarted", applyHandoff.LibraryResultCode);
        Assert.Single(store.GetHistory(), h => h.Operation == UpdateOperationKind.Backup);
        Assert.DoesNotContain(store.GetHistory(), h => h.Operation == UpdateOperationKind.Apply);

        var attemptId = await WriteInstallationResultMarkerFromDescriptorAsync(
            workspace,
            outcome: "Success",
            rollbackAttempted: false,
            rollbackSucceeded: false,
            failureMessage: null);
        var reconciler = new UpdateInstallationReconciler(packageStore, store);

        await reconciler.ReconcilePendingAsync();
        await reconciler.ReconcilePendingAsync();

        var history = store.GetHistory();
        Assert.Equal(2, history.Count);
        Assert.Single(history, h => h.Operation == UpdateOperationKind.Backup);
        var apply = Assert.Single(history, h => h.Operation == UpdateOperationKind.Apply);
        Assert.Equal("Success", apply.Outcome);
        Assert.Equal("InstallationCompleted", apply.State);
        Assert.Equal(UpdateTriggerKind.Automatic, apply.Trigger);
        Assert.Contains(UpdateInstallationAudit.ApplyEventId(attemptId), apply.DetailsJson);
        Assert.DoesNotContain(history, h => h.Operation == UpdateOperationKind.Rollback);
        Assert.False(File.Exists(UpdateInstallationAudit.GetResultMarkerPath(workspace)));
        Assert.True(File.Exists(UpdateInstallationAudit.GetReconciledMarkerPath(workspace, attemptId)));

        var restartedReconciler = new UpdateInstallationReconciler(packageStore, store);
        await restartedReconciler.ReconcilePendingAsync();
        Assert.Equal(2, store.GetHistory().Count);
    }

    [Fact]
    public async Task OperationEnteringWhileResultMarkerPending_IsRejectedButReconcilesForNextOperation()
    {
        const string name = "pending-marker-blocks-current-operation";
        var workspace = Path.Combine(TempRoot, name, "update-workspace");
        var packageStore = CreatePackageStore(workspace);
        var (service, updater, _) = CreateService(name: name, packageStore: packageStore);
        await service.ApplyAsync(UpdateTriggerKind.Automatic);
        await WriteInstallationResultMarkerFromDescriptorAsync(
            workspace,
            outcome: "Success",
            rollbackAttempted: false,
            rollbackSucceeded: false,
            failureMessage: null);

        var rejected = await service.CheckAsync(UpdateTriggerKind.Manual);
        var acceptedAfterReconciliation = await service.CheckAsync(UpdateTriggerKind.Manual);

        Assert.Equal("UPDATE_LOCK_ACTIVE", rejected.ApplicationErrorCode);
        Assert.Equal("UpdateAvailable", acceptedAfterReconciliation.State);
        Assert.Equal(1, updater.CheckCalls);
        Assert.Contains(service.GetHistory(), h => h.Operation == UpdateOperationKind.Apply && h.State == "InstallationCompleted");
        Assert.Contains(service.GetHistory(), h => h.Operation == UpdateOperationKind.Check
            && h.Trigger == UpdateTriggerKind.Manual
            && h.ApplicationErrorCode == "UPDATE_LOCK_ACTIVE");
    }

    [Fact]
    public async Task MalformedResultMarker_FailsClosedUntilOperatorRemovesUnresolvedEvidence()
    {
        const string name = "malformed-result-marker";
        var workspace = Path.Combine(TempRoot, name, "update-workspace");
        Directory.CreateDirectory(workspace);
        var packageStore = CreatePackageStore(workspace);
        var markerPath = UpdateInstallationAudit.GetResultMarkerPath(workspace);
        await File.WriteAllTextAsync(markerPath, "{not-json");
        var (service, updater, _) = CreateService(name: name, packageStore: packageStore);

        var rejected = await service.CheckAsync(UpdateTriggerKind.Manual);

        Assert.Equal("UPDATE_LOCK_ACTIVE", rejected.ApplicationErrorCode);
        Assert.Equal(0, updater.CheckCalls);
        File.Delete(markerPath);
        var acceptedAfterEvidenceRemoval = await service.CheckAsync(UpdateTriggerKind.Manual);
        Assert.Equal("UpdateAvailable", acceptedAfterEvidenceRemoval.State);
        Assert.Equal(1, updater.CheckCalls);
    }

    [Fact]
    public async Task RollbackDetachedInstallationMarker_ReconcilesCompleteAuditExactlyOnceAfterDatabaseRestore()
    {
        const string name = "rollback-marker-reconciliation";
        var dataDirectory = Path.Combine(TempRoot, name, "data");
        var workspace = Path.Combine(TempRoot, name, "update-workspace");
        var packageStore = CreatePackageStore(workspace);
        var (service, _, _) = CreateService(name: name, packageStore: packageStore);

        var applyHandoff = await service.ApplyAsync(UpdateTriggerKind.Automatic);
        Assert.Equal("InstallationStarted", applyHandoff.LibraryResultCode);
        var attemptId = await WriteInstallationResultMarkerFromDescriptorAsync(
            workspace,
            outcome: "Failed",
            rollbackAttempted: true,
            rollbackSucceeded: true,
            failureMessage: "synthetic health probe failure");

        // Reproduce the production rollback effect exactly at the database boundary: the installer restores the
        // SQLite image from before the Backup/Apply orchestration entries, physically removing those later rows.
        var descriptor = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(workspace, RollbackAwareUpdateScriptGenerator.DatabaseRollbackFileName)));
        var backupPath = descriptor.RootElement.GetProperty("backupPath").GetString()!;
        var databasePath = TestDatabase.CreateInitializer(dataDirectory).GetDatabasePath();
        File.Copy(backupPath, databasePath, overwrite: true);

        var restoredDatabase = TestDatabase.CreateInitializer(dataDirectory);
        restoredDatabase.Initialize();
        var restoredStore = new UpdateHistoryStore(restoredDatabase);
        Assert.Empty(restoredStore.GetHistory());
        var reconciler = new UpdateInstallationReconciler(packageStore, restoredStore);

        await reconciler.ReconcilePendingAsync();

        var history = restoredStore.GetHistory();
        Assert.Equal(3, history.Count);
        var backup = Assert.Single(history, h => h.Operation == UpdateOperationKind.Backup);
        var apply = Assert.Single(history, h => h.Operation == UpdateOperationKind.Apply);
        var rollback = Assert.Single(history, h => h.Operation == UpdateOperationKind.Rollback);
        Assert.Equal("Success", backup.Outcome);
        Assert.Equal("Failed", apply.Outcome);
        Assert.Equal("InstallationFailed", apply.State);
        Assert.Equal("UPDATE_INSTALLATION_FAILED", apply.ApplicationErrorCode);
        Assert.Contains("synthetic health probe failure", apply.Message);
        Assert.Equal("Success", rollback.Outcome);
        Assert.Equal("RollbackCompleted", rollback.State);
        Assert.Equal(UpdateTriggerKind.Automatic, apply.Trigger);
        Assert.Contains(UpdateInstallationAudit.BackupEventId(attemptId), backup.DetailsJson);
        Assert.Contains(UpdateInstallationAudit.ApplyEventId(attemptId), apply.DetailsJson);
        Assert.Contains(UpdateInstallationAudit.RollbackEventId(attemptId), rollback.DetailsJson);
        Assert.False(File.Exists(UpdateInstallationAudit.GetResultMarkerPath(workspace)));
        Assert.True(File.Exists(UpdateInstallationAudit.GetReconciledMarkerPath(workspace, attemptId)));

        // A process-like recreation must not book the consumed marker a second time.
        var restartedDatabase = TestDatabase.CreateInitializer(dataDirectory);
        restartedDatabase.Initialize();
        var restartedStore = new UpdateHistoryStore(restartedDatabase);
        await new UpdateInstallationReconciler(packageStore, restartedStore).ReconcilePendingAsync();
        Assert.Equal(3, restartedStore.GetHistory().Count);
        Assert.Single(restartedStore.GetHistory(), h => h.Operation == UpdateOperationKind.Backup);
        Assert.Single(restartedStore.GetHistory(), h => h.Operation == UpdateOperationKind.Apply);
        Assert.Single(restartedStore.GetHistory(), h => h.Operation == UpdateOperationKind.Rollback);
    }

    private static async Task<string> WriteInstallationResultMarkerFromDescriptorAsync(
        string workspace,
        string outcome,
        bool rollbackAttempted,
        bool rollbackSucceeded,
        string? failureMessage)
    {
        var descriptorPath = Path.Combine(workspace, RollbackAwareUpdateScriptGenerator.DatabaseRollbackFileName);
        using var descriptor = JsonDocument.Parse(await File.ReadAllTextAsync(descriptorPath));
        var audit = descriptor.RootElement.GetProperty("audit");
        var backup = audit.GetProperty("backup");
        var attemptId = audit.GetProperty("installationAttemptId").GetString()!;
        var now = DateTimeOffset.UtcNow;
        var payload = new
        {
            schemaVersion = 1,
            attemptId,
            trigger = audit.GetProperty("trigger").GetString()!,
            outcome,
            expectedVersion = "9.9.9-test",
            startedAtUtc = now.AddMinutes(-2).ToString("O"),
            completedAtUtc = now.ToString("O"),
            rollbackAttempted,
            rollbackSucceeded,
            failureMessage,
            applicationBackupDirectory = rollbackAttempted ? Path.Combine(workspace, "application-backup-test") : null,
            databaseBackup = new
            {
                path = backup.GetProperty("path").GetString()!,
                manifestPath = backup.GetProperty("manifestPath").GetString()!,
                sha256 = backup.GetProperty("sha256").GetString()!,
                sizeBytes = backup.GetProperty("sizeBytes").GetInt64(),
                appliedMigrations = backup.GetProperty("appliedMigrations").GetInt64(),
                createdAtUtc = backup.GetProperty("createdAtUtc").GetString()!,
            },
            databasePath = descriptor.RootElement.GetProperty("databasePath").GetString()!,
        };
        await File.WriteAllTextAsync(
            UpdateInstallationAudit.GetResultMarkerPath(workspace),
            JsonSerializer.Serialize(payload));
        return attemptId;
    }

    private static async Task<Process> StartExternalLockProbeAsync(string lockPath)
    {
        var probeDll = GetExternalLockProbePath();
        var startInfo = new ProcessStartInfo("dotnet", $"\"{probeDll}\" \"{lockPath}\"")
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        var process = Process.Start(startInfo) ?? throw new InvalidOperationException("The external update-lock probe could not be started.");
        var readyLine = process.StandardOutput.ReadLineAsync();
        var completed = await Task.WhenAny(readyLine, Task.Delay(TimeSpan.FromSeconds(10)));
        if (!ReferenceEquals(completed, readyLine) || await readyLine != "LOCKED")
        {
            var error = process.HasExited ? await process.StandardError.ReadToEndAsync() : "probe did not signal lock acquisition";
            process.Kill(entireProcessTree: true);
            process.Dispose();
            throw new InvalidOperationException("The external update-lock probe did not acquire its lock: " + error);
        }

        return process;
    }

    private static async Task StopExternalLockProbeAsync(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.StandardInput.Close();
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                try
                {
                    await process.WaitForExitAsync(timeout.Token);
                }
                catch (OperationCanceledException)
                {
                    process.Kill(entireProcessTree: true);
                    await process.WaitForExitAsync();
                }
            }
        }
        finally
        {
            process.Dispose();
        }
    }

    private static string GetExternalLockProbePath()
    {
        var testOutputDirectory = new DirectoryInfo(AppContext.BaseDirectory);
        var configuration = testOutputDirectory.Parent?.Name ?? "Debug";
        var targetFramework = testOutputDirectory.Name;
        var repositoryRoot = testOutputDirectory.Parent?.Parent?.Parent?.Parent?.Parent?.FullName
            ?? throw new InvalidOperationException("The repository root could not be derived from the test output path.");
        var probeDll = Path.Combine(
            repositoryRoot,
            "tests",
            "Fondslupe.UpdateLockProbe",
            "bin",
            configuration,
            targetFramework,
            "Fondslupe.UpdateLockProbe.dll");
        Assert.True(File.Exists(probeDll), $"External lock probe assembly missing at '{probeDll}'. Build the solution before running tests.");
        return probeDll;
    }

    private static FileSystemAutoUpdatePackageStore CreatePackageStore(string workspace, TimeProvider? timeProvider = null)
    {
        var options = new AutoUpdateOptions { DownloadPath = workspace };
        return new FileSystemAutoUpdatePackageStore(new FixtureEnvironment(workspace), options, timeProvider ?? TimeProvider.System);
    }

    private static AutoUpdateStatusService CreateStatusService(IAutoUpdatePackageStore packageStore)
        => new(new FileSystemAutoUpdateStateStore(packageStore), new FixtureInstalledVersionProvider());

    private sealed class FixtureInstalledVersionProvider : IInstalledVersionProvider
    {
        public Task<InstalledReleaseInfo> GetAsync(CancellationToken ct = default)
            => Task.FromResult(new InstalledReleaseInfo("1.0.0", null, null, null, null));
    }

    private sealed class NeverUsedInstaller : IAutoUpdateInstaller
    {
        // The probe never reaches installation: no release source is configured and the stale lock blocks all
        // operations before the library boundary. The inert double therefore only satisfies the real
        // orchestrator constructor; any accidental reach-through leaves a detectable trace file absent.
        public async Task<string> PrepareAsync(AutoUpdatePackageDescriptor package, string zipPath, CancellationToken ct = default)
        {
            await Task.CompletedTask;
            return zipPath + ".unreachable-script";
        }

        public void Start(string scriptPath)
        {
            // Deliberately inert: the probe asserts status/lock behavior only and never prepares a script.
        }
    }

    private sealed class NeverUsedHostTerminator : IAutoUpdateHostTerminator
    {
        public void StopApplication()
        {
        }
    }

    private sealed class FixtureEnvironment(string applicationDirectory) : IAutoUpdateEnvironment
    {
        public string ApplicationDirectory { get; } = applicationDirectory;
    }

    private sealed class MutableTimeProvider(DateTimeOffset initialUtcNow) : TimeProvider
    {
        private DateTimeOffset _utcNow = initialUtcNow;

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public void Advance(TimeSpan duration) => _utcNow = _utcNow.Add(duration);
    }

    private static AutoUpdateResult Success(AutoUpdateState state, AutoUpdateResultCode code)
        => new(AutoUpdateOutcome.Success, state, code, state.ToString(), null);

    private sealed class FakeUpdater : IAutoUpdateOrchestrator
    {
        public int CheckCalls { get; private set; }
        public int DownloadCalls { get; private set; }
        public int InstallCalls { get; private set; }
        public int RunCalls { get; private set; }
        public Func<CancellationToken, Task<AutoUpdateResult>>? CheckHandler { get; init; }
        public Func<CancellationToken, Task<AutoUpdateResult>>? InstallHandler { get; init; }
        public Func<AutoUpdateResult>? CheckResultFactory { get; init; }
        public Func<AutoUpdateResult>? DownloadResultFactory { get; init; }
        public Func<AutoUpdateResult>? InstallResultFactory { get; init; }

        public Task<AutoUpdateResult> RunUpdateAsync(CancellationToken ct)
        {
            RunCalls++;
            return Task.FromResult(Success(AutoUpdateState.Success, AutoUpdateResultCode.Success));
        }

        public Task<AutoUpdateResult> CheckForUpdateAsync(CancellationToken ct)
        {
            CheckCalls++;
            return CheckHandler?.Invoke(ct) ?? Task.FromResult(CheckResultFactory?.Invoke() ?? Success(AutoUpdateState.UpdateAvailable, AutoUpdateResultCode.UpdateAvailable));
        }

        public Task<AutoUpdateResult> DownloadAsync(CancellationToken ct)
        {
            DownloadCalls++;
            return Task.FromResult(DownloadResultFactory?.Invoke() ?? Success(AutoUpdateState.ReadyToInstall, AutoUpdateResultCode.ReadyToInstall));
        }

        public Task<AutoUpdateResult> InstallAsync(bool confirmDowntime, bool force, CancellationToken ct)
        {
            InstallCalls++;
            Assert.True(confirmDowntime);
            Assert.False(force);
            return InstallHandler?.Invoke(ct) ?? Task.FromResult(InstallResultFactory?.Invoke() ?? Success(AutoUpdateState.Installing, AutoUpdateResultCode.InstallationStarted));
        }

        public Task<AutoUpdateStatusSnapshot> GetStatusAsync(CancellationToken ct)
            => Task.FromResult(AutoUpdateStatusSnapshot.Idle("1.0.0"));

        public void Dispose()
        {
        }
    }
}
