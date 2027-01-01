using System.Globalization;
using Fondslupe.Web.Infrastructure;
using Microsoft.Data.Sqlite;

namespace Fondslupe.Web.Holdings;

/// <summary>
/// Durable, deduplicated initial-retrieval job store. The unique fund key is the correctness
/// boundary: parallel requests, upgrade backfill and lazy requests can race freely, but exactly
/// one job row can ever exist for one fund. Job rows are mutable operational state; snapshot data
/// itself remains append-only in the snapshot core.
/// </summary>
public sealed class FundInitialRetrievalJobStore
{
    private readonly DatabaseInitializer _database;
    private readonly HoldingsSnapshotService _snapshots;
    private readonly TimeProvider _timeProvider;

    /// <summary>Initializes the durable job store.</summary>
    public FundInitialRetrievalJobStore(DatabaseInitializer database, HoldingsSnapshotService snapshots, TimeProvider timeProvider)
    {
        _database = database;
        _snapshots = snapshots;
        _timeProvider = timeProvider;
    }

    /// <summary>Creates the single durable job for a fund or returns the pre-existing one.</summary>
    public FundInitialRetrievalScheduleResult EnsureJob(string normalizedIsin)
    {
        var fundId = _snapshots.EnsureFund(normalizedIsin);
        var now = _timeProvider.GetUtcNow();
        using var connection = _database.OpenConnection();
        connection.Open();
        using var transaction = connection.BeginTransaction(deferred: false);
        using (var insert = connection.CreateCommand())
        {
            insert.Transaction = transaction;
            insert.CommandText = """
                INSERT INTO fund_initial_retrieval_jobs (fund_id, state, created_utc, updated_utc)
                VALUES ($fundId, 'queued', $utc, $utc)
                ON CONFLICT(fund_id) DO NOTHING;
                """;
            insert.Parameters.AddWithValue("$fundId", fundId);
            insert.Parameters.AddWithValue("$utc", FormatUtc(now));
            var inserted = insert.ExecuteNonQuery() == 1;
            var job = ReadJobByFundId(connection, transaction, fundId)
                ?? throw new InvalidOperationException("The initial-retrieval job could not be read after its idempotent insert.");
            transaction.Commit();
            return new FundInitialRetrievalScheduleResult(inserted, job);
        }
    }

    /// <summary>Returns the durable job of one canonical ISIN, or null when none exists.</summary>
    public FundInitialRetrievalJob? GetJob(string normalizedIsin)
    {
        using var connection = _database.OpenConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT j.id, j.fund_id, f.isin, j.state, j.created_utc, j.updated_utc, j.started_utc, j.finished_utc,
                   j.attempts, j.last_error_code, j.last_error_message, j.adapter_name
            FROM fund_initial_retrieval_jobs j
            JOIN funds f ON f.id = j.fund_id
            WHERE f.isin = $isin COLLATE NOCASE;
            """;
        command.Parameters.AddWithValue("$isin", normalizedIsin);
        using var reader = command.ExecuteReader();
        return reader.Read() ? ReadJob(reader) : null;
    }

    /// <summary>
    /// Recovers jobs whose worker disappeared after the durable running transition. They are not
    /// duplicated: the same job row returns to queued and can be claimed again after restart.
    /// </summary>
    public int RecoverInterruptedJobs()
    {
        var now = _timeProvider.GetUtcNow();
        using var connection = _database.OpenConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE fund_initial_retrieval_jobs
            SET state = 'queued', updated_utc = $utc,
                last_error_code = 'process-restart-during-retrieval',
                last_error_message = 'The process stopped while this job was running; the same durable job was requeued.'
            WHERE state = 'running';
            """;
        command.Parameters.AddWithValue("$utc", FormatUtc(now));
        return command.ExecuteNonQuery();
    }

    /// <summary>
    /// Upgrade backfill for funds registered before the lazy pipeline existed. Only pending funds
    /// without a valid snapshot and without any job are considered; unsupported funds and issuers
    /// as well as future non-pending administrative states stay untouched. The unique key remains
    /// the deduplication boundary even if a lazy request races this backfill.
    /// </summary>
    public int EnqueueMissingJobsForRegisteredFunds()
    {
        var now = _timeProvider.GetUtcNow();
        using var connection = _database.OpenConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO fund_initial_retrieval_jobs (fund_id, state, created_utc, updated_utc)
            SELECT f.id, 'queued', $utc, $utc
            FROM funds f
            LEFT JOIN issuers i ON i.id = f.issuer_id
            WHERE f.support_state = 'pending'
              AND COALESCE(i.support_state, 'unknown') IN ('unknown', 'supported')
              AND NOT EXISTS (SELECT 1 FROM fund_snapshots s WHERE s.fund_id = f.id)
              AND NOT EXISTS (SELECT 1 FROM fund_initial_retrieval_jobs j WHERE j.fund_id = f.id)
            ON CONFLICT(fund_id) DO NOTHING;
            """;
        command.Parameters.AddWithValue("$utc", FormatUtc(now));
        return command.ExecuteNonQuery();
    }

    /// <summary>Claims the oldest queued job atomically for the single worker.</summary>
    public FundInitialRetrievalJob? ClaimNextQueued()
    {
        var now = _timeProvider.GetUtcNow();
        using var connection = _database.OpenConnection();
        connection.Open();
        using var transaction = connection.BeginTransaction(deferred: false);

        long? jobId = null;
        using (var select = connection.CreateCommand())
        {
            select.Transaction = transaction;
            select.CommandText = """
                SELECT id FROM fund_initial_retrieval_jobs
                WHERE state = 'queued'
                ORDER BY id
                LIMIT 1;
                """;
            var value = select.ExecuteScalar();
            if (value is null or DBNull)
            {
                transaction.Commit();
                return null;
            }

            jobId = (long)value;
        }

        using (var update = connection.CreateCommand())
        {
            update.Transaction = transaction;
            update.CommandText = """
                UPDATE fund_initial_retrieval_jobs
                SET state = 'running', started_utc = $utc, updated_utc = $utc, attempts = attempts + 1
                WHERE id = $id AND state = 'queued';
                """;
            update.Parameters.AddWithValue("$utc", FormatUtc(now));
            update.Parameters.AddWithValue("$id", jobId.Value);
            if (update.ExecuteNonQuery() != 1)
            {
                transaction.Commit();
                return null;
            }
        }

        var job = ReadJobById(connection, transaction, jobId.Value)
            ?? throw new InvalidOperationException("A claimed initial-retrieval job disappeared inside its transaction.");
        transaction.Commit();
        return job;
    }

    /// <summary>Marks a running job as successfully imported.</summary>
    public void MarkSucceeded(long jobId, string? adapterName)
        => MarkTerminal(jobId, InitialRetrievalJobState.Succeeded, null, null, adapterName);

    /// <summary>Marks a running job as failed with a stable controlled reason.</summary>
    public void MarkFailed(long jobId, string errorCode, string message, string? adapterName)
        => MarkTerminal(jobId, InitialRetrievalJobState.Failed, errorCode, message, adapterName);

    /// <summary>Marks a running job as unsupported after fail-closed issuer recognition.</summary>
    public void MarkUnsupported(long jobId, string reason)
        => MarkTerminal(jobId, InitialRetrievalJobState.Unsupported, reason, "No adapter explicitly supports this ISIN.", null);

    /// <summary>Returns a currently running job to queued without creating a second job.</summary>
    public void RequeueRunning(long jobId)
    {
        var now = _timeProvider.GetUtcNow();
        using var connection = _database.OpenConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE fund_initial_retrieval_jobs
            SET state = 'queued', updated_utc = $utc
            WHERE id = $id AND state = 'running';
            """;
        command.Parameters.AddWithValue("$utc", FormatUtc(now));
        command.Parameters.AddWithValue("$id", jobId);
        command.ExecuteNonQuery();
    }

    private void MarkTerminal(long jobId, InitialRetrievalJobState state, string? errorCode, string? message, string? adapterName)
    {
        var now = _timeProvider.GetUtcNow();
        using var connection = _database.OpenConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE fund_initial_retrieval_jobs
            SET state = $state, updated_utc = $utc, finished_utc = $utc,
                last_error_code = $errorCode, last_error_message = $message, adapter_name = $adapterName
            WHERE id = $id AND state = 'running';
            """;
        command.Parameters.AddWithValue("$state", StateToStorage(state));
        command.Parameters.AddWithValue("$utc", FormatUtc(now));
        command.Parameters.AddWithValue("$errorCode", (object?)errorCode ?? DBNull.Value);
        command.Parameters.AddWithValue("$message", (object?)message ?? DBNull.Value);
        command.Parameters.AddWithValue("$adapterName", (object?)adapterName ?? DBNull.Value);
        command.Parameters.AddWithValue("$id", jobId);
        command.ExecuteNonQuery();
    }

    private static FundInitialRetrievalJob? ReadJobByFundId(SqliteConnection connection, SqliteTransaction transaction, long fundId)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT j.id, j.fund_id, f.isin, j.state, j.created_utc, j.updated_utc, j.started_utc, j.finished_utc,
                   j.attempts, j.last_error_code, j.last_error_message, j.adapter_name
            FROM fund_initial_retrieval_jobs j
            JOIN funds f ON f.id = j.fund_id
            WHERE j.fund_id = $fundId;
            """;
        command.Parameters.AddWithValue("$fundId", fundId);
        using var reader = command.ExecuteReader();
        return reader.Read() ? ReadJob(reader) : null;
    }

    private static FundInitialRetrievalJob? ReadJobById(SqliteConnection connection, SqliteTransaction transaction, long jobId)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT j.id, j.fund_id, f.isin, j.state, j.created_utc, j.updated_utc, j.started_utc, j.finished_utc,
                   j.attempts, j.last_error_code, j.last_error_message, j.adapter_name
            FROM fund_initial_retrieval_jobs j
            JOIN funds f ON f.id = j.fund_id
            WHERE j.id = $jobId;
            """;
        command.Parameters.AddWithValue("$jobId", jobId);
        using var reader = command.ExecuteReader();
        return reader.Read() ? ReadJob(reader) : null;
    }

    private static FundInitialRetrievalJob ReadJob(SqliteDataReader reader)
    {
        return new FundInitialRetrievalJob(
            reader.GetInt64(0),
            reader.GetInt64(1),
            reader.GetString(2),
            ParseState(reader.GetString(3)),
            ParseUtc(reader.GetString(4)),
            ParseUtc(reader.GetString(5)),
            reader.IsDBNull(6) ? null : ParseUtc(reader.GetString(6)),
            reader.IsDBNull(7) ? null : ParseUtc(reader.GetString(7)),
            reader.GetInt32(8),
            reader.IsDBNull(9) ? null : reader.GetString(9),
            reader.IsDBNull(10) ? null : reader.GetString(10),
            reader.IsDBNull(11) ? null : reader.GetString(11));
    }

    private static string FormatUtc(DateTimeOffset value) => value.ToString("O", CultureInfo.InvariantCulture);

    private static DateTimeOffset ParseUtc(string value)
        => DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

    private static string StateToStorage(InitialRetrievalJobState state)
        => state switch
        {
            InitialRetrievalJobState.Queued => "queued",
            InitialRetrievalJobState.Running => "running",
            InitialRetrievalJobState.Succeeded => "succeeded",
            InitialRetrievalJobState.Failed => "failed",
            InitialRetrievalJobState.Unsupported => "unsupported",
            _ => throw new ArgumentOutOfRangeException(nameof(state), state, "Unknown initial-retrieval job state."),
        };

    private static InitialRetrievalJobState ParseState(string value)
        => value switch
        {
            "queued" => InitialRetrievalJobState.Queued,
            "running" => InitialRetrievalJobState.Running,
            "succeeded" => InitialRetrievalJobState.Succeeded,
            "failed" => InitialRetrievalJobState.Failed,
            "unsupported" => InitialRetrievalJobState.Unsupported,
            _ => throw new InvalidOperationException($"Invalid persisted initial-retrieval job state '{value}'."),
        };
}
