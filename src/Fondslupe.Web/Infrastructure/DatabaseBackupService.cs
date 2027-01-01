using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace Fondslupe.Web.Infrastructure;

/// <summary>Machine-readable result of a database backup export.</summary>
public sealed record DatabaseBackupResult(
    string BackupPath,
    string ManifestPath,
    string Sha256,
    long SizeBytes,
    DateTimeOffset CreatedAtUtc,
    long AppliedMigrations);

/// <summary>Machine-readable result of an isolated restore verification.</summary>
public sealed record DatabaseRestoreResult(
    string RestoredDatabasePath,
    string SourceBackupPath,
    string Sha256,
    long AppliedMigrations,
    bool SourceDatabaseUntouched);

/// <summary>Provides a simple, integrity-checked SQLite export/backup and isolated restore path.</summary>
public sealed class DatabaseBackupService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly DatabaseInitializer _database;
    private readonly IConfiguration _configuration;

    /// <summary>Initializes the backup service.</summary>
    public DatabaseBackupService(DatabaseInitializer database, IConfiguration configuration)
    {
        _database = database;
        _configuration = configuration;
    }

    /// <summary>Gets the operational database path protected by the backup.</summary>
    public string GetDatabasePath() => _database.GetDatabasePath();

    /// <summary>Gets the effective backup directory.</summary>
    public string GetBackupDirectory()
    {
        var configured = _configuration["Fondslupe:BackupDirectory"];
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return Path.GetFullPath(configured);
        }

        return Path.GetFullPath(Path.Combine(_database.GetDataDirectory(), "backups"));
    }

    /// <summary>Creates an online SQLite backup with a manifest containing integrity data.</summary>
    public async Task<DatabaseBackupResult> CreateBackupAsync(CancellationToken cancellationToken = default)
    {
        var backupDirectory = GetBackupDirectory();
        Directory.CreateDirectory(backupDirectory);
        var created = DateTimeOffset.UtcNow;
        var backupPath = Path.Combine(
            backupDirectory,
            $"fondslupe-backup-{created:yyyyMMddHHmmssfff}-{Guid.NewGuid():N}.db");
        var manifestPath = backupPath + ".manifest.json";

        using (var source = _database.OpenConnection())
        using (var destination = new SqliteConnection($"Data Source={backupPath};Pooling=False"))
        {
            await source.OpenAsync(cancellationToken);
            await destination.OpenAsync(cancellationToken);
            source.BackupDatabase(destination);
        }

        var hash = await ComputeSha256Async(backupPath, cancellationToken);
        var size = new FileInfo(backupPath).Length;
        var migrations = _database.GetAppliedMigrationCount();
        var manifest = new
        {
            schemaVersion = "1",
            productName = "Fondslupe",
            createdUtc = created.ToString("O"),
            databaseFileName = Path.GetFileName(backupPath),
            databaseSha256 = hash,
            databaseSizeBytes = size,
            appliedMigrations = migrations,
            restoreIsolation = "restore-only-to-explicit-isolated-target",
        };
        await File.WriteAllTextAsync(manifestPath, JsonSerializer.Serialize(manifest, JsonOptions) + Environment.NewLine, cancellationToken);

        return new DatabaseBackupResult(backupPath, manifestPath, hash, size, created, migrations);
    }

    /// <summary>Validates and restores a backup into an explicitly isolated target database without touching the source database.</summary>
    public async Task<DatabaseRestoreResult> RestoreToIsolatedDatabaseAsync(
        string backupPath,
        string isolatedTargetDatabasePath,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(backupPath) || !File.Exists(backupPath))
        {
            throw new InvalidOperationException("Backup restore failed: the backup file does not exist.");
        }

        if (string.IsNullOrWhiteSpace(isolatedTargetDatabasePath))
        {
            throw new InvalidOperationException("Backup restore failed: an explicit isolated target database path is required.");
        }

        var sourceDatabase = Path.GetFullPath(_database.GetDatabasePath());
        var backupFullPath = Path.GetFullPath(backupPath);
        var targetFullPath = Path.GetFullPath(isolatedTargetDatabasePath);
        if (string.Equals(targetFullPath, sourceDatabase, StringComparison.OrdinalIgnoreCase)
            || string.Equals(targetFullPath, backupFullPath, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Backup restore failed: the target must be an isolated database path and may not overwrite source or backup.");
        }

        if (File.Exists(targetFullPath))
        {
            throw new InvalidOperationException("Backup restore failed: the isolated target database already exists.");
        }

        var expectedHash = await ReadExpectedHashAsync(backupFullPath, cancellationToken);
        var actualHash = await ComputeSha256Async(backupFullPath, cancellationToken);
        if (!string.Equals(expectedHash, actualHash, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Backup restore failed: backup SHA-256 does not match its manifest.");
        }

        var targetDirectory = Path.GetDirectoryName(targetFullPath);
        if (!string.IsNullOrEmpty(targetDirectory))
        {
            Directory.CreateDirectory(targetDirectory);
        }

        File.Copy(backupFullPath, targetFullPath, overwrite: false);
        long migrations;
        using (var connection = new SqliteConnection($"Data Source={targetFullPath};Pooling=False"))
        {
            await connection.OpenAsync(cancellationToken);
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(1) FROM schema_migrations";
            migrations = (long)(await command.ExecuteScalarAsync(cancellationToken) ?? 0L);
        }

        return new DatabaseRestoreResult(targetFullPath, backupFullPath, actualHash, migrations, SourceDatabaseUntouched: true);
    }

    private static async Task<string> ComputeSha256Async(string path, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        var hash = await SHA256.HashDataAsync(stream, cancellationToken);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static async Task<string> ReadExpectedHashAsync(string backupPath, CancellationToken cancellationToken)
    {
        var manifestPath = backupPath + ".manifest.json";
        if (!File.Exists(manifestPath))
        {
            throw new InvalidOperationException("Backup restore failed: the backup integrity manifest is missing.");
        }

        try
        {
            using var document = JsonDocument.Parse(await File.ReadAllTextAsync(manifestPath, cancellationToken));
            if (!document.RootElement.TryGetProperty("databaseSha256", out var property)
                || string.IsNullOrWhiteSpace(property.GetString()))
            {
                throw new InvalidOperationException("Backup restore failed: the backup integrity manifest does not contain a database SHA-256 hash.");
            }

            return property.GetString()!;
        }
        catch (JsonException)
        {
            throw new InvalidOperationException("Backup restore failed: the backup manifest is not valid JSON.");
        }
    }
}
