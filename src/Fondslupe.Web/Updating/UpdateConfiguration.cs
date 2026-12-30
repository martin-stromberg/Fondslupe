using System.Globalization;

namespace Fondslupe.Web.Updating;

/// <summary>Loads and validates the application-owned update configuration boundary.</summary>
public static class UpdateConfiguration
{
    /// <summary>The only permitted GitHub repository owner for production release checks.</summary>
    public const string ExpectedRepositoryOwner = "martin-stromberg";

    /// <summary>The only permitted GitHub repository for production release checks.</summary>
    public const string ExpectedRepositoryName = "Fondslupe";

    /// <summary>Loads and validates effective update settings from configuration.</summary>
    public static UpdateSettingsSnapshot Load(IConfiguration configuration, string dataDirectory)
    {
        var owner = configuration["Fondslupe:Update:RepositoryOwner"];
        if (string.IsNullOrWhiteSpace(owner))
        {
            owner = ExpectedRepositoryOwner;
        }

        var repository = configuration["Fondslupe:Update:RepositoryName"];
        if (string.IsNullOrWhiteSpace(repository))
        {
            repository = ExpectedRepositoryName;
        }

        if (!string.Equals(owner, ExpectedRepositoryOwner, StringComparison.Ordinal)
            || !string.Equals(repository, ExpectedRepositoryName, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "Invalid update release source: Fondslupe updates must be checked exclusively against GitHub Releases of the canonical Fondslupe repository.");
        }

        var channel = configuration["Fondslupe:Update:Channel"];
        if (string.IsNullOrWhiteSpace(channel))
        {
            channel = "prerelease";
        }

        channel = channel.Trim().ToLowerInvariant();
        if (channel is not ("prerelease" or "stable"))
        {
            throw new InvalidOperationException("Invalid update channel. Allowed values are 'prerelease' and 'stable'.");
        }

        var intervalText = configuration["Fondslupe:Update:CheckIntervalMinutes"];
        var interval = 360;
        if (!string.IsNullOrWhiteSpace(intervalText)
            && (!int.TryParse(intervalText, NumberStyles.None, CultureInfo.InvariantCulture, out interval) || interval < 1 || interval > 1440))
        {
            throw new InvalidOperationException("Invalid update check interval. Allowed range is 1 through 1440 minutes.");
        }

        var scheduledTime = configuration["Fondslupe:Update:ScheduledTimeUtc"];
        if (scheduledTime is null)
        {
            scheduledTime = "02:30";
        }

        scheduledTime = scheduledTime.Trim();
        if (scheduledTime.Length > 0
            && !TimeOnly.TryParseExact(scheduledTime, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
        {
            throw new InvalidOperationException("Invalid update schedule. Use HH:mm in UTC, for example 02:30, or an empty value for interval-based scheduling.");
        }

        var workspace = configuration["Fondslupe:Update:WorkspaceDirectory"];
        if (string.IsNullOrWhiteSpace(workspace))
        {
            workspace = Path.Combine(dataDirectory, "update");
        }
        else if (!Path.IsPathRooted(workspace))
        {
            workspace = Path.Combine(dataDirectory, workspace);
        }

        var enabled = bool.TryParse(configuration["Fondslupe:Update:SelfUpdateEnabled"], out var parsedEnabled) && parsedEnabled;

        return new UpdateSettingsSnapshot(
            enabled,
            interval,
            scheduledTime,
            channel,
            string.Equals(channel, "prerelease", StringComparison.Ordinal),
            owner,
            repository,
            Path.GetFullPath(workspace));
    }
}
