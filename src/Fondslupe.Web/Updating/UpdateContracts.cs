namespace Fondslupe.Web.Updating;

/// <summary>Identifies who triggered an update operation.</summary>
public enum UpdateTriggerKind
{
    /// <summary>A deliberately triggered manual operation.</summary>
    Manual,

    /// <summary>An operation triggered by the configured automatic schedule.</summary>
    Automatic,
}

/// <summary>Identifies the separated update operation being executed.</summary>
public enum UpdateOperationKind
{
    /// <summary>Integrity-checked pre-update backup/export.</summary>
    Backup,

    /// <summary>Controlled reset of a stale updater lock.</summary>
    ResetLock,

    /// <summary>Release check only.</summary>
    Check,

    /// <summary>Download and integrity validation only.</summary>
    Download,

    /// <summary>Application of an already downloaded package.</summary>
    Apply,

    /// <summary>Rollback of the previous application and database state after a failed detached installation.</summary>
    Rollback,
}

/// <summary>Effective machine-readable self-update settings.</summary>
public sealed record UpdateSettingsSnapshot(
    bool SelfUpdateEnabled,
    int CheckIntervalMinutes,
    string ScheduledTimeUtc,
    string Channel,
    bool AllowPrereleaseUpdates,
    string RepositoryOwner,
    string RepositoryName,
    string WorkspaceDirectory);

/// <summary>Stable application-level update status exposed internally and later by protected APIs.</summary>
public sealed record UpdateStatusSnapshot(
    string State,
    string? InstalledVersion,
    string? AvailableVersion,
    DateTimeOffset? LastCheckedAtUtc,
    bool IsLocked,
    DateTimeOffset? LockCreatedAtUtc,
    string? LastError,
    string? LastErrorCode,
    DateTimeOffset ObservedAtUtc);

/// <summary>Stable machine-readable result of one update operation.</summary>
public sealed record UpdateOperationResult(
    UpdateOperationKind Operation,
    UpdateTriggerKind Trigger,
    string Outcome,
    string State,
    string LibraryResultCode,
    string? ApplicationErrorCode,
    string Message,
    string? AvailableVersion,
    DateTimeOffset OccurredAtUtc,
    string? DetailsJson = null);

/// <summary>Append-only update history entry.</summary>
public sealed record UpdateHistoryEntry(
    long Id,
    DateTimeOffset OccurredAtUtc,
    UpdateTriggerKind Trigger,
    UpdateOperationKind Operation,
    string Outcome,
    string State,
    string LibraryResultCode,
    string? ApplicationErrorCode,
    string Message,
    string? AvailableVersion,
    string? DetailsJson = null);
