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
    private readonly Func<UpdateOperationKind, CancellationToken, Task>? _automaticStepTransition;
    private readonly SemaphoreSlim _operationGate = new(1, 1);

    /// <summary>Initializes the application boundary.</summary>
    /// <param name="updater">The msTools updater boundary used for release operations.</param>
    /// <param name="history">The persistent update audit store.</param>
    /// <param name="backupService">The mandatory pre-update database backup service.</param>
    /// <param name="packageStore">The msTools package store exposing lock and workspace state.</param>
    /// <param name="automaticStepTransition">Optional test seam invoked while the continuous automatic-run lock remains held.</param>
    public UpdateOrchestrationService(
        IAutoUpdateOrchestrator updater,
        UpdateHistoryStore history,
        DatabaseBackupService backupService,
        IAutoUpdatePackageStore packageStore,
        Func<UpdateOperationKind, CancellationToken, Task>? automaticStepTransition = null)
    {
        _updater = updater;
        _history = history;
        _backupService = backupService;
        _packageStore = packageStore;
        _automaticStepTransition = automaticStepTransition;
    }

    /// <inheritdoc />
    public async Task<UpdateStatusSnapshot> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        try
        {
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
    public async Task<UpdateOperationResult> RunAutomaticAsync(CancellationToken cancellationToken = default)
    {
        if (!await _operationGate.WaitAsync(0, cancellationToken))
        {
            var rejected = CreateLockRejection(UpdateOperationKind.Check, UpdateTriggerKind.Automatic);
            _history.Record(rejected);
            return rejected;
        }

        try
        {
            var check = await ExecuteOperationCoreAsync(
                UpdateOperationKind.Check,
                UpdateTriggerKind.Automatic,
                ct => _updater.CheckForUpdateAsync(ct),
                cancellationToken);
            if (!string.Equals(check.State, "UpdateAvailable", StringComparison.Ordinal))
            {
                return check;
            }

            await RunAutomaticStepTransitionAsync(UpdateOperationKind.Download, cancellationToken);
            var download = await ExecuteOperationCoreAsync(
                UpdateOperationKind.Download,
                UpdateTriggerKind.Automatic,
                ct => _updater.DownloadAsync(ct),
                cancellationToken);
            if (!string.Equals(download.State, "ReadyToInstall", StringComparison.Ordinal))
            {
                return download;
            }

            await RunAutomaticStepTransitionAsync(UpdateOperationKind.Apply, cancellationToken);
            return await ExecuteOperationCoreAsync(
                UpdateOperationKind.Apply,
                UpdateTriggerKind.Automatic,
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
            var backupFailure = await CreatePreUpdateBackupAsync(operation, trigger, cancellationToken);
            if (backupFailure is not null)
            {
                _history.Record(backupFailure);
                return backupFailure;
            }

            var libraryResult = await action(cancellationToken);
            var status = await SafeGetStatusAsync(cancellationToken);
            var result = Translate(operation, trigger, libraryResult, status?.AvailableVersion);
            _history.Record(result);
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

    private static UpdateOperationResult CreateLockRejection(UpdateOperationKind operation, UpdateTriggerKind trigger)
        => new(
            operation,
            trigger,
            "Skipped",
            "LockRejected",
            "ApplicationLockRejected",
            "UPDATE_LOCK_ACTIVE",
            "Another update operation is already active; the request was rejected instead of installing twice.",
            null,
            DateTimeOffset.UtcNow);


    private async Task<UpdateOperationResult?> CreatePreUpdateBackupAsync(
        UpdateOperationKind operation,
        UpdateTriggerKind trigger,
        CancellationToken cancellationToken)
    {
        if (operation is not UpdateOperationKind.Apply)
        {
            return null;
        }

        try
        {
            var backup = await _backupService.CreateBackupAsync(cancellationToken);
            Directory.CreateDirectory(_packageStore.RootDirectory);
            var rollbackMetadata = JsonSerializer.Serialize(new
            {
                backupPath = backup.BackupPath,
                databasePath = _backupService.GetDatabasePath(),
                sha256 = backup.Sha256,
            });
            await File.WriteAllTextAsync(
                Path.Combine(_packageStore.RootDirectory, RollbackAwareUpdateScriptGenerator.DatabaseRollbackFileName),
                rollbackMetadata,
                cancellationToken);
            var details = JsonSerializer.Serialize(new
            {
                backupPath = backup.BackupPath,
                manifestPath = backup.ManifestPath,
                sha256 = backup.Sha256,
                sizeBytes = backup.SizeBytes,
                appliedMigrations = backup.AppliedMigrations,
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
                DateTimeOffset.UtcNow,
                details));
            return null;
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
            return new UpdateOperationResult(
                operation,
                trigger,
                "Failed",
                "BackupFailed",
                "ApplicationBackupFailed",
                "UPDATE_BACKUP_FAILED",
                "Update was not started because the mandatory pre-update database backup failed.",
                null,
                DateTimeOffset.UtcNow);
        }
    }

    private async Task<AutoUpdateStatusSnapshot?> SafeGetStatusAsync(CancellationToken cancellationToken)
    {
        try
        {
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
