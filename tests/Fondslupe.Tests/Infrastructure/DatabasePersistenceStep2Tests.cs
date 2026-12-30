using Microsoft.Data.Sqlite;

namespace Fondslupe.Tests.Infrastructure;

public sealed class DatabasePersistenceStep2Tests : TempDirectoryTest
{
    [Fact]
    public void Migration2_CreatesUpdateSettingsAndAppendOnlyHistoryTables()
    {
        var directory = Path.Combine(TempRoot, "migration");
        var initializer = TestDatabase.CreateInitializer(directory);

        initializer.Initialize();

        using var connection = initializer.OpenConnection();
        connection.Open();
        foreach (var table in new[] { "update_settings", "update_history" })
        {
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(1) FROM sqlite_master WHERE type = 'table' AND name = $name";
            command.Parameters.AddWithValue("$name", table);
            Assert.Equal(1L, command.ExecuteScalar());
        }

        Assert.True(initializer.GetAppliedMigrationCount() >= 2);
    }

    [Fact]
    public void RepeatedInitialize_AfterProcessLikeRecreation_PreservesOperationalDataAndMigrationCount()
    {
        var directory = Path.Combine(TempRoot, "restart");
        var first = TestDatabase.CreateInitializer(directory);
        first.Initialize();
        using (var connection = first.OpenConnection())
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "INSERT INTO operational_meta (key, value) VALUES ('restart-sentinel', 'kept')";
            command.ExecuteNonQuery();
        }
        var firstCount = first.GetAppliedMigrationCount();

        var second = TestDatabase.CreateInitializer(directory);
        second.Initialize();
        var secondCount = second.GetAppliedMigrationCount();

        Assert.Equal(firstCount, secondCount);
        using var verify = new SqliteConnection($"Data Source={second.GetDatabasePath()};Pooling=False");
        verify.Open();
        using var query = verify.CreateCommand();
        query.CommandText = "SELECT value FROM operational_meta WHERE key = 'restart-sentinel'";
        Assert.Equal("kept", query.ExecuteScalar());
    }
}
