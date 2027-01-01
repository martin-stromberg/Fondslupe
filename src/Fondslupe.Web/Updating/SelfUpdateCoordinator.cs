namespace Fondslupe.Web.Updating;

/// <summary>Coordinates one automatic impulse through the same orchestration boundary as manual control.</summary>
public sealed class SelfUpdateCoordinator
{
    private readonly IUpdateOrchestration _orchestration;
    private readonly UpdateHistoryStore _history;
    private readonly UpdateSettingsSnapshot _settings;
    private readonly UpdateInstallationReconciler? _installationReconciler;
    private DateTimeOffset? _lastAttemptUtc;

    /// <summary>Initializes the coordinator.</summary>
    public SelfUpdateCoordinator(
        IUpdateOrchestration orchestration,
        UpdateHistoryStore history,
        UpdateSettingsSnapshot settings,
        UpdateInstallationReconciler? installationReconciler = null)
    {
        _orchestration = orchestration;
        _history = history;
        _settings = settings;
        _installationReconciler = installationReconciler;
    }

    /// <summary>Evaluates the schedule and runs at most one automatic orchestration pass.</summary>
    public async Task<bool> EvaluateAndRunAsync(DateTimeOffset nowUtc, CancellationToken cancellationToken = default)
    {
        if (_installationReconciler is not null
            && await _installationReconciler.GetBlockingReasonAsync(cancellationToken) is not null)
        {
            // A fresh cross-process installation lock or an unreconciled installer result is not an automatic
            // impulse. In particular it must not consume the retry throttle or start a parallel update chain.
            return false;
        }

        _lastAttemptUtc ??= _history.GetLastAutomaticRunAttemptUtc();
        if (!SelfUpdateScheduleEvaluator.IsDue(nowUtc, _lastAttemptUtc, _settings))
        {
            return false;
        }

        // Mark the attempt before executing. Even a failing run must not turn into an immediate retry loop.
        // The complete chain remains one continuously locked orchestration run; manual operations entering any
        // step boundary are rejected by the same application lock instead of interfering with the run.
        _lastAttemptUtc = nowUtc;
        await _orchestration.RunAutomaticAsync(cancellationToken);
        return true;
    }
}
