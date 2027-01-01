using System.Globalization;

namespace Fondslupe.Web.Updating;

/// <summary>Deterministic evaluator for the configurable automatic self-update impulse.</summary>
public static class SelfUpdateScheduleEvaluator
{
    /// <summary>
    /// Returns true exactly when a configured impulse is due. A daily schedule is evaluated against
    /// UTC; attempts are not repeated immediately after a failure because the attempt timestamp is
    /// recorded before the orchestration result is known.
    /// </summary>
    public static bool IsDue(
        DateTimeOffset nowUtc,
        DateTimeOffset? lastAutomaticAttemptUtc,
        UpdateSettingsSnapshot settings)
    {
        if (!settings.SelfUpdateEnabled)
        {
            return false;
        }

        if (settings.ScheduledTimeUtc.Length > 0)
        {
            var scheduled = TimeOnly.ParseExact(settings.ScheduledTimeUtc, "HH:mm", CultureInfo.InvariantCulture);
            var todayImpulse = new DateTimeOffset(nowUtc.Year, nowUtc.Month, nowUtc.Day, scheduled.Hour, scheduled.Minute, 0, TimeSpan.Zero);
            return nowUtc >= todayImpulse
                && (!lastAutomaticAttemptUtc.HasValue || lastAutomaticAttemptUtc.Value < todayImpulse);
        }

        var interval = TimeSpan.FromMinutes(settings.CheckIntervalMinutes);
        return !lastAutomaticAttemptUtc.HasValue || nowUtc - lastAutomaticAttemptUtc.Value >= interval;
    }
}
