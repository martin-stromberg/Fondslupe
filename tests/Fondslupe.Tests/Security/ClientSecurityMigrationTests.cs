using Microsoft.Data.Sqlite;

namespace Fondslupe.Tests.Security;

public sealed class ClientSecurityMigrationTests : TempDirectoryTest
{
    [Fact]
    public void Migration0003_CreatesClientSecurityTablesAndKeepsMigrationIdempotent()
    {
        var initializer = TestDatabase.CreateInitializer(TempRoot);
        initializer.Initialize();
        var countAfterFirst = initializer.GetAppliedMigrationCount();
        initializer.Initialize();

        Assert.Equal(countAfterFirst, initializer.GetAppliedMigrationCount());
        using var connection = new SqliteConnection($"Data Source={initializer.GetDatabasePath()};Pooling=False");
        connection.Open();
        foreach (var table in new[] { "clients", "client_scopes", "client_ip_rules", "client_audit_events" })
        {
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(1) FROM sqlite_master WHERE type = 'table' AND name = $table";
            command.Parameters.AddWithValue("$table", table);
            Assert.Equal(1L, (long)command.ExecuteScalar()!);
        }

        using var clientColumns = connection.CreateCommand();
        clientColumns.CommandText = "PRAGMA table_info(clients)";
        using var reader = clientColumns.ExecuteReader();
        var columns = new List<string>();
        while (reader.Read())
        {
            columns.Add(reader.GetString(1));
        }

        Assert.Contains("token_hash", columns);
        Assert.Contains("status", columns);
        Assert.Contains("last_used_utc", columns);
        Assert.DoesNotContain("token", columns.Where(column => column != "token_hash"));
    }
}
