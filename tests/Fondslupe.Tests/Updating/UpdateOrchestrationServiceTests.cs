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
        return (new UpdateOrchestrationService(updater, store, backupService, packageStore, transitionHook), updater, store);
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
        Assert.Equal(4, service.GetHistory().Count);
        Assert.Equal(1, service.GetHistory().Count(h => h.Operation == UpdateOperationKind.Backup));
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
        var service = new UpdateOrchestrationService(updater, store, new DatabaseBackupService(database, configuration), CreatePackageStore(Path.Combine(dataDirectory, "update-workspace")));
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
        Assert.Equal(2, history.Count);
        Assert.Equal(UpdateOperationKind.Apply, history[0].Operation);
        Assert.Equal(UpdateTriggerKind.Automatic, history[0].Trigger);
        Assert.Equal(UpdateOperationKind.Backup, history[1].Operation);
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

        var freshReset = await service.ResetLockAsync(UpdateTriggerKind.Manual);

        Assert.Equal("UPDATE_LOCK_ACTIVE", freshReset.ApplicationErrorCode);
        Assert.True(File.Exists(packageStore.LockPath));

        time.Advance(TimeSpan.FromDays(30));
        var staleReset = await service.ResetLockAsync(UpdateTriggerKind.Manual);

        Assert.Equal("Success", staleReset.Outcome);
        Assert.False(File.Exists(packageStore.LockPath));
        Assert.Equal(0, updater.InstallCalls);
        var history = service.GetHistory();
        Assert.Equal(2, history.Count(h => h.Operation == UpdateOperationKind.ResetLock));
        Assert.Contains(history, h => h.State == "LockReset" && h.DetailsJson != null && h.DetailsJson.Contains("lockCreatedAtUtc"));
    }

    private static FileSystemAutoUpdatePackageStore CreatePackageStore(string workspace, TimeProvider? timeProvider = null)
    {
        var options = new AutoUpdateOptions { DownloadPath = workspace };
        return new FileSystemAutoUpdatePackageStore(new FixtureEnvironment(workspace), options, timeProvider ?? TimeProvider.System);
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
