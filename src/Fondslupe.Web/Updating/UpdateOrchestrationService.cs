using System.Text.Json;
using Fondslupe.Web.Infrastructure;
using msTools.Updater;

namespace Fondslupe.Web.Updating;

/// <summary>
/// Application-owned orchestration boundary around msTools.Updater. It serializes manual and
/// automatic triggers, translates library results into stable application errors and records
/// restart-safe history without exposing update control publicly.
/// </summary>
public sealed class UpdateOrchestrationService : IUpdateOrchestration
{
    private readonly IAutoUpdateOrchestrator _updater;
    private readonly UpdateHistoryStore _history;
    private readonly DatabaseBackupService _backupService;
    private readonly IAutoUpdatePackageStore _packageStore;
    private readonly AutoUpdateStatusService _statusService;
    private readonly UpdateInstallationReconciler _installationReconciler;
    private readonly Func<UpdateOperationKind, CancellationToken, Task>? _automaticStepTransition;
    private readonly SemaphoreSlim _operationGate = new(1, 1);

    /// <summary>Initializes the application boundary.</summary>
    /// <param name="updater">The msTools updater boundary used for release operations.</param>
    /// <param name="history">The persistent update audit store.</param>
    /// <param name="backupService">The mandatory pre-update database backup service.</param>
    /// <param name="packageStore">The msTools package store exposing lock and workspace state.</param>
    /// <param name="statusService">The side-effect-free msTools status service used when the orchestrator must not be entered.</param>
    /// <param name="automaticStepTransition">Optional test seam invoked while the continuous automatic-run lock remains held.</param>
    /// <param name="installationReconciler">Optional shared cross-process installation-state reconciler.</param>
    public UpdateOrchestrationService(
        IAutoUpdateOrchestrator updater,
        UpdateHistoryStore history,
        DatabaseBackupService backupService,
        IAutoUpdatePackageStore packageStore,
        AutoUpdateStatusService statusService,
        Func<UpdateOperationKind, CancellationToken, Task>? automaticStepTransition = null,
        UpdateInstallationReconciler? installationReconciler = null)
    {
        _updater = updater;
        _history = history;
        _backupService = backupService;
        _packageStore = packageStore;
        _statusService = statusService;
        _automaticStepTransition = automaticStepTransition;
        _installationReconciler = installationReconciler ?? new UpdateInstallationReconciler(packageStore, history);
    }

    /// <inheritdoc />
    public async Task<UpdateStatusSnapshot> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var blockingReason = await _installationReconciler.GetBlockingReasonAsync(cancellationToken);
            if (blockingReason is not null)
            {
                return await CreateBlockedStatusSnapshotAsync(blockingReason, cancellationToken);
            }

            // No installation lock and no unreconciled installation evidence exists. Only now is entering the
            // library orchestrator safe: its unconditional status reconciliation cannot delete a stale lock,
            // because none exists — verified immediately above through the same package-store evidence.
            var status = await _updater.GetStatusAsync(cancellationToken);
            return new UpdateStatusSnapshot(
                status.State.ToString(),
                status.InstalledVersion,
                status.AvailableVersion,
                status.LastCheckedAt,
                status.IsLocked,
                status.LockCreatedAt,
                status.LastError,
                status.LastErrorCode?.ToString(),
                DateTimeOffset.UtcNow);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new UpdateStatusSnapshot(
                "Unavailable",
                null,
                null,
                null,
                false,
                null,
                ex.Message,
                "UPDATE_STATUS_UNAVAILABLE",
                DateTimeOffset.UtcNow);
        }
    }

    /// <summary>
    /// Answers the status while a cross-process installation state blocks update operations — without entering
    /// the library orchestrator. msTools 0.11.0-rc.8 reconciles its status on every orchestrator entry, including
    /// pure status reads, and unconditionally deletes any lock it considers stale. Routing the blocked read through
    /// the orchestrator would therefore remove a stale installation lock silently and without audit, disarming the
    /// controlled reset path. Instead the honest persisted state is loaded through the side-effect-free status
    /// service (a pure state-file read without reconciliation) and combined with the package store's own lock
    /// evidence. The physical lock remains untouched; only the audited reset path may remove it.
    /// </summary>
    /// <param name="blockingReason">The blocking reason determined by the installation-state reconciler.</param>
    /// <param name="cancellationToken">A token to observe for cancellation requests.</param>
    /// <returns>The honest machine-readable blocked status snapshot.</returns>
    private async Task<UpdateStatusSnapshot> CreateBlockedStatusSnapshotAsync(string blockingReason, CancellationToken cancellationToken)
    {
        AutoUpdateStatusSnapshot? libraryStatus = null;
        try
        {
            await _statusService.EnsureLoadedAsync(cancellationToken);
            libraryStatus = _statusService.GetSnapshot();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The persisted library state is optional context. The blocking lock evidence below is the
            // operative truth of this snapshot and must be reported even when the state file is unreadable.
        }

        DateTimeOffset? lockCreatedAt;
        try
        {
            lockCreatedAt = await _packageStore.GetLockCreatedAtAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            lockCreatedAt = null;
        }

        var lockIsStale = lockCreatedAt.HasValue && _packageStore.IsLockStale(lockCreatedAt.Value);
        return new UpdateStatusSnapshot(
            libraryStatus?.State.ToString() ?? "Unknown",
            libraryStatus?.InstalledVersion,
            libraryStatus?.AvailableVersion,
            libraryStatus?.LastCheckedAt,
            IsLocked: true,
            lockCreatedAt ?? libraryStatus?.LockCreatedAt,
            blockingReason,
            lockIsStale ? "UPDATE_LOCK_STALE" : "UPDATE_LOCK_ACTIVE",
            DateTimeOffset.UtcNow);
    }

    /// <inheritdoc />
    public Task<UpdateOperationResult> CheckAsync(UpdateTriggerKind trigger, CancellationToken cancellationToken = default)
        => ExecuteSerializedAsync(UpdateOperationKind.Check, trigger, ct => _updater.CheckForUpdateAsync(ct), cancellationToken);

    /// <inheritdoc />
    public Task<UpdateOperationResult> DownloadAsync(UpdateTriggerKind trigger, CancellationToken cancellationToken = default)
        => ExecuteSerializedAsync(UpdateOperationKind.Download, trigger, ct => _updater.DownloadAsync(ct), cancellationToken);

    /// <inheritdoc />
    public Task<UpdateOperationResult> ApplyAsync(UpdateTriggerKind trigger, CancellationToken cancellationToken = default)
        => ExecuteSerializedAsync(UpdateOperationKind.Apply, trigger, ct => _updater.InstallAsync(confirmDowntime: true, force: false, ct), cancellationToken);

    /// <inheritdoc />
    public Task<UpdateOperationResult> RunManualAsync(CancellationToken cancellationToken = default)
        => RunContinuousAsync(UpdateTriggerKind.Manual, cancellationToken);

    /// <inheritdoc />
    public Task<UpdateOperationResult> RunAutomaticAsync(CancellationToken cancellationToken = default)
        => RunContinuousAsync(UpdateTriggerKind.Automatic, cancellationToken);

    private async Task<UpdateOperationResult> RunContinuousAsync(UpdateTriggerKind trigger, CancellationToken cancellationToken)
    {
        if (!await _operationGate.WaitAsync(0, cancellationToken))
        {
            var rejected = CreateLockRejection(UpdateOperationKind.Check, trigger);
            _history.Record(rejected);
            return rejected;
        }

        try
        {
            using var crossProcessOperationLock = await CrossProcessUpdateOperationLock.TryAcquireAsync(
                _packageStore.RootDirectory,
                UpdateOperationKind.Check,
                trigger,
                cancellationToken);
            if (crossProcessOperationLock is null)
            {
                var rejected = CreateLockRejection(
                    UpdateOperationKind.Check,
                    trigger,
                    "Another application process already holds the update operation lock; the update impulse was rejected instead of installing twice.");
                _history.Record(rejected);
                return rejected;
            }

            var crossProcessRejection = await CreateCrossProcessLockRejectionIfNeededAsync(
                UpdateOperationKind.Check,
                trigger,
                cancellationToken);
            if (crossProcessRejection is not null)
            {
                _history.Record(crossProcessRejection);
                return crossProcessRejection;
            }

            var check = await ExecuteOperationCoreAsync(
                UpdateOperationKind.Check,
                trigger,
                ct => _updater.CheckForUpdateAsync(ct),
                cancellationToken);
            if (!string.Equals(check.State, "UpdateAvailable", StringComparison.Ordinal))
            {
                return check;
            }

            await RunAutomaticStepTransitionAsync(UpdateOperationKind.Download, cancellationToken);
            var download = await ExecuteOperationCoreAsync(
                UpdateOperationKind.Download,
                trigger,
                ct => _updater.DownloadAsync(ct),
                cancellationToken);
            if (!string.Equals(download.State, "ReadyToInstall", StringComparison.Ordinal))
            {
                return download;
            }

            await RunAutomaticStepTransitionAsync(UpdateOperationKind.Apply, cancellationToken);
            return await ExecuteOperationCoreAsync(
                UpdateOperationKind.Apply,
                trigger,
                ct => _updater.InstallAsync(confirmDowntime: true, force: false, ct),
                cancellationToken);
        }
        finally
        {
            _operationGate.Release();
        }
    }

    /// <inheritdoc />
    public async Task<UpdateOperationResult> ResetLockAsync(UpdateTriggerKind trigger, CancellationToken cancellationToken = default)
    {
        if (!await _operationGate.WaitAsync(0, cancellationToken))
        {
            var rejected = new UpdateOperationResult(
                UpdateOperationKind.ResetLock,
                trigger,
                "Skipped",
                "LockRejected",
                "ApplicationLockRejected",
                "UPDATE_LOCK_ACTIVE",
                "Another update operation is already active; the lock was not reset.",
                null,
                DateTimeOffset.UtcNow);
            _history.Record(rejected);
            return rejected;
        }

        try
        {
            // Import any completed detached-installation outcome first. Resetting a stale lock must never erase
            // or bypass the rollback-safe audit evidence left by the installer.
            await _installationReconciler.ReconcilePendingAsync(cancellationToken);

            using var acquiredResetLock = await CrossProcessUpdateOperationLock.TryAcquireAsync(
                _packageStore.RootDirectory,
                UpdateOperationKind.ResetLock,
                trigger,
                cancellationToken);
            if (acquiredResetLock is null)
            {
                var rejected = new UpdateOperationResult(
                    UpdateOperationKind.ResetLock,
                    trigger,
                    "Skipped",
                    "LockRejected",
                    "ApplicationLockRejected",
                    "UPDATE_LOCK_ACTIVE",
                    "Another application process acquired the update operation lock during reset; the lock was not reset.",
                    null,
                    DateTimeOffset.UtcNow);
                _history.Record(rejected);
                return rejected;
            }

            var createdAt = await _packageStore.GetLockCreatedAtAsync(cancellationToken);
            UpdateOperationResult result;
            if (!createdAt.HasValue)
            {
                result = new UpdateOperationResult(
                    UpdateOperationKind.ResetLock,
                    trigger,
                    "Skipped",
                    "NoLockActive",
                    "ApplicationLockAbsent",
                    "UPDATE_LOCK_NOT_ACTIVE",
                    "No updater lock exists; no reset was necessary.",
                    null,
                    DateTimeOffset.UtcNow);
            }
            else if (!_packageStore.IsLockStale(createdAt.Value))
            {
                result = new UpdateOperationResult(
                    UpdateOperationKind.ResetLock,
                    trigger,
                    "Failed",
                    "LockActive",
                    "ApplicationLockActive",
                    "UPDATE_LOCK_ACTIVE",
                    "The updater lock is not stale and was deliberately not reset; this prevents a double installation.",
                    null,
                    DateTimeOffset.UtcNow);
            }
            else
            {
                var deleted = await _packageStore.DeleteLockAsync(cancellationToken);
                result = new UpdateOperationResult(
                    UpdateOperationKind.ResetLock,
                    trigger,
                    deleted ? "Success" : "Failed",
                    deleted ? "LockReset" : "LockResetFailed",
                    deleted ? "ApplicationLockReset" : "ApplicationLockResetFailed",
                    deleted ? null : "UPDATE_LOCK_RESET_FAILED",
                    deleted
                        ? "The verifiably stale updater lock was reset in a controlled audited operation."
                        : "The stale updater lock could not be reset.",
                    null,
                    DateTimeOffset.UtcNow,
                    System.Text.Json.JsonSerializer.Serialize(new { lockCreatedAtUtc = createdAt.Value.ToString("O") }));
            }

            _history.Record(result);
            return result;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var result = new UpdateOperationResult(
                UpdateOperationKind.ResetLock,
                trigger,
                "Failed",
                "Failed",
                "LibraryException",
                "UPDATE_LOCK_RESET_FAILED",
                ex.Message,
                null,
                DateTimeOffset.UtcNow);
            _history.Record(result);
            return result;
        }
        finally
        {
            _operationGate.Release();
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<UpdateHistoryEntry> GetHistory(int limit = 100) => _history.GetHistory(limit);

    private async Task<UpdateOperationResult> ExecuteSerializedAsync(
        UpdateOperationKind operation,
        UpdateTriggerKind trigger,
        Func<CancellationToken, Task<AutoUpdateResult>> action,
        CancellationToken cancellationToken)
    {
        if (!await _operationGate.WaitAsync(0, cancellationToken))
        {
            var rejected = CreateLockRejection(operation, trigger);
            _history.Record(rejected);
            return rejected;
        }

        try
        {
            using var crossProcessOperationLock = await CrossProcessUpdateOperationLock.TryAcquireAsync(
                _packageStore.RootDirectory,
                operation,
                trigger,
                cancellationToken);
            if (crossProcessOperationLock is null)
            {
                var rejected = CreateLockRejection(
                    operation,
                    trigger,
                    "Another application process already holds the update operation lock; the request was rejected instead of installing twice.");
                _history.Record(rejected);
                return rejected;
            }

            var crossProcessRejection = await CreateCrossProcessLockRejectionIfNeededAsync(operation, trigger, cancellationToken);
            if (crossProcessRejection is not null)
            {
                _history.Record(crossProcessRejection);
                return crossProcessRejection;
            }

            return await ExecuteOperationCoreAsync(operation, trigger, action, cancellationToken);
        }
        finally
        {
            _operationGate.Release();
        }
    }

    private async Task<UpdateOperationResult> ExecuteOperationCoreAsync(
        UpdateOperationKind operation,
        UpdateTriggerKind trigger,
        Func<CancellationToken, Task<AutoUpdateResult>> action,
        CancellationToken cancellationToken)
    {
        try
        {
            var backupOutcome = await CreatePreUpdateBackupAsync(operation, trigger, cancellationToken);
            if (backupOutcome.Failure is not null)
            {
                _history.Record(backupOutcome.Failure);
                return backupOutcome.Failure;
            }

            var libraryResult = await action(cancellationToken);
            var status = await SafeGetStatusAsync(cancellationToken);
            var result = Translate(operation, trigger, libraryResult, status?.AvailableVersion);
            if (backupOutcome.Context is not null)
            {
                var auditEventId = UpdateInstallationAudit.ApplyEventId(backupOutcome.Context.InstallationAttemptId);
                result = result with
                {
                    DetailsJson = JsonSerializer.Serialize(new Dictionary<string, object?>
                    {
                        ["auditEventId"] = auditEventId,
                        ["installationAttemptId"] = backupOutcome.Context.InstallationAttemptId,
                        ["detachedOutcomeSource"] = UpdateInstallationAudit.ResultMarkerFileName,
                    }),
                };

                // InstallationStarted only means that the detached script process was launched. Persisting that
                // transient state as the final Apply audit would either be wrong after success or be physically
                // removed by a rollback. The script result marker is therefore the authoritative final Apply event;
                // synchronous failures before detachment continue to be persisted immediately.
                var detachedInstallationStarted = operation == UpdateOperationKind.Apply
                    && libraryResult.Code == AutoUpdateResultCode.InstallationStarted;
                if (!detachedInstallationStarted)
                {
                    _history.Record(result);
                }
            }
            else
            {
                _history.Record(result);
            }

            return result;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            var result = new UpdateOperationResult(
                operation,
                trigger,
                "Failed",
                "Failed",
                "LibraryException",
                "UPDATE_ORCHESTRATION_EXCEPTION",
                ex.Message,
                null,
                DateTimeOffset.UtcNow);
            _history.Record(result);
            return result;
        }
    }

    private async Task RunAutomaticStepTransitionAsync(UpdateOperationKind nextOperation, CancellationToken cancellationToken)
    {
        if (_automaticStepTransition is not null)
        {
            await _automaticStepTransition(nextOperation, cancellationToken);
        }
    }

    private async Task<UpdateOperationResult?> CreateCrossProcessLockRejectionIfNeededAsync(
        UpdateOperationKind operation,
        UpdateTriggerKind trigger,
        CancellationToken cancellationToken)
    {
        var blockingReason = await _installationReconciler.GetBlockingReasonAsync(cancellationToken);
        return blockingReason is null
            ? null
            : CreateLockRejection(operation, trigger, blockingReason);
    }

    private static UpdateOperationResult CreateLockRejection(
        UpdateOperationKind operation,
        UpdateTriggerKind trigger,
        string? message = null)
        => new(
            operation,
            trigger,
            "Skipped",
            "LockRejected",
            "ApplicationLockRejected",
            "UPDATE_LOCK_ACTIVE",
            message ?? "Another update operation is already active; the request was rejected instead of installing twice.",
            null,
            DateTimeOffset.UtcNow);

    private async Task<PreUpdateBackupOutcome> CreatePreUpdateBackupAsync(
        UpdateOperationKind operation,
        UpdateTriggerKind trigger,
        CancellationToken cancellationToken)
    {
        if (operation is not UpdateOperationKind.Apply)
        {
            return new PreUpdateBackupOutcome(null, null);
        }

        try
        {
            var backup = await _backupService.CreateBackupAsync(cancellationToken);
            Directory.CreateDirectory(_packageStore.RootDirectory);
            var installationAttemptId = Guid.NewGuid().ToString("N");
            var rollbackMetadata = JsonSerializer.Serialize(new
            {
                backupPath = backup.BackupPath,
                databasePath = _backupService.GetDatabasePath(),
                sha256 = backup.Sha256,
                audit = new
                {
                    installationAttemptId,
                    trigger = trigger.ToString(),
                    backup = new
                    {
                        path = backup.BackupPath,
                        manifestPath = backup.ManifestPath,
                        sha256 = backup.Sha256,
                        sizeBytes = backup.SizeBytes,
                        appliedMigrations = backup.AppliedMigrations,
                        createdAtUtc = backup.CreatedAtUtc.ToString("O"),
                    },
                },
            });
            await File.WriteAllTextAsync(
                Path.Combine(_packageStore.RootDirectory, RollbackAwareUpdateScriptGenerator.DatabaseRollbackFileName),
                rollbackMetadata,
                cancellationToken);
            var backupEventId = UpdateInstallationAudit.BackupEventId(installationAttemptId);
            var details = JsonSerializer.Serialize(new Dictionary<string, object?>
            {
                ["auditEventId"] = backupEventId,
                ["installationAttemptId"] = installationAttemptId,
                ["backupPath"] = backup.BackupPath,
                ["manifestPath"] = backup.ManifestPath,
                ["sha256"] = backup.Sha256,
                ["sizeBytes"] = backup.SizeBytes,
                ["appliedMigrations"] = backup.AppliedMigrations,
            });
            _history.Record(new UpdateOperationResult(
                UpdateOperationKind.Backup,
                trigger,
                "Success",
                "BackupCreated",
                "ApplicationBackupCreated",
                null,
                "Pre-update database backup created and integrity-checked.",
                null,
                backup.CreatedAtUtc,
                details));
            return new PreUpdateBackupOutcome(null, new InstallationAuditContext(installationAttemptId));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _history.Record(new UpdateOperationResult(
                UpdateOperationKind.Backup,
                trigger,
                "Failed",
                "BackupFailed",
                "ApplicationBackupFailed",
                "UPDATE_BACKUP_FAILED",
                ex.Message,
                null,
                DateTimeOffset.UtcNow));
            return new PreUpdateBackupOutcome(new UpdateOperationResult(
                operation,
                trigger,
                "Failed",
                "BackupFailed",
                "ApplicationBackupFailed",
                "UPDATE_BACKUP_FAILED",
                "Update was not started because the mandatory pre-update database backup failed.",
                null,
                DateTimeOffset.UtcNow), null);
        }
    }

    private sealed record InstallationAuditContext(string InstallationAttemptId);

    private sealed record PreUpdateBackupOutcome(UpdateOperationResult? Failure, InstallationAuditContext? Context);

    private async Task<AutoUpdateStatusSnapshot?> SafeGetStatusAsync(CancellationToken cancellationToken)
    {
        try
        {
            // Never enter the library orchestrator while any installation lock exists: its unconditional status
            // reconciliation deletes locks it considers stale — even the fresh lock of the just-launched detached
            // installation once it crosses the (possibly very short) staleness horizon during a long-running step.
            // Without a lock file the reconciliation cannot remove one, so the orchestrator read is safe.
            var lockCreatedAt = await _packageStore.GetLockCreatedAtAsync(cancellationToken);
            if (lockCreatedAt.HasValue)
            {
                await _statusService.EnsureLoadedAsync(cancellationToken);
                return _statusService.GetSnapshot();
            }

            return await _updater.GetStatusAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return null;
        }
    }

    private static UpdateOperationResult Translate(
        UpdateOperationKind operation,
        UpdateTriggerKind trigger,
        AutoUpdateResult result,
        string? availableVersion)
    {
        var applicationError = result.Outcome == AutoUpdateOutcome.Failed
            ? result.Error?.Code is { } errorCode
                ? $"UPSTREAM_{errorCode.ToString().ToUpperInvariant()}"
                : $"UPSTREAM_{result.Code.ToString().ToUpperInvariant()}"
            : null;

        return new UpdateOperationResult(
            operation,
            trigger,
            result.Outcome.ToString(),
            result.State.ToString(),
            result.Code.ToString(),
            applicationError,
            result.Message ?? string.Empty,
            availableVersion,
            DateTimeOffset.UtcNow);
    }
}
