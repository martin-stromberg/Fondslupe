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
    /// <param name="configuration">The application configuration containing the Fondslupe update section.</param>
    /// <param name="dataDirectory">The effective operational data directory used to resolve relative update paths.</param>
    /// <returns>The immutable effective update settings snapshot.</returns>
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

    /// <summary>
    /// Ensures that an enabled self-update cannot move its own live data, backup or updater workspace away
    /// together with the application directory. Move-aside installation requires these operational paths outside
    /// the application root; development mode with self-update disabled is unaffected.
    /// </summary>
    /// <param name="settings">The previously loaded effective update settings.</param>
    /// <param name="configuration">The application configuration containing the optional backup directory override.</param>
    /// <param name="dataDirectory">The effective operational data directory.</param>
    /// <param name="applicationDirectory">The physical application directory that will be moved aside during updates.</param>
    public static void ValidateSelfUpdatePaths(
        UpdateSettingsSnapshot settings,
        IConfiguration configuration,
        string dataDirectory,
        string applicationDirectory)
    {
        if (!settings.SelfUpdateEnabled)
        {
            return;
        }

        var backupDirectory = configuration["Fondslupe:BackupDirectory"];
        if (string.IsNullOrWhiteSpace(backupDirectory))
        {
            backupDirectory = Path.Combine(dataDirectory, "backups");
        }

        RequireOutsideApplicationRoot("Fondslupe:DataDirectory", dataDirectory, applicationDirectory);
        RequireOutsideApplicationRoot("Fondslupe:BackupDirectory", backupDirectory, applicationDirectory);
        RequireOutsideApplicationRoot("Fondslupe:Update:WorkspaceDirectory", settings.WorkspaceDirectory, applicationDirectory);
    }

    private static void RequireOutsideApplicationRoot(string settingName, string candidatePath, string applicationDirectory)
    {
        var candidate = Path.GetFullPath(candidatePath);
        var applicationRoot = Path.GetFullPath(applicationDirectory);
        var relative = Path.GetRelativePath(applicationRoot, candidate);
        var inside = string.Equals(relative, ".", StringComparison.Ordinal)
            || (!string.Equals(relative, "..", StringComparison.Ordinal)
                && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                && !relative.StartsWith(".." + Path.AltDirectorySeparatorChar, StringComparison.Ordinal)
                && !Path.IsPathRooted(relative));
        if (inside)
        {
            throw new InvalidOperationException(
                $"Invalid self-update layout: '{settingName}' must resolve outside the application directory because rollback-aware updates move the complete application directory aside.");
        }
    }
}
