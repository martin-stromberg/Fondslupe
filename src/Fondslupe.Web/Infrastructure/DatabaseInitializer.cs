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

        // Write-ahead logging is a persistent property of the database file: once enabled, every
        // later connection benefits. In WAL mode readers never block behind the single writer and
        // the writer is not blocked by readers, which removes most of the reader/writer lock
        // contention the lazy-retrieval worker and concurrent API reads would otherwise create.
        // The busy timeout itself stays at the Microsoft.Data.Sqlite default of 30 seconds; short
        // residual write/write collisions are absorbed there and longer saturation is handled
        // transiently by the worker instead of stopping the host.
        using (var wal = connection.CreateCommand())
        {
            wal.CommandText = "PRAGMA journal_mode=WAL;";
            wal.ExecuteScalar();
        }
    }

    /// <summary>
    /// Opens a new connection to the operational database. The busy timeout is applied by
    /// Microsoft.Data.Sqlite through the default-timeout keyword: short write/write collisions are
    /// absorbed inside the database layer instead of surfacing as errors. Thirty seconds matches the
    /// observed operational behavior and remains the default; it is configurable mainly so bounded
    /// tests and unusual host environments can deliberately shorten or lengthen the waiting budget.
    /// Longer-lasting saturation is not papered over here — it surfaces transiently and is handled
    /// resiliently by the worker.
    /// </summary>
    public SqliteConnection OpenConnection()
    {
        var busyTimeoutSeconds = 30;
        if (int.TryParse(_configuration["Fondslupe:DatabaseBusyTimeoutSeconds"], out var configured))
        {
            busyTimeoutSeconds = Math.Clamp(configured, 1, 600);
        }

        return new SqliteConnection($"Data Source={GetDatabasePath()};Pooling=False;Foreign Keys=True;Default Timeout={busyTimeoutSeconds}");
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
            (4, "0004-snapshot-core", """
                CREATE TABLE IF NOT EXISTS issuers (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    issuer_key TEXT NOT NULL UNIQUE COLLATE NOCASE,
                    display_name TEXT NOT NULL,
                    support_state TEXT NOT NULL CHECK (support_state IN ('unknown', 'supported', 'unsupported')),
                    created_utc TEXT NOT NULL,
                    updated_utc TEXT NOT NULL
                );

                CREATE TABLE IF NOT EXISTS funds (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    isin TEXT NOT NULL UNIQUE COLLATE NOCASE,
                    issuer_id INTEGER NULL REFERENCES issuers(id),
                    support_state TEXT NOT NULL CHECK (support_state IN ('pending', 'unsupported')),
                    created_utc TEXT NOT NULL,
                    unsupported_utc TEXT NULL,
                    unsupported_reason TEXT NULL
                );

                CREATE TABLE IF NOT EXISTS fund_snapshots (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    fund_id INTEGER NOT NULL REFERENCES funds(id),
                    issuer_reference_date TEXT NOT NULL,
                    retrieved_utc TEXT NOT NULL,
                    imported_utc TEXT NOT NULL,
                    source_key TEXT NOT NULL,
                    source_url TEXT NOT NULL,
                    coverage_kind TEXT NOT NULL CHECK (coverage_kind IN ('full', 'partial')),
                    coverage_profile TEXT NOT NULL,
                    content_hash TEXT NOT NULL,
                    position_count INTEGER NOT NULL CHECK (position_count > 0),
                    CHECK (
                        (coverage_kind = 'full' AND coverage_profile = 'full')
                        OR (coverage_kind = 'partial' AND length(trim(coverage_profile)) > 0 AND lower(trim(coverage_profile)) <> 'full')
                    ),
                    UNIQUE (fund_id, source_key, coverage_kind, coverage_profile, issuer_reference_date, content_hash)
                );

                CREATE TABLE IF NOT EXISTS snapshot_positions (
                    snapshot_id INTEGER NOT NULL REFERENCES fund_snapshots(id) ON DELETE CASCADE,
                    position_index INTEGER NOT NULL,
                    position_isin TEXT NULL,
                    name TEXT NULL,
                    ticker TEXT NULL,
                    weight_percent TEXT NOT NULL,
                    country TEXT NULL,
                    sector TEXT NULL,
                    currency TEXT NULL,
                    asset_class TEXT NULL,
                    PRIMARY KEY (snapshot_id, position_index)
                );

                CREATE TABLE IF NOT EXISTS snapshot_validation_events (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    occurred_utc TEXT NOT NULL,
                    fund_id INTEGER NOT NULL REFERENCES funds(id),
                    source_key TEXT NOT NULL,
                    source_url TEXT NOT NULL,
                    coverage_kind TEXT NOT NULL,
                    coverage_profile TEXT NOT NULL,
                    issuer_reference_date TEXT NULL,
                    outcome TEXT NOT NULL CHECK (outcome IN ('accepted', 'rejected')),
                    violation_code TEXT NULL,
                    message TEXT NOT NULL,
                    metrics_json TEXT NOT NULL,
                    snapshot_id INTEGER NULL REFERENCES fund_snapshots(id)
                );

                CREATE TRIGGER IF NOT EXISTS trg_fund_snapshots_append_only_update
                BEFORE UPDATE ON fund_snapshots
                BEGIN
                    SELECT RAISE(ABORT, 'fund_snapshots is append-only');
                END;

                CREATE TRIGGER IF NOT EXISTS trg_fund_snapshots_append_only_delete
                BEFORE DELETE ON fund_snapshots
                BEGIN
                    SELECT RAISE(ABORT, 'fund_snapshots is append-only');
                END;

                CREATE TRIGGER IF NOT EXISTS trg_snapshot_positions_append_only_update
                BEFORE UPDATE ON snapshot_positions
                BEGIN
                    SELECT RAISE(ABORT, 'snapshot_positions is append-only');
                END;

                CREATE TRIGGER IF NOT EXISTS trg_snapshot_positions_append_only_delete
                BEFORE DELETE ON snapshot_positions
                BEGIN
                    SELECT RAISE(ABORT, 'snapshot_positions is append-only');
                END;

                CREATE TRIGGER IF NOT EXISTS trg_snapshot_validation_events_append_only_update
                BEFORE UPDATE ON snapshot_validation_events
                BEGIN
                    SELECT RAISE(ABORT, 'snapshot_validation_events is append-only');
                END;

                CREATE TRIGGER IF NOT EXISTS trg_snapshot_validation_events_append_only_delete
                BEFORE DELETE ON snapshot_validation_events
                BEGIN
                    SELECT RAISE(ABORT, 'snapshot_validation_events is append-only');
                END;

                CREATE INDEX IF NOT EXISTS ix_fund_snapshots_fund ON fund_snapshots (fund_id, id);
                CREATE INDEX IF NOT EXISTS ix_fund_snapshots_row_rule_full ON fund_snapshots (fund_id, coverage_kind, coverage_profile, id);
                CREATE INDEX IF NOT EXISTS ix_fund_snapshots_row_rule_partial ON fund_snapshots (fund_id, source_key, coverage_kind, coverage_profile, id);
                CREATE INDEX IF NOT EXISTS ix_snapshot_validation_events_fund ON snapshot_validation_events (fund_id, id);
                CREATE INDEX IF NOT EXISTS ix_snapshot_validation_events_outcome ON snapshot_validation_events (outcome, occurred_utc);
                CREATE INDEX IF NOT EXISTS ix_issuers_support_state ON issuers (support_state);
                """),
            (5, "0005-initial-retrieval-jobs", """
                CREATE TABLE IF NOT EXISTS fund_initial_retrieval_jobs (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    fund_id INTEGER NOT NULL UNIQUE REFERENCES funds(id),
                    state TEXT NOT NULL CHECK (state IN ('queued', 'running', 'succeeded', 'failed', 'unsupported')),
                    created_utc TEXT NOT NULL,
                    updated_utc TEXT NOT NULL,
                    started_utc TEXT NULL,
                    finished_utc TEXT NULL,
                    attempts INTEGER NOT NULL DEFAULT 0 CHECK (attempts >= 0),
                    last_error_code TEXT NULL,
                    last_error_message TEXT NULL,
                    adapter_name TEXT NULL
                );

                CREATE INDEX IF NOT EXISTS ix_fund_initial_retrieval_jobs_state
                    ON fund_initial_retrieval_jobs (state, id);
                """),
            (6, "0006-initial-retrieval-retry-policy", """
                ALTER TABLE fund_initial_retrieval_jobs
                    ADD COLUMN next_retry_at_utc TEXT NULL;
                ALTER TABLE fund_initial_retrieval_jobs
                    ADD COLUMN consecutive_failures INTEGER NOT NULL DEFAULT 0 CHECK (consecutive_failures >= 0);
                ALTER TABLE fund_initial_retrieval_jobs
                    ADD COLUMN consecutive_crash_recoveries INTEGER NOT NULL DEFAULT 0 CHECK (consecutive_crash_recoveries >= 0);
                ALTER TABLE fund_initial_retrieval_jobs
                    ADD COLUMN retry_exhausted INTEGER NOT NULL DEFAULT 0 CHECK (retry_exhausted IN (0, 1));

                CREATE INDEX IF NOT EXISTS ix_fund_initial_retrieval_jobs_retry_due
                    ON fund_initial_retrieval_jobs (state, retry_exhausted, next_retry_at_utc);
                """),
            (7, "0007-attempt-correlation-watermark", """
                ALTER TABLE fund_initial_retrieval_jobs
                    ADD COLUMN validation_event_high_watermark INTEGER NOT NULL DEFAULT 0 CHECK (validation_event_high_watermark >= 0);

                -- Jobs running across this upgrade can no longer correlate their dead attempt's
                -- validation outcome. Treating every already persisted event as pre-attempt is the
                -- conservative direction: the attempt is re-executed under the bounded interruption
                -- policy instead of a possibly unrelated historical rejection being falsely adopted.
                UPDATE fund_initial_retrieval_jobs
                SET validation_event_high_watermark = (
                    SELECT COALESCE(MAX(e.id), 0)
                    FROM snapshot_validation_events e
                    WHERE e.fund_id = fund_initial_retrieval_jobs.fund_id
                )
                WHERE state = 'running';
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
