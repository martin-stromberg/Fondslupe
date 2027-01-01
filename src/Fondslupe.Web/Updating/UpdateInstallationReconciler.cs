using System.Text.Json;
using msTools.Updater;

namespace Fondslupe.Web.Updating;

/// <summary>
/// Reconciles rollback-safe installation-result markers from the update workspace into the SQLite history.
/// The detached installer writes the marker outside the database before releasing the msTools lock; the next
/// application process imports it idempotently even when a rollback restored an older database image.
/// </summary>
public sealed class UpdateInstallationReconciler
{
    private readonly IAutoUpdatePackageStore _packageStore;
    private readonly UpdateHistoryStore _history;
    private readonly SemaphoreSlim _reconciliationGate = new(1, 1);
    private string? _lastReconciliationError;

    /// <summary>Initializes the reconciler.</summary>
    public UpdateInstallationReconciler(IAutoUpdatePackageStore packageStore, UpdateHistoryStore history)
    {
        _packageStore = packageStore;
        _history = history;
    }

    /// <summary>Imports a pending result marker once. malformed or unreadable markers fail closed and remain pending.</summary>
    public async Task ReconcilePendingAsync(CancellationToken cancellationToken = default)
    {
        var markerPath = UpdateInstallationAudit.GetResultMarkerPath(_packageStore.RootDirectory);
        if (!File.Exists(markerPath))
        {
            _lastReconciliationError = null;
            return;
        }

        await _reconciliationGate.WaitAsync(cancellationToken);
        try
        {
            if (!File.Exists(markerPath))
            {
                _lastReconciliationError = null;
                return;
            }

            try
            {
                var json = await File.ReadAllTextAsync(markerPath, cancellationToken);
                var marker = ParseMarker(json);
                RecordBackup(marker);
                RecordApply(marker);
                if (marker.RollbackAttempted)
                {
                    RecordRollback(marker);
                }

                var consumedPath = UpdateInstallationAudit.GetReconciledMarkerPath(_packageStore.RootDirectory, marker.InstallationAttemptId);
                File.Move(markerPath, consumedPath, overwrite: true);
                _lastReconciliationError = null;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Keep the marker in place. Update operations remain locked instead of silently losing the only
                // rollback-safe audit evidence or retrying an installation whose outcome is not yet machine-readable.
                _lastReconciliationError = ex.Message;
            }
        }
        finally
        {
            _reconciliationGate.Release();
        }
    }

    /// <summary>
    /// Returns a human/machine-presentable reason while a cross-process installation state blocks update operations,
    /// or <see langword="null" /> when no lock, pending reconciliation or unreconciled failure evidence exists.
    /// Any existing msTools lock blocks normal operations; only the explicit stale-lock reset path may remove a stale one.
    /// </summary>
    public async Task<string?> GetBlockingReasonAsync(CancellationToken cancellationToken = default)
    {
        var markerPath = UpdateInstallationAudit.GetResultMarkerPath(_packageStore.RootDirectory);
        var markerWasPendingAtEntry = File.Exists(markerPath);
        await ReconcilePendingAsync(cancellationToken);
        if (_lastReconciliationError is not null)
        {
            return "The result marker of the previous installation could not be reconciled: " + _lastReconciliationError;
        }

        if (File.Exists(markerPath))
        {
            return "The result marker of the previous detached installation is still awaiting reconciliation.";
        }

        if (markerWasPendingAtEntry)
        {
            // The caller entered while the install outcome was still unreconciled. Even though this method has
            // just completed the import, reject that caller conservatively; a later operation starts from a clean,
            // fully reconciled state. This closes the script-completion/application-start race without a retry loop.
            return "The result marker of the previous detached installation was pending when this operation started and has just been reconciled.";
        }

        DateTimeOffset? lockCreatedAt;
        try
        {
            lockCreatedAt = await _packageStore.GetLockCreatedAtAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return "The updater lock state could not be inspected safely: " + ex.Message;
        }

        if (!lockCreatedAt.HasValue)
        {
            return null;
        }

        return _packageStore.IsLockStale(lockCreatedAt.Value)
            ? "A stale updater lock from an unresolved installation exists and requires the controlled reset path."
            : "A fresh updater lock belongs to the still undecided detached installation, health probe or rollback window.";
    }

    private void RecordBackup(InstallationResultMarker marker)
    {
        var eventId = UpdateInstallationAudit.BackupEventId(marker.InstallationAttemptId);
        var details = JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["auditEventId"] = eventId,
            ["installationAttemptId"] = marker.InstallationAttemptId,
            ["backupPath"] = marker.BackupPath,
            ["manifestPath"] = marker.BackupManifestPath,
            ["sha256"] = marker.BackupSha256,
            ["sizeBytes"] = marker.BackupSizeBytes,
            ["appliedMigrations"] = marker.BackupAppliedMigrations,
            ["reconciledFrom"] = UpdateInstallationAudit.ResultMarkerFileName,
        });
        _history.RecordIfAuditEventAbsent(new UpdateOperationResult(
            UpdateOperationKind.Backup,
            marker.Trigger,
            "Success",
            "BackupCreated",
            "ApplicationBackupCreated",
            null,
            "Pre-update database backup created and integrity-checked; reconciled from the detached installation marker.",
            marker.ExpectedVersion,
            marker.BackupCreatedAtUtc,
            details), eventId);
    }

    private void RecordApply(InstallationResultMarker marker)
    {
        var eventId = UpdateInstallationAudit.ApplyEventId(marker.InstallationAttemptId);
        var succeeded = string.Equals(marker.Outcome, "Success", StringComparison.Ordinal);
        var details = JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["auditEventId"] = eventId,
            ["installationAttemptId"] = marker.InstallationAttemptId,
            ["expectedVersion"] = marker.ExpectedVersion,
            ["startedAtUtc"] = marker.StartedAtUtc.ToString("O"),
            ["completedAtUtc"] = marker.CompletedAtUtc.ToString("O"),
            ["rollbackAttempted"] = marker.RollbackAttempted,
            ["rollbackSucceeded"] = marker.RollbackSucceeded,
            ["applicationBackupDirectory"] = marker.ApplicationBackupDirectory,
            ["failureMessage"] = marker.FailureMessage,
            ["reconciledFrom"] = UpdateInstallationAudit.ResultMarkerFileName,
        });
        _history.RecordIfAuditEventAbsent(new UpdateOperationResult(
            UpdateOperationKind.Apply,
            marker.Trigger,
            succeeded ? "Success" : "Failed",
            succeeded ? "InstallationCompleted" : "InstallationFailed",
            "InstallationOutcomeReconciled",
            succeeded ? null : "UPDATE_INSTALLATION_FAILED",
            succeeded
                ? $"The detached installation of version {marker.ExpectedVersion} completed its health check successfully."
                : $"The detached installation of version {marker.ExpectedVersion} failed: {marker.FailureMessage}",
            marker.ExpectedVersion,
            marker.CompletedAtUtc,
            details), eventId);
    }

    private void RecordRollback(InstallationResultMarker marker)
    {
        var eventId = UpdateInstallationAudit.RollbackEventId(marker.InstallationAttemptId);
        var details = JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["auditEventId"] = eventId,
            ["installationAttemptId"] = marker.InstallationAttemptId,
            ["databaseBackupPath"] = marker.BackupPath,
            ["databasePath"] = marker.DatabasePath,
            ["applicationBackupDirectory"] = marker.ApplicationBackupDirectory,
            ["reconciledFrom"] = UpdateInstallationAudit.ResultMarkerFileName,
        });
        _history.RecordIfAuditEventAbsent(new UpdateOperationResult(
            UpdateOperationKind.Rollback,
            marker.Trigger,
            marker.RollbackSucceeded ? "Success" : "Failed",
            marker.RollbackSucceeded ? "RollbackCompleted" : "RollbackFailed",
            "InstallationRollbackReconciled",
            marker.RollbackSucceeded ? null : "UPDATE_ROLLBACK_FAILED",
            marker.RollbackSucceeded
                ? "The previous application directory and pre-update database backup were restored after the installation failure."
                : "The rollback after the installation failure did not complete cleanly; inspect the installation log and host state.",
            marker.ExpectedVersion,
            marker.CompletedAtUtc,
            details), eventId);
    }

    private static InstallationResultMarker ParseMarker(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.GetProperty("schemaVersion").GetInt32() != 1)
        {
            throw new InvalidOperationException("Unsupported installation-result marker schema version.");
        }

        var backup = root.GetProperty("databaseBackup");
        var attemptId = RequiredString(root, "attemptId");
        if (attemptId.Any(c => !(char.IsLetterOrDigit(c) || c is '-' or '_')))
        {
            throw new InvalidOperationException("The installation-result marker contains an unsafe attempt identifier.");
        }

        var outcome = RequiredString(root, "outcome");
        if (outcome is not ("Success" or "Failed"))
        {
            throw new InvalidOperationException("The installation-result marker contains an unsupported outcome.");
        }

        var rollbackAttempted = root.GetProperty("rollbackAttempted").GetBoolean();
        var rollbackSucceeded = root.GetProperty("rollbackSucceeded").GetBoolean();
        if (!rollbackAttempted && rollbackSucceeded)
        {
            throw new InvalidOperationException("The installation-result marker claims a rollback success without a rollback attempt.");
        }

        if (outcome == "Success" && (rollbackAttempted || rollbackSucceeded))
        {
            throw new InvalidOperationException("The installation-result marker inconsistently combines success with rollback state.");
        }

        var failureMessage = NullableString(root, "failureMessage");
        if (outcome == "Failed" && string.IsNullOrWhiteSpace(failureMessage))
        {
            throw new InvalidOperationException("The installation-result marker lacks the failure message of a failed installation.");
        }

        var sha256 = RequiredString(backup, "sha256");
        if (sha256.Length != 64 || sha256.Any(c => !Uri.IsHexDigit(c)))
        {
            throw new InvalidOperationException("The installation-result marker contains an invalid backup SHA-256 hash.");
        }

        var backupSizeBytes = backup.GetProperty("sizeBytes").GetInt64();
        var backupAppliedMigrations = backup.GetProperty("appliedMigrations").GetInt64();
        if (backupSizeBytes < 0 || backupAppliedMigrations < 0)
        {
            throw new InvalidOperationException("The installation-result marker contains negative backup metadata.");
        }

        return new InstallationResultMarker(
            attemptId,
            Enum.Parse<UpdateTriggerKind>(RequiredString(root, "trigger"), ignoreCase: false),
            outcome,
            RequiredString(root, "expectedVersion"),
            ParseTimestamp(root, "startedAtUtc"),
            ParseTimestamp(root, "completedAtUtc"),
            rollbackAttempted,
            rollbackSucceeded,
            failureMessage,
            NullableString(root, "applicationBackupDirectory"),
            RequiredString(backup, "path"),
            RequiredString(backup, "manifestPath"),
            sha256.ToLowerInvariant(),
            backupSizeBytes,
            backupAppliedMigrations,
            ParseTimestamp(backup, "createdAtUtc"),
            RequiredString(root, "databasePath"));
    }

    private static string RequiredString(JsonElement element, string propertyName)
    {
        var value = element.GetProperty(propertyName).GetString();
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"The installation-result marker lacks '{propertyName}'.");
        }

        return value;
    }

    private static string? NullableString(JsonElement element, string propertyName)
        => element.TryGetProperty(propertyName, out var property) && property.ValueKind == JsonValueKind.String
            ? property.GetString()
            : null;

    private static DateTimeOffset ParseTimestamp(JsonElement element, string propertyName)
        => DateTimeOffset.Parse(
            RequiredString(element, propertyName),
            System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.RoundtripKind);

    private sealed record InstallationResultMarker(
        string InstallationAttemptId,
        UpdateTriggerKind Trigger,
        string Outcome,
        string ExpectedVersion,
        DateTimeOffset StartedAtUtc,
        DateTimeOffset CompletedAtUtc,
        bool RollbackAttempted,
        bool RollbackSucceeded,
        string? FailureMessage,
        string? ApplicationBackupDirectory,
        string BackupPath,
        string BackupManifestPath,
        string BackupSha256,
        long BackupSizeBytes,
        long BackupAppliedMigrations,
        DateTimeOffset BackupCreatedAtUtc,
        string DatabasePath);
}
