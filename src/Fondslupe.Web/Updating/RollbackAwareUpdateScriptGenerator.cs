using System.Text;
using System.Text.Json;
using Fondslupe.Web.Infrastructure;
using msTools.Updater;

namespace Fondslupe.Web.Updating;

/// <summary>
/// Generates the Fondslupe installation script used by msTools.Updater. The script keeps the complete
/// previous application directory as a move-aside backup, smoke-tests the new version and restores the
/// previous directory when extraction, replacement, restart or the health probe fails.
/// </summary>
public sealed class RollbackAwareUpdateScriptGenerator : IAutoUpdateScriptGenerator
{
    /// <summary>Name of the orchestration-written database rollback descriptor in the updater workspace.</summary>
    public const string DatabaseRollbackFileName = "pre-update-database-backup.json";

    private readonly IAutoUpdateEnvironment _environment;
    private readonly IAutoUpdatePackageStore _packageStore;
    private readonly string _healthUrl;
    private readonly int _healthProbeAttempts;

    /// <summary>Initializes the rollback-aware script generator.</summary>
    public RollbackAwareUpdateScriptGenerator(
        IAutoUpdateEnvironment environment,
        IAutoUpdatePackageStore packageStore,
        IConfiguration configuration)
    {
        _environment = environment;
        _packageStore = packageStore;
        _healthUrl = ResolveHealthUrl(configuration);
        _healthProbeAttempts = ResolveHealthProbeAttempts(configuration);
    }

    /// <inheritdoc />
    public async Task<string> GenerateAsync(
        AutoUpdatePackageDescriptor package,
        string zipPath,
        AutoUpdateInstallationTarget target,
        CancellationToken ct)
    {
        var isWindows = string.Equals(target.Platform, "windows", StringComparison.OrdinalIgnoreCase);
        var useIis = isWindows && (target.IisHostingModel.HasValue || !string.IsNullOrWhiteSpace(target.AppPoolName));
        if (isWindows)
        {
            if (!useIis && string.IsNullOrWhiteSpace(target.ServiceName) && string.IsNullOrWhiteSpace(target.ExecutablePath))
            {
                throw new InvalidOperationException("A Windows service, executable or IIS hosting target is required; the installation was not started.");
            }
        }
        else if (string.IsNullOrWhiteSpace(target.ServiceName))
        {
            throw new InvalidOperationException("A Linux systemd service target is required; the installation was not started.");
        }

        var scriptPath = _packageStore.ScriptPath(isWindows ? ".ps1" : ".sh");
        var template = LoadTemplate(isWindows ? "Update-Fondslupe.ps1" : "update-fondslupe.sh");
        var databaseRollback = await ReadDatabaseRollbackAsync(ct);
        var applicationRoot = ResolveApplicationRoot(target);
        RequireOutsideApplicationRoot(applicationRoot, _packageStore.RootDirectory, "update workspace");
        RequireOutsideApplicationRoot(applicationRoot, databaseRollback.BackupPath, "database backup");
        RequireOutsideApplicationRoot(applicationRoot, databaseRollback.DatabasePath, "operational database");
        var script = FillTokens(template, package, zipPath, target, isWindows, databaseRollback);
        if (isWindows)
        {
            script = script.Replace("__USE_IIS__", useIis ? "$true" : "$false", StringComparison.Ordinal);
        }

        await File.WriteAllTextAsync(scriptPath, script, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), ct);
        if (!isWindows && OperatingSystem.IsLinux())
        {
            File.SetUnixFileMode(scriptPath, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        return scriptPath;
    }

    private string FillTokens(
        string template,
        AutoUpdatePackageDescriptor package,
        string zipPath,
        AutoUpdateInstallationTarget target,
        bool windows,
        DatabaseRollbackInfo databaseRollback)
        => template
            .Replace("__ZIP_PATH__", EscapeScriptLiteral(zipPath, windows), StringComparison.Ordinal)
            .Replace("__APP_ROOT__", EscapeScriptLiteral(ResolveApplicationRoot(target), windows), StringComparison.Ordinal)
            .Replace("__WORKSPACE_ROOT__", EscapeScriptLiteral(_packageStore.RootDirectory, windows), StringComparison.Ordinal)
            .Replace("__STAGING_DIR__", EscapeScriptLiteral(_packageStore.StagingDirectory, windows), StringComparison.Ordinal)
            .Replace("__LOCK_PATH__", EscapeScriptLiteral(_packageStore.LockPath, windows), StringComparison.Ordinal)
            .Replace("__DESCRIPTOR_PATH__", EscapeScriptLiteral(_packageStore.DescriptorPath, windows), StringComparison.Ordinal)
            .Replace("__FAILED_MARKER_PATH__", EscapeScriptLiteral(_packageStore.FailedMarkerPath, windows), StringComparison.Ordinal)
            .Replace("__LOG_PATH__", EscapeScriptLiteral(_packageStore.LogPath, windows), StringComparison.Ordinal)
            .Replace("__HEALTH_URL__", EscapeScriptLiteral(_healthUrl, windows), StringComparison.Ordinal)
            .Replace("__HEALTH_PROBE_ATTEMPTS__", _healthProbeAttempts.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("__EXPECTED_VERSION__", EscapeScriptLiteral(package.Version, windows), StringComparison.Ordinal)
            .Replace("__SERVICE_NAME__", EscapeScriptLiteral(target.ServiceName ?? string.Empty, windows), StringComparison.Ordinal)
            .Replace("__EXECUTABLE_PATH__", EscapeScriptLiteral(target.ExecutablePath ?? string.Empty, windows), StringComparison.Ordinal)
            .Replace("__BACKEND_PID__", Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("__BACKEND_PATH__", EscapeScriptLiteral(Environment.ProcessPath ?? string.Empty, windows), StringComparison.Ordinal)
            .Replace("__IIS_HOSTING_MODEL__", EscapeScriptLiteral(target.IisHostingModel?.ToString() ?? string.Empty, windows), StringComparison.Ordinal)
            .Replace("__DATABASE_BACKUP_PATH__", EscapeScriptLiteral(databaseRollback.BackupPath, windows), StringComparison.Ordinal)
            .Replace("__DATABASE_PATH__", EscapeScriptLiteral(databaseRollback.DatabasePath, windows), StringComparison.Ordinal)
            .Replace("__DATABASE_BACKUP_SHA256__", EscapeScriptLiteral(databaseRollback.Sha256, windows), StringComparison.Ordinal)
            .Replace("__RESULT_MARKER_PATH__", EscapeScriptLiteral(UpdateInstallationAudit.GetResultMarkerPath(_packageStore.RootDirectory), windows), StringComparison.Ordinal)
            .Replace("__INSTALLATION_ATTEMPT_ID__", EscapeScriptLiteral(databaseRollback.InstallationAttemptId, windows), StringComparison.Ordinal)
            .Replace("__UPDATE_TRIGGER__", EscapeScriptLiteral(databaseRollback.Trigger, windows), StringComparison.Ordinal)
            .Replace("__DATABASE_BACKUP_MANIFEST_PATH__", EscapeScriptLiteral(databaseRollback.BackupManifestPath, windows), StringComparison.Ordinal)
            .Replace("__DATABASE_BACKUP_SIZE_BYTES__", databaseRollback.BackupSizeBytes.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("__DATABASE_BACKUP_APPLIED_MIGRATIONS__", databaseRollback.BackupAppliedMigrations.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("__DATABASE_BACKUP_CREATED_AT_UTC__", EscapeScriptLiteral(databaseRollback.BackupCreatedAtUtc, windows), StringComparison.Ordinal);

    private string ResolveApplicationRoot(AutoUpdateInstallationTarget target)
    {
        if (!string.IsNullOrWhiteSpace(target.IisPhysicalPath)
            && Path.IsPathFullyQualified(target.IisPhysicalPath)
            && Directory.Exists(target.IisPhysicalPath))
        {
            return Path.GetFullPath(target.IisPhysicalPath);
        }

        return _environment.ApplicationDirectory;
    }

    private static void RequireOutsideApplicationRoot(string applicationRoot, string candidatePath, string description)
    {
        var root = Path.GetFullPath(applicationRoot);
        var candidate = Path.GetFullPath(candidatePath);
        var relative = Path.GetRelativePath(root, candidate);
        var inside = string.Equals(relative, ".", StringComparison.Ordinal)
            || (!string.Equals(relative, "..", StringComparison.Ordinal)
                && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                && !relative.StartsWith(".." + Path.AltDirectorySeparatorChar, StringComparison.Ordinal)
                && !Path.IsPathRooted(relative));
        if (inside)
        {
            throw new InvalidOperationException($"The {description} must be outside the application directory for rollback-aware move-aside installation; the installation was not started.");
        }
    }

    private async Task<DatabaseRollbackInfo> ReadDatabaseRollbackAsync(CancellationToken ct)
    {
        var path = Path.Combine(_packageStore.RootDirectory, DatabaseRollbackFileName);
        if (!File.Exists(path))
        {
            throw new InvalidOperationException("The mandatory pre-update database backup descriptor is missing; the installation was not started.");
        }

        try
        {
            using var document = JsonDocument.Parse(await File.ReadAllTextAsync(path, ct));
            var backupPath = document.RootElement.GetProperty("backupPath").GetString();
            var databasePath = document.RootElement.GetProperty("databasePath").GetString();
            var sha256 = document.RootElement.GetProperty("sha256").GetString();
            if (string.IsNullOrWhiteSpace(backupPath) || string.IsNullOrWhiteSpace(databasePath) || !File.Exists(backupPath))
            {
                throw new InvalidOperationException("The mandatory pre-update database backup descriptor is incomplete or references a missing backup.");
            }

            if (string.IsNullOrWhiteSpace(sha256) || sha256.Length != 64 || sha256.Any(c => !Uri.IsHexDigit(c)))
            {
                throw new InvalidOperationException("The mandatory pre-update database backup descriptor does not contain a valid SHA-256 hash.");
            }

            var normalizedSha256 = sha256.ToLowerInvariant();
            var installationAttemptId = "legacy-" + normalizedSha256[..32];
            var trigger = UpdateTriggerKind.Manual.ToString();
            var backupManifestPath = backupPath + ".manifest.json";
            var backupSizeBytes = new FileInfo(backupPath).Length;
            long backupAppliedMigrations = 0;
            var backupCreatedAtUtc = File.GetCreationTimeUtc(backupPath).ToString("O");
            if (document.RootElement.TryGetProperty("audit", out var audit)
                && audit.ValueKind == JsonValueKind.Object)
            {
                if (audit.TryGetProperty("installationAttemptId", out var attemptProperty)
                    && !string.IsNullOrWhiteSpace(attemptProperty.GetString()))
                {
                    installationAttemptId = attemptProperty.GetString()!;
                }

                if (audit.TryGetProperty("trigger", out var triggerProperty)
                    && Enum.TryParse<UpdateTriggerKind>(triggerProperty.GetString(), out var parsedTrigger))
                {
                    trigger = parsedTrigger.ToString();
                }

                if (audit.TryGetProperty("backup", out var auditBackup)
                    && auditBackup.ValueKind == JsonValueKind.Object)
                {
                    backupManifestPath = auditBackup.TryGetProperty("manifestPath", out var manifestProperty)
                        && !string.IsNullOrWhiteSpace(manifestProperty.GetString())
                        ? manifestProperty.GetString()!
                        : backupManifestPath;
                    backupSizeBytes = auditBackup.TryGetProperty("sizeBytes", out var sizeProperty)
                        && sizeProperty.TryGetInt64(out var parsedSize)
                        ? parsedSize
                        : backupSizeBytes;
                    backupAppliedMigrations = auditBackup.TryGetProperty("appliedMigrations", out var migrationsProperty)
                        && migrationsProperty.TryGetInt64(out var parsedMigrations)
                        ? parsedMigrations
                        : backupAppliedMigrations;
                    backupCreatedAtUtc = auditBackup.TryGetProperty("createdAtUtc", out var createdProperty)
                        && !string.IsNullOrWhiteSpace(createdProperty.GetString())
                        ? createdProperty.GetString()!
                        : backupCreatedAtUtc;
                }
            }

            return new DatabaseRollbackInfo(
                backupPath,
                databasePath,
                normalizedSha256,
                installationAttemptId,
                trigger,
                backupManifestPath,
                backupSizeBytes,
                backupAppliedMigrations,
                backupCreatedAtUtc);
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException("The mandatory pre-update database backup descriptor is not valid JSON.", ex);
        }
    }

    private sealed record DatabaseRollbackInfo(
        string BackupPath,
        string DatabasePath,
        string Sha256,
        string InstallationAttemptId,
        string Trigger,
        string BackupManifestPath,
        long BackupSizeBytes,
        long BackupAppliedMigrations,
        string BackupCreatedAtUtc);

    private static string LoadTemplate(string fileName)
    {
        var assembly = typeof(RollbackAwareUpdateScriptGenerator).Assembly;
        var resourceName = assembly.GetManifestResourceNames()
            .SingleOrDefault(name => name.EndsWith(".Scripts." + fileName, StringComparison.Ordinal));
        if (resourceName is null)
        {
            throw new InvalidOperationException($"Embedded rollback update script template '{fileName}' is missing.");
        }

        using var stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded rollback update script template '{fileName}' cannot be opened.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static string EscapeScriptLiteral(string value, bool windows)
        => windows
            ? value.Replace("'", "''", StringComparison.Ordinal)
            : value.Replace("'", "'\\''", StringComparison.Ordinal);

    private static int ResolveHealthProbeAttempts(IConfiguration configuration)
    {
        var value = configuration["Fondslupe:Update:HealthProbeAttempts"];
        if (string.IsNullOrWhiteSpace(value))
        {
            return 30;
        }

        if (!int.TryParse(value, out var attempts) || attempts < 1 || attempts > 30)
        {
            throw new InvalidOperationException("Invalid Fondslupe:Update:HealthProbeAttempts. Allowed range is 1 through 30 attempts.");
        }

        return attempts;
    }

    private static string ResolveHealthUrl(IConfiguration configuration)
    {
        var configured = configuration["Fondslupe:Update:HealthUrl"];
        if (!string.IsNullOrWhiteSpace(configured))
        {
            if (!Uri.TryCreate(configured, UriKind.Absolute, out var uri)
                || uri.Scheme is not ("http" or "https"))
            {
                throw new InvalidOperationException("Invalid Fondslupe:Update:HealthUrl. Use an absolute http(s) URL, for example http://127.0.0.1:5080/health.");
            }

            return uri.ToString();
        }

        var portValue = configuration["Fondslupe:Port"];
        var port = int.TryParse(portValue, out var parsed) && parsed > 0 && parsed < 65536 ? parsed : NetworkBinding.DefaultPort;
        return $"http://127.0.0.1:{port}/health";
    }
}
