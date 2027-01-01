using Fondslupe.Web.Updating;
using msTools.Updater;

namespace Fondslupe.Tests.Updating;

public sealed class SelfUpdateScheduleTests : TempDirectoryTest
{
    private static UpdateSettingsSnapshot Settings(bool enabled, string scheduledTime = "02:30", int interval = 360)
        => new(enabled, interval, scheduledTime, "prerelease", true, "martin-stromberg", "Fondslupe", "update-work");

    private (SelfUpdateCoordinator Coordinator, RecordingOrchestration Orchestration, UpdateHistoryStore Store) CreateCoordinator(UpdateSettingsSnapshot settings, bool fail = false, UpdateOperationKind? failureOperation = null, UpdateInstallationReconciler? installationReconciler = null)
    {
        var dataDirectory = Path.Combine(TempRoot, "schedule-" + Guid.NewGuid().ToString("N"), "data");
        var database = TestDatabase.CreateInitializer(dataDirectory);
        database.Initialize();
        var store = new UpdateHistoryStore(database);
        var orchestration = new RecordingOrchestration(store, fail, failureOperation);
        return (new SelfUpdateCoordinator(orchestration, store, settings, installationReconciler), orchestration, store);
    }

    [Fact]
    public async Task DisabledSelfUpdate_EmitsNoAutomaticImpulse()
    {
        var (coordinator, orchestration, _) = CreateCoordinator(Settings(enabled: false));

        var due = await coordinator.EvaluateAndRunAsync(new DateTimeOffset(2026, 1, 5, 3, 0, 0, TimeSpan.Zero));

        Assert.False(due);
        Assert.Equal(0, orchestration.CheckCalls);
    }

    [Fact]
    public async Task FreshCrossProcessInstallationLock_SuppressesAutomaticImpulseWithoutRetryAuditLoop()
    {
        var settings = Settings(enabled: true);
        var (_, orchestration, store) = CreateCoordinator(settings);
        var workspace = Path.Combine(TempRoot, "blocked-schedule-workspace");
        var packageStore = new FileSystemAutoUpdatePackageStore(
            new FixtureEnvironment(TempRoot),
            new AutoUpdateOptions { DownloadPath = workspace },
            TimeProvider.System);
        await packageStore.EnsureAsync(CancellationToken.None);
        Assert.True(await packageStore.TryCreateLockAsync(CancellationToken.None));
        var coordinator = new SelfUpdateCoordinator(
            orchestration,
            store,
            settings,
            new UpdateInstallationReconciler(packageStore, store));
        var dueTime = new DateTimeOffset(2026, 1, 5, 2, 30, 0, TimeSpan.Zero);

        Assert.False(await coordinator.EvaluateAndRunAsync(dueTime));
        Assert.False(await coordinator.EvaluateAndRunAsync(dueTime.AddMinutes(30)));

        Assert.Equal(0, orchestration.CheckCalls);
        Assert.Equal(0, orchestration.DownloadCalls);
        Assert.Equal(0, orchestration.ApplyCalls);
        Assert.Empty(store.GetHistory());
    }

    [Fact]
    public async Task ConfiguredDailyImpulse_ReachesSameOrchestrationCoreExactlyOncePerDay()
    {
        var (coordinator, orchestration, store) = CreateCoordinator(Settings(enabled: true));
        var dueTime = new DateTimeOffset(2026, 1, 5, 2, 30, 0, TimeSpan.Zero);

        Assert.True(await coordinator.EvaluateAndRunAsync(dueTime));
        Assert.False(await coordinator.EvaluateAndRunAsync(dueTime.AddMinutes(20)));
        Assert.True(await coordinator.EvaluateAndRunAsync(dueTime.AddDays(1)));

        Assert.Equal(2, orchestration.CheckCalls);
        Assert.Equal(2, orchestration.DownloadCalls);
        Assert.Equal(2, orchestration.ApplyCalls);
        var history = store.GetHistory();
        Assert.Equal(6, history.Count);
        Assert.All(history, entry => Assert.Equal(UpdateTriggerKind.Automatic, entry.Trigger));
        Assert.Equal(2, history.Count(entry => entry.Operation == UpdateOperationKind.Check));
        Assert.Equal(2, history.Count(entry => entry.Operation == UpdateOperationKind.Download));
        Assert.Equal(2, history.Count(entry => entry.Operation == UpdateOperationKind.Apply));
    }

    [Fact]
    public async Task IntervalModeWithoutDailyTime_UsesConfiguredInterval()
    {
        var (coordinator, orchestration, _) = CreateCoordinator(Settings(enabled: true, scheduledTime: string.Empty, interval: 60));
        var start = new DateTimeOffset(2026, 1, 5, 8, 0, 0, TimeSpan.Zero);

        Assert.True(await coordinator.EvaluateAndRunAsync(start));
        Assert.False(await coordinator.EvaluateAndRunAsync(start.AddMinutes(59)));
        Assert.True(await coordinator.EvaluateAndRunAsync(start.AddMinutes(60)));

        Assert.Equal(2, orchestration.CheckCalls);
        Assert.Equal(2, orchestration.ApplyCalls);
    }

    [Fact]
    public async Task FailedAutomaticRun_IsAuditedAndNotRepeatedBeforeNextScheduledImpulse()
    {
        var (coordinator, orchestration, store) = CreateCoordinator(Settings(enabled: true), fail: true);
        var dueTime = new DateTimeOffset(2026, 1, 5, 2, 30, 0, TimeSpan.Zero);

        Assert.True(await coordinator.EvaluateAndRunAsync(dueTime));
        Assert.False(await coordinator.EvaluateAndRunAsync(dueTime.AddMinutes(1)));

        Assert.Equal(1, orchestration.CheckCalls);
        Assert.Equal(0, orchestration.DownloadCalls);
        Assert.Equal(0, orchestration.ApplyCalls);
        var entry = Assert.Single(store.GetHistory());
        Assert.Equal(UpdateOperationKind.Check, entry.Operation);
        Assert.Equal("Failed", entry.Outcome);
        Assert.Equal("UPSTREAM_TEST_FAILURE", entry.ApplicationErrorCode);
    }

    [Fact]
    public async Task FailedAutomaticDownload_IsAuditedAndNotRepeatedBeforeNextScheduledImpulse()
    {
        var (coordinator, orchestration, store) = CreateCoordinator(Settings(enabled: true), failureOperation: UpdateOperationKind.Download);
        var dueTime = new DateTimeOffset(2026, 1, 5, 2, 30, 0, TimeSpan.Zero);

        Assert.True(await coordinator.EvaluateAndRunAsync(dueTime));
        Assert.False(await coordinator.EvaluateAndRunAsync(dueTime.AddMinutes(1)));

        Assert.Equal(1, orchestration.CheckCalls);
        Assert.Equal(1, orchestration.DownloadCalls);
        Assert.Equal(0, orchestration.ApplyCalls);
        var entry = Assert.Single(store.GetHistory(), e => e.Operation == UpdateOperationKind.Download);
        Assert.Equal("Failed", entry.Outcome);
        Assert.Equal("UPSTREAM_TEST_FAILURE", entry.ApplicationErrorCode);
    }

    [Fact]
    public async Task FailedAutomaticInstallation_IsAuditedAndNotRepeatedBeforeNextScheduledImpulse()
    {
        var (coordinator, orchestration, store) = CreateCoordinator(Settings(enabled: true), failureOperation: UpdateOperationKind.Apply);
        var dueTime = new DateTimeOffset(2026, 1, 5, 2, 30, 0, TimeSpan.Zero);

        Assert.True(await coordinator.EvaluateAndRunAsync(dueTime));
        Assert.False(await coordinator.EvaluateAndRunAsync(dueTime.AddMinutes(1)));

        Assert.Equal(1, orchestration.CheckCalls);
        Assert.Equal(1, orchestration.DownloadCalls);
        Assert.Equal(1, orchestration.ApplyCalls);
        var entry = Assert.Single(store.GetHistory(), e => e.Operation == UpdateOperationKind.Apply);
        Assert.Equal("Failed", entry.Outcome);
        Assert.Equal("UPSTREAM_TEST_FAILURE", entry.ApplicationErrorCode);
    }

    [Fact]
    public void Evaluator_BeforeDailyTime_DoesNotFireEarly()
    {
        var before = new DateTimeOffset(2026, 1, 5, 2, 29, 59, TimeSpan.Zero);

        Assert.False(SelfUpdateScheduleEvaluator.IsDue(before, null, Settings(enabled: true)));
    }

    private sealed class FixtureEnvironment(string applicationDirectory) : IAutoUpdateEnvironment
    {
        public string ApplicationDirectory { get; } = applicationDirectory;
    }

    private sealed class RecordingOrchestration : IUpdateOrchestration
    {
        private readonly UpdateHistoryStore _store;
        private readonly UpdateOperationKind? _failureOperation;

        public RecordingOrchestration(UpdateHistoryStore store, bool fail, UpdateOperationKind? failureOperation = null)
        {
            _store = store;
            _failureOperation = failureOperation ?? (fail ? UpdateOperationKind.Check : null);
        }

        public int CheckCalls { get; private set; }
        public int DownloadCalls { get; private set; }
        public int ApplyCalls { get; private set; }

        public Task<UpdateOperationResult> CheckAsync(UpdateTriggerKind trigger, CancellationToken cancellationToken = default)
        {
            CheckCalls++;
            return Task.FromResult(Record(UpdateOperationKind.Check, trigger, _failureOperation == UpdateOperationKind.Check ? "Failed" : "UpdateAvailable"));
        }

        public Task<UpdateOperationResult> DownloadAsync(UpdateTriggerKind trigger, CancellationToken cancellationToken = default)
        {
            DownloadCalls++;
            return Task.FromResult(Record(UpdateOperationKind.Download, trigger, _failureOperation == UpdateOperationKind.Download ? "Failed" : "ReadyToInstall"));
        }

        public Task<UpdateOperationResult> ApplyAsync(UpdateTriggerKind trigger, CancellationToken cancellationToken = default)
        {
            ApplyCalls++;
            return Task.FromResult(Record(UpdateOperationKind.Apply, trigger, _failureOperation == UpdateOperationKind.Apply ? "Failed" : "Success"));
        }

        public Task<UpdateOperationResult> RunManualAsync(CancellationToken cancellationToken = default)
            => RunContinuousAsync(UpdateTriggerKind.Manual, cancellationToken);

        public Task<UpdateOperationResult> RunAutomaticAsync(CancellationToken cancellationToken = default)
            => RunContinuousAsync(UpdateTriggerKind.Automatic, cancellationToken);

        private async Task<UpdateOperationResult> RunContinuousAsync(UpdateTriggerKind trigger, CancellationToken cancellationToken)
        {
            var check = await CheckAsync(trigger, cancellationToken);
            if (check.State != "UpdateAvailable")
            {
                return check;
            }

            var download = await DownloadAsync(trigger, cancellationToken);
            if (download.State != "ReadyToInstall")
            {
                return download;
            }

            return await ApplyAsync(trigger, cancellationToken);
        }

        public Task<UpdateOperationResult> ResetLockAsync(UpdateTriggerKind trigger, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(Record(UpdateOperationKind.ResetLock, trigger, "LockReset"));
        }

        public Task<UpdateStatusSnapshot> GetStatusAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new UpdateStatusSnapshot("Idle", "1.0.0", null, null, false, null, null, null, DateTimeOffset.UtcNow));
        }
        public IReadOnlyList<UpdateHistoryEntry> GetHistory(int limit = 100) => _store.GetHistory(limit);

        private UpdateOperationResult Record(UpdateOperationKind operation, UpdateTriggerKind trigger, string state)
        {
            var failed = state == "Failed";
            var result = new UpdateOperationResult(
                operation,
                trigger,
                failed ? "Failed" : "Success",
                state,
                failed ? "Failed" : state,
                failed ? "UPSTREAM_TEST_FAILURE" : null,
                failed ? "synthetic automatic failure" : state,
                null,
                DateTimeOffset.UtcNow);
            _store.Record(result);
            return result;
        }
    }
}
