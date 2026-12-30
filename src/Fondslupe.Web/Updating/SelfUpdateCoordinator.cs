namespace Fondslupe.Web.Updating;

/// <summary>Coordinates one automatic impulse through the same orchestration boundary as manual control.</summary>
public sealed class SelfUpdateCoordinator
{
    private readonly IUpdateOrchestration _orchestration;
    private readonly UpdateHistoryStore _history;
    private readonly UpdateSettingsSnapshot _settings;
    private DateTimeOffset? _lastAttemptUtc;

    /// <summary>Initializes the coordinator.</summary>
    public SelfUpdateCoordinator(IUpdateOrchestration orchestration, UpdateHistoryStore history, UpdateSettingsSnapshot settings)
    {
        _orchestration = orchestration;
        _history = history;
        _settings = settings;
    }

    /// <summary>Evaluates the schedule and runs at most one automatic orchestration pass.</summary>
    public async Task<bool> EvaluateAndRunAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken = default)
    {
        _lastAttemptUtc ??= _history.GetLastAutomaticRunAttemptUtc();
        if (!SelfUpdateScheduleEvaluator.IsDue(nowUtc, _lastAttemptUtc, _settings))
        {
            return false;
        }

        // Mark the attempt before executing. Even a failing run must not turn into an immediate retry loop.
        _lastAttemptUtc = nowUtc;
        var check = await _orchestration.CheckAsync(UpdateTriggerKind.Automatic, cancellationToken);
        if (!string.Equals(check.State, "UpdateAvailable", StringComparison.Ordinal))
        {
            return true;
        }

        var download = await _orchestration.DownloadAsync(UpdateTriggerKind.Automatic, cancellationToken);
        if (!string.Equals(download.State, "ReadyToInstall", StringComparison.Ordinal))
        {
            return true;
        }

        await _orchestration.ApplyAsync(UpdateTriggerKind.Automatic, cancellationToken);
        return true;
    }
}
