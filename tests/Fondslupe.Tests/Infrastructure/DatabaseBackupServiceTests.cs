using System.Security.Cryptography;
using System.Text.Json;
using Fondslupe.Web.Infrastructure;
using Microsoft.Data.Sqlite;

namespace Fondslupe.Tests.Infrastructure;

public sealed class DatabaseBackupServiceTests : TempDirectoryTest
{
    private (DatabaseInitializer Database, DatabaseBackupService Backups) CreateServices(string name)
    {
        var dataDirectory = Path.Combine(TempRoot, name, "data");
        var configuration = TestDatabase.CreateConfiguration(dataDirectory, new Dictionary<string, string?>
        {
            ["Fondslupe:BackupDirectory"] = Path.Combine(TempRoot, name, "backups"),
        });
        var database = TestDatabase.CreateInitializer(dataDirectory);
        database.Initialize();
        return (database, new DatabaseBackupService(database, configuration));
    }

    [Fact]
    public async Task CreateBackup_ProducesReadableDatabaseAndIntegrityManifest()
    {
        var (database, backups) = CreateServices("create");
        database.Initialize();

        var result = await backups.CreateBackupAsync();

        Assert.True(File.Exists(result.BackupPath));
        Assert.True(File.Exists(result.ManifestPath));
        Assert.Equal(new FileInfo(result.BackupPath).Length, result.SizeBytes);
        using var manifest = JsonDocument.Parse(await File.ReadAllTextAsync(result.ManifestPath));
        Assert.Equal("1", manifest.RootElement.GetProperty("schemaVersion").GetString());
        Assert.Equal(result.Sha256, manifest.RootElement.GetProperty("databaseSha256").GetString());
        Assert.Equal(result.SizeBytes, manifest.RootElement.GetProperty("databaseSizeBytes").GetInt64());
        Assert.True(manifest.RootElement.GetProperty("appliedMigrations").GetInt64() >= 2);
    }

    [Fact]
    public async Task RestoreToIsolatedDatabase_RestoresContentWithoutChangingSourceOrBackup()
    {
        var (database, backups) = CreateServices("restore");
        using (var connection = database.OpenConnection())
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "INSERT INTO operational_meta (key, value) VALUES ('sentinel', 'restored-value')";
            command.ExecuteNonQuery();
        }

        var sourceBytesBefore = await File.ReadAllBytesAsync(database.GetDatabasePath());
        var backup = await backups.CreateBackupAsync();
        var backupBytesBefore = await File.ReadAllBytesAsync(backup.BackupPath);
        var target = Path.Combine(TempRoot, "restore", "isolated", "restored.db");

        var restored = await backups.RestoreToIsolatedDatabaseAsync(backup.BackupPath, target);

        Assert.True(File.Exists(target));
        Assert.Equal(backup.Sha256, restored.Sha256);
        Assert.Equal(backupBytesBefore, await File.ReadAllBytesAsync(backup.BackupPath));
        Assert.Equal(sourceBytesBefore, await File.ReadAllBytesAsync(database.GetDatabasePath()));
        using var verify = new SqliteConnection($"Data Source={target};Pooling=False");
        verify.Open();
        using var query = verify.CreateCommand();
        query.CommandText = "SELECT value FROM operational_meta WHERE key = 'sentinel'";
        Assert.Equal("restored-value", query.ExecuteScalar());
    }

    [Fact]
    public async Task RestoreToIsolatedDatabase_RejectsSourceBackupOrExistingTargetOverwrite()
    {
        var (database, backups) = CreateServices("reject-overwrite");
        var backup = await backups.CreateBackupAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => backups.RestoreToIsolatedDatabaseAsync(backup.BackupPath, database.GetDatabasePath()));
        await Assert.ThrowsAsync<InvalidOperationException>(() => backups.RestoreToIsolatedDatabaseAsync(backup.BackupPath, backup.BackupPath));

        var existing = Path.Combine(TempRoot, "reject-overwrite", "existing.db");
        Directory.CreateDirectory(Path.GetDirectoryName(existing)!);
        await File.WriteAllTextAsync(existing, "occupied");
        await Assert.ThrowsAsync<InvalidOperationException>(() => backups.RestoreToIsolatedDatabaseAsync(backup.BackupPath, existing));
    }

    [Fact]
    public async Task RestoreToIsolatedDatabase_RejectsManipulatedBackupHash()
    {
        var (_, backups) = CreateServices("hash");
        var backup = await backups.CreateBackupAsync();
        await File.AppendAllTextAsync(backup.BackupPath, "corruption");

        var target = Path.Combine(TempRoot, "hash", "isolated.db");
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => backups.RestoreToIsolatedDatabaseAsync(backup.BackupPath, target));

        Assert.Contains("SHA-256", exception.Message);
        Assert.False(File.Exists(target));
    }

    [Fact]
    public async Task RestoreToIsolatedDatabase_RejectsMissingIntegrityManifest()
    {
        var (_, backups) = CreateServices("missing-manifest");
        var backup = await backups.CreateBackupAsync();
        File.Delete(backup.ManifestPath);

        var target = Path.Combine(TempRoot, "missing-manifest", "isolated.db");
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => backups.RestoreToIsolatedDatabaseAsync(backup.BackupPath, target));

        Assert.Contains("manifest", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(File.Exists(target));
    }

    [Fact]
    public async Task RestoreToIsolatedDatabase_RejectsManifestWithoutHash()
    {
        var (_, backups) = CreateServices("hashless-manifest");
        var backup = await backups.CreateBackupAsync();
        await File.WriteAllTextAsync(backup.ManifestPath, "{ \"schemaVersion\": \"1\" }");

        var target = Path.Combine(TempRoot, "hashless-manifest", "isolated.db");
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => backups.RestoreToIsolatedDatabaseAsync(backup.BackupPath, target));

        Assert.Contains("SHA-256", exception.Message);
        Assert.False(File.Exists(target));
    }

    [Fact]
    public async Task CreateBackup_ThenControlledDeleteTest_LeavesBackupUnchanged()
    {
        var (database, backups) = CreateServices("stable-backup");
        var backup = await backups.CreateBackupAsync();
        var before = await File.ReadAllBytesAsync(backup.BackupPath);

        using (var connection = database.OpenConnection())
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "DELETE FROM operational_meta";
            command.ExecuteNonQuery();
        }

        Assert.Equal(before, await File.ReadAllBytesAsync(backup.BackupPath));
        Assert.Equal(backup.Sha256, Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(backup.BackupPath))).ToLowerInvariant());
    }
}
