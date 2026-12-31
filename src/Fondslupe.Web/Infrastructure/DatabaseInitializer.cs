using Microsoft.Data.Sqlite;

namespace Fondslupe.Web.Infrastructure;

/// <summary>
/// Initializes and migrates the SQLite operational database in an idempotent,
/// append-only fashion. Every migration runs inside its own transaction so an
/// aborted first start never leaves a half-applied migration behind.
/// </summary>
public sealed class DatabaseInitializer
{
    private readonly IConfiguration _configuration;
    private readonly IWebHostEnvironment _environment;
    private readonly ILogger<DatabaseInitializer> _logger;

    /// <summary>Initializes a new instance of the <see cref="DatabaseInitializer"/> class.</summary>
    public DatabaseInitializer(IConfiguration configuration, IWebHostEnvironment environment, ILogger<DatabaseInitializer> logger)
    {
        _configuration = configuration;
        _environment = environment;
        _logger = logger;
    }

    /// <summary>Gets the effective data directory (configuration or default below the content root).</summary>
    public string GetDataDirectory()
    {
        return FondslupePaths.ResolveDataDirectory(_configuration, _environment.ContentRootPath);
    }

    /// <summary>Gets the full path of the SQLite database file.</summary>
    public string GetDatabasePath() => Path.Combine(GetDataDirectory(), "fondslupe.db");

    /// <summary>
    /// Creates the data directory and database if needed and applies all pending migrations.
    /// Throws an <see cref="InvalidOperationException"/> with an actionable message when the
    /// data directory is not writable.
    /// </summary>
    public void Initialize()
    {
        var directory = GetDataDirectory();
        try
        {
            Directory.CreateDirectory(directory);
            var probe = Path.Combine(directory, ".write-probe-" + Guid.NewGuid().ToString("N"));
            File.WriteAllText(probe, "probe");
            File.Delete(probe);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException(
                $"The configured data directory '{directory}' is not writable. " +
                "Configure a writable directory via 'Fondslupe:DataDirectory' or the 'FONDSLUPE_DATA_DIRECTORY' environment variable.",
                ex);
        }

        using var connection = OpenConnection();
        connection.Open();
        ApplyMigrations(connection);
    }

    /// <summary>Opens a new connection to the operational database.</summary>
    public SqliteConnection OpenConnection()
    {
        return new SqliteConnection($"Data Source={GetDatabasePath()};Pooling=False");
    }

    private void ApplyMigrations(SqliteConnection connection)
    {
        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                CREATE TABLE IF NOT EXISTS schema_migrations (
                    id INTEGER PRIMARY KEY,
                    name TEXT NOT NULL,
                    applied_utc TEXT NOT NULL
                );
                """;
            command.ExecuteNonQuery();
        }

        var migrations = new List<(int Id, string Name, string Sql)>
        {
            (1, "0001-operational-baseline", """
                CREATE TABLE IF NOT EXISTS operational_meta (
                    key TEXT PRIMARY KEY,
                    value TEXT NOT NULL
                );
                """),
            (2, "0002-update-orchestration", """
                CREATE TABLE IF NOT EXISTS update_settings (
                    key TEXT PRIMARY KEY,
                    value TEXT NOT NULL,
                    updated_utc TEXT NOT NULL
                );

                CREATE TABLE IF NOT EXISTS update_history (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    occurred_utc TEXT NOT NULL,
                    trigger_kind TEXT NOT NULL,
                    operation TEXT NOT NULL,
                    outcome TEXT NOT NULL,
                    state TEXT NOT NULL,
                    library_result_code TEXT NOT NULL,
                    application_error_code TEXT NULL,
                    message TEXT NOT NULL,
                    available_version TEXT NULL,
                    details_json TEXT NULL
                );

                CREATE INDEX IF NOT EXISTS ix_update_history_occurred ON update_history (occurred_utc);
                CREATE INDEX IF NOT EXISTS ix_update_history_trigger_operation ON update_history (trigger_kind, operation, occurred_utc);
                """),
            (3, "0003-client-security", """
                CREATE TABLE IF NOT EXISTS clients (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    name TEXT NOT NULL UNIQUE COLLATE NOCASE,
                    token_hash TEXT NOT NULL UNIQUE,
                    status TEXT NOT NULL,
                    created_utc TEXT NOT NULL,
                    rotated_utc TEXT NULL,
                    revoked_utc TEXT NULL,
                    deleted_utc TEXT NULL,
                    last_used_utc TEXT NULL
                );

                CREATE TABLE IF NOT EXISTS client_scopes (
                    client_id INTEGER NOT NULL REFERENCES clients(id) ON DELETE CASCADE,
                    scope TEXT NOT NULL,
                    granted_utc TEXT NOT NULL,
                    PRIMARY KEY (client_id, scope)
                );

                CREATE TABLE IF NOT EXISTS client_ip_rules (
                    client_id INTEGER NOT NULL REFERENCES clients(id) ON DELETE CASCADE,
                    rule TEXT NOT NULL,
                    created_utc TEXT NOT NULL,
                    PRIMARY KEY (client_id, rule)
                );

                CREATE TABLE IF NOT EXISTS client_audit_events (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    occurred_utc TEXT NOT NULL,
                    surface TEXT NOT NULL,
                    endpoint TEXT NOT NULL,
                    client_id INTEGER NULL,
                    client_name TEXT NULL,
                    required_scope TEXT NULL,
                    outcome TEXT NOT NULL,
                    reason TEXT NULL,
                    remote_ip TEXT NULL
                );

                CREATE INDEX IF NOT EXISTS ix_client_audit_events_occurred ON client_audit_events (occurred_utc);
                CREATE INDEX IF NOT EXISTS ix_client_audit_events_client ON client_audit_events (client_id, occurred_utc);
                CREATE INDEX IF NOT EXISTS ix_clients_status ON clients (status);
                """),
        };

        foreach (var migration in migrations)
        {
            using var transaction = connection.BeginTransaction();
            using var exists = connection.CreateCommand();
            exists.Transaction = transaction;
            exists.CommandText = "SELECT COUNT(1) FROM schema_migrations WHERE id = $id";
            exists.Parameters.AddWithValue("$id", migration.Id);
            var alreadyApplied = (long)(exists.ExecuteScalar() ?? 0L) > 0;
            if (alreadyApplied)
            {
                transaction.Commit();
                continue;
            }

            using (var apply = connection.CreateCommand())
            {
                apply.Transaction = transaction;
                apply.CommandText = migration.Sql;
                apply.ExecuteNonQuery();
            }

            using (var record = connection.CreateCommand())
            {
                record.Transaction = transaction;
                record.CommandText = "INSERT INTO schema_migrations (id, name, applied_utc) VALUES ($id, $name, $utc)";
                record.Parameters.AddWithValue("$id", migration.Id);
                record.Parameters.AddWithValue("$name", migration.Name);
                record.Parameters.AddWithValue("$utc", DateTimeOffset.UtcNow.ToString("O"));
                record.ExecuteNonQuery();
            }

            transaction.Commit();
            _logger.LogInformation("Applied database migration {MigrationId} ({MigrationName}).", migration.Id, migration.Name);
        }
    }

    /// <summary>Returns the number of applied migrations, or -1 when the database cannot be read.</summary>
    public long GetAppliedMigrationCount()
    {
        try
        {
            using var connection = OpenConnection();
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(1) FROM schema_migrations";
            return (long)(command.ExecuteScalar() ?? 0L);
        }
        catch (SqliteException)
        {
            return -1;
        }
    }
}
