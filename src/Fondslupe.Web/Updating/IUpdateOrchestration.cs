namespace Fondslupe.Web.Updating;

/// <summary>Application-owned update orchestration boundary consumed now by the service core and later by protected HTTP/MCP/UI surfaces.</summary>
public interface IUpdateOrchestration
{
    /// <summary>Reads current machine-readable status.</summary>
    Task<UpdateStatusSnapshot> GetStatusAsync(CancellationToken cancellationToken = default);

    /// <summary>Checks the configured release source without downloading.</summary>
    Task<UpdateOperationResult> CheckAsync(UpdateTriggerKind trigger, CancellationToken cancellationToken = default);

    /// <summary>Downloads and validates a previously discovered update.</summary>
    Task<UpdateOperationResult> DownloadAsync(UpdateTriggerKind trigger, CancellationToken cancellationToken = default);

    /// <summary>Applies a previously downloaded update after explicit downtime confirmation.</summary>
    Task<UpdateOperationResult> ApplyAsync(UpdateTriggerKind trigger, CancellationToken cancellationToken = default);

    /// <summary>Runs the complete manually triggered check/download/apply chain as one continuously locked update run.</summary>
    Task<UpdateOperationResult> RunManualAsync(CancellationToken cancellationToken = default);

    /// <summary>Runs the complete automatic check/download/apply chain as one continuously locked update run.</summary>
    Task<UpdateOperationResult> RunAutomaticAsync(CancellationToken cancellationToken = default);

    /// <summary>Resets only a verifiably stale updater lock and audits the controlled intervention.</summary>
    Task<UpdateOperationResult> ResetLockAsync(UpdateTriggerKind trigger, CancellationToken cancellationToken = default);

    /// <summary>Reads newest-first persistent history.</summary>
    IReadOnlyList<UpdateHistoryEntry> GetHistory(int limit = 100);
}
