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
    // Controlled issuer/validation failures use exponential backoff with a daily cap. HSBC publishes
    // monthly, so the steady-state daily probing cadence is operationally sufficient while a minutely
    // loop would be issuer abuse. Forty consecutive failures span more than one monthly publication
    // cycle even after the exponential warm-up; only then is the chain definitively exhausted.
    private const int MaxConsecutiveFailures = 40;
    private const int MaxConsecutiveCrashRecoveries = 5;
    private static readonly TimeSpan ControlledFailureInitialBackoff = TimeSpan.FromHours(1);
    private static readonly TimeSpan ControlledFailureMaximumBackoff = TimeSpan.FromHours(24);

    // A single crash is recovered immediately so one process incident does not needlessly delay the
    // initial retrieval. Repeated crash generations are slowed progressively and stopped at five.
    private static readonly TimeSpan[] CrashRecoveryBackoffs =
    [
        TimeSpan.Zero,
        TimeSpan.FromMinutes(5),
        TimeSpan.FromMinutes(15),
        TimeSpan.FromHours(1),
    ];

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
                   j.attempts, j.last_error_code, j.last_error_message, j.adapter_name,
                   j.next_retry_at_utc, j.consecutive_failures, j.consecutive_crash_recoveries, j.retry_exhausted,
                   j.validation_event_high_watermark
            FROM fund_initial_retrieval_jobs j
            JOIN funds f ON f.id = j.fund_id
            WHERE f.isin = $isin COLLATE NOCASE;
            """;
        command.Parameters.AddWithValue("$isin", normalizedIsin);
        using var reader = command.ExecuteReader();
        return reader.Read() ? ReadJob(reader) : null;
    }

    /// <summary>
    /// Recovers jobs whose worker disappeared after the durable running transition. A validation
    /// rejection already persisted for that attempt is a controlled terminal outcome and is adopted
    /// without a second issuer request. Otherwise repeated crash generations receive progressively
    /// delayed requeueing and are stopped by a bounded recovery policy.
    /// </summary>
    public int RecoverInterruptedJobs()
    {
        var now = _timeProvider.GetUtcNow();
        List<FundInitialRetrievalJob> runningJobs;
        using (var connection = _database.OpenConnection())
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT j.id, j.fund_id, f.isin, j.state, j.created_utc, j.updated_utc, j.started_utc, j.finished_utc,
                       j.attempts, j.last_error_code, j.last_error_message, j.adapter_name,
                       j.next_retry_at_utc, j.consecutive_failures, j.consecutive_crash_recoveries, j.retry_exhausted,
                   j.validation_event_high_watermark
                FROM fund_initial_retrieval_jobs j
                JOIN funds f ON f.id = j.fund_id
                WHERE j.state = 'running'
                ORDER BY j.id;
                """;
            using var reader = command.ExecuteReader();
            runningJobs = [];
            while (reader.Read())
            {
                runningJobs.Add(ReadJob(reader));
            }
        }

        var recovered = 0;
        foreach (var job in runningJobs)
        {
            var rejection = _snapshots.GetLatestRejectedValidationEventAfterId(job.Isin, job.ValidationEventHighWatermark);
            if (rejection is not null)
            {
                // The import transaction already committed a durable terminal validation fact before
                // the process died. Re-executing the adapter would be a second issuer request for the
                // same attempt, so recovery adopts that outcome instead. The regular failure policy
                // still schedules the later, deliberately time-separated retry chain.
                MarkFailed(
                    job.Id,
                    rejection.ViolationCode ?? "validation-rejected",
                    rejection.Message + " The process stopped before the job state was closed; recovery adopted the already persisted validation outcome.",
                    null);
                recovered++;
                continue;
            }

            ApplyInterruptionPolicy(
                job.Id,
                now,
                "process-restart-during-retrieval",
                "The process stopped while this job was running; the same durable job was requeued under the bounded interruption policy.");
            recovered++;
        }

        return recovered;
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
        long? fundId = null;
        using (var select = connection.CreateCommand())
        {
            select.Transaction = transaction;
            select.CommandText = """
                SELECT id, fund_id FROM fund_initial_retrieval_jobs
                WHERE state = 'queued'
                  AND (next_retry_at_utc IS NULL OR next_retry_at_utc <= $utc)
                ORDER BY id
                LIMIT 1;
                """;
            select.Parameters.AddWithValue("$utc", FormatUtc(now));
            using var reader = select.ExecuteReader();
            if (!reader.Read())
            {
                transaction.Commit();
                return null;
            }

            jobId = reader.GetInt64(0);
            fundId = reader.GetInt64(1);
        }

        // Attempt correlation watermark: snapshot validation events are append-only with strictly
        // monotonic ids and inserts require the write lock this immediate transaction already holds,
        // therefore no event of the attempt starting after this commit can ever receive an id at or
        // below the maximum visible here. Recovery correlates structurally over this watermark and
        // never over the wall clock, which may jump backwards.
        long watermark = 0;
        using (var highWatermark = connection.CreateCommand())
        {
            highWatermark.Transaction = transaction;
            highWatermark.CommandText = "SELECT COALESCE(MAX(id), 0) FROM snapshot_validation_events WHERE fund_id = $fundId;";
            highWatermark.Parameters.AddWithValue("$fundId", fundId.Value);
            watermark = (long)(highWatermark.ExecuteScalar() ?? 0L);
        }

        using (var update = connection.CreateCommand())
        {
            update.Transaction = transaction;
            update.CommandText = """
                UPDATE fund_initial_retrieval_jobs
                SET state = 'running', started_utc = $utc, updated_utc = $utc, attempts = attempts + 1,
                    next_retry_at_utc = NULL, validation_event_high_watermark = $watermark
                WHERE id = $id AND state = 'queued';
                """;
            update.Parameters.AddWithValue("$utc", FormatUtc(now));
            update.Parameters.AddWithValue("$watermark", watermark);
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

    /// <summary>
    /// Re-arms failed retryable jobs whose durable backoff instant has arrived. The same unique job row
    /// is reused; no GET request performs this transition and no second job can ever be created.
    /// Legacy pre-retry-policy failed rows have no retry timestamp and are re-armed once at upgrade.
    /// </summary>
    public int RearmDueFailedJobs()
    {
        var now = _timeProvider.GetUtcNow();
        using var connection = _database.OpenConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE fund_initial_retrieval_jobs
            SET state = 'queued', updated_utc = $utc, finished_utc = NULL, next_retry_at_utc = NULL
            WHERE state = 'failed'
              AND retry_exhausted = 0
              AND (next_retry_at_utc IS NULL OR next_retry_at_utc <= $utc);
            """;
        command.Parameters.AddWithValue("$utc", FormatUtc(now));
        return command.ExecuteNonQuery();
    }

    /// <summary>Marks a running job as successfully imported.</summary>
    public void MarkSucceeded(long jobId, string? adapterName)
        => MarkTerminal(jobId, InitialRetrievalJobState.Succeeded, null, null, adapterName);

    /// <summary>
    /// Marks a running job as failed with a stable controlled reason and applies the documented retry
    /// chain: exponential backoff capped at one day, at most forty consecutive controlled failures.
    /// </summary>
    public void MarkFailed(long jobId, string errorCode, string message, string? adapterName)
    {
        var now = _timeProvider.GetUtcNow();
        var consecutiveFailures = ReadConsecutiveFailures(jobId) + 1;
        var exhausted = consecutiveFailures >= MaxConsecutiveFailures;
        var nextRetryAt = exhausted ? (DateTimeOffset?)null : now.Add(ControlledFailureBackoff(consecutiveFailures));
        var storedErrorCode = exhausted ? "retry-attempts-exhausted" : errorCode;
        var storedMessage = exhausted
            ? $"The initial-retrieval retry policy stopped after {MaxConsecutiveFailures} consecutive controlled failures. Last failure '{errorCode}': {message}"
            : message;

        using var connection = _database.OpenConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE fund_initial_retrieval_jobs
            SET state = 'failed', updated_utc = $utc, finished_utc = $utc,
                last_error_code = $errorCode, last_error_message = $message, adapter_name = $adapterName,
                next_retry_at_utc = $nextRetryAt,
                consecutive_failures = $consecutiveFailures,
                consecutive_crash_recoveries = 0,
                retry_exhausted = $retryExhausted
            WHERE id = $id AND state = 'running';
            """;
        command.Parameters.AddWithValue("$utc", FormatUtc(now));
        command.Parameters.AddWithValue("$errorCode", storedErrorCode);
        command.Parameters.AddWithValue("$message", storedMessage);
        command.Parameters.AddWithValue("$adapterName", (object?)adapterName ?? DBNull.Value);
        command.Parameters.AddWithValue("$nextRetryAt", nextRetryAt is { } retryAt ? (object)FormatUtc(retryAt) : DBNull.Value);
        command.Parameters.AddWithValue("$consecutiveFailures", consecutiveFailures);
        command.Parameters.AddWithValue("$retryExhausted", exhausted ? 1 : 0);
        command.Parameters.AddWithValue("$id", jobId);
        command.ExecuteNonQuery();
    }

    /// <summary>Marks a running job as unsupported after fail-closed issuer recognition.</summary>
    public void MarkUnsupported(long jobId, string reason)
        => MarkTerminal(jobId, InitialRetrievalJobState.Unsupported, reason, "No adapter explicitly supports this ISIN.", null);

    /// <summary>
    /// Returns a currently running job to queued without creating a second job. An orderly shutdown
    /// interrupts the execution exactly like a crash does — the issuer retrieval itself neither knows
    /// nor cares how the host disappeared — therefore the same bounded interruption series with the
    /// same backoff ladder and the same five-interruption ceiling applies.
    /// </summary>
    public void RequeueRunning(long jobId)
    {
        var now = _timeProvider.GetUtcNow();
        ApplyInterruptionPolicy(
            jobId,
            now,
            "host-shutdown-during-retrieval",
            "The host shut down orderly while this job was running; the same durable job was requeued under the bounded interruption policy.");
    }

    /// <summary>
    /// Applies the shared bounded interruption policy atomically: the first interrupted execution is
    /// requeued immediately, repeated interruptions are progressively delayed (5min/15min/1h) and the
    /// fifth consecutive interruption closes the job terminally instead of re-executing it without
    /// bound. Controlled terminal outcomes reset the series. A job that is no longer running is
    /// untouched, so a late shutdown signal can never resurrect a durably closed attempt.
    /// </summary>
    private void ApplyInterruptionPolicy(long jobId, DateTimeOffset now, string errorCode, string errorMessage)
    {
        using var connection = _database.OpenConnection();
        connection.Open();
        using var transaction = connection.BeginTransaction(deferred: false);

        int? interrupted = null;
        using (var read = connection.CreateCommand())
        {
            read.Transaction = transaction;
            read.CommandText = "SELECT consecutive_crash_recoveries FROM fund_initial_retrieval_jobs WHERE id = $id AND state = 'running';";
            read.Parameters.AddWithValue("$id", jobId);
            var value = read.ExecuteScalar();
            if (value is not null and not DBNull)
            {
                interrupted = Convert.ToInt32(value, CultureInfo.InvariantCulture);
            }
        }

        if (interrupted is null)
        {
            transaction.Commit();
            return;
        }

        var interruptions = interrupted.Value + 1;
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        if (interruptions >= MaxConsecutiveCrashRecoveries)
        {
            command.CommandText = """
                UPDATE fund_initial_retrieval_jobs
                SET state = 'failed', updated_utc = $utc, finished_utc = $utc,
                    last_error_code = 'crash-recovery-attempts-exhausted',
                    last_error_message = 'The host repeatedly stopped while this job was running; automatic recovery stopped after five interrupted attempts, whether crash or orderly shutdown.',
                    consecutive_crash_recoveries = $crashRecoveries,
                    next_retry_at_utc = NULL,
                    retry_exhausted = 1
                WHERE id = $id AND state = 'running';
                """;
        }
        else
        {
            var backoff = CrashRecoveryBackoffs[Math.Min(interruptions, CrashRecoveryBackoffs.Length) - 1];
            var nextRetryAt = backoff == TimeSpan.Zero ? (DateTimeOffset?)null : now.Add(backoff);
            command.CommandText = """
                UPDATE fund_initial_retrieval_jobs
                SET state = 'queued', updated_utc = $utc, finished_utc = NULL,
                    last_error_code = $errorCode,
                    last_error_message = $errorMessage,
                    consecutive_crash_recoveries = $crashRecoveries,
                    next_retry_at_utc = $nextRetryAt
                WHERE id = $id AND state = 'running';
                """;
            command.Parameters.AddWithValue("$errorCode", errorCode);
            command.Parameters.AddWithValue("$errorMessage", errorMessage);
            command.Parameters.AddWithValue("$nextRetryAt", nextRetryAt is { } retryAt ? (object)FormatUtc(retryAt) : DBNull.Value);
        }

        command.Parameters.AddWithValue("$utc", FormatUtc(now));
        command.Parameters.AddWithValue("$crashRecoveries", interruptions);
        command.Parameters.AddWithValue("$id", jobId);
        command.ExecuteNonQuery();
        transaction.Commit();
    }

    private int ReadConsecutiveFailures(long jobId)
    {
        using var connection = _database.OpenConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT consecutive_failures FROM fund_initial_retrieval_jobs WHERE id = $id;";
        command.Parameters.AddWithValue("$id", jobId);
        return Convert.ToInt32(command.ExecuteScalar() ?? 0, CultureInfo.InvariantCulture);
    }

    private static TimeSpan ControlledFailureBackoff(int consecutiveFailures)
    {
        var multiplier = Math.Pow(2, consecutiveFailures - 1);
        var milliseconds = ControlledFailureInitialBackoff.TotalMilliseconds * multiplier;
        return TimeSpan.FromMilliseconds(Math.Min(milliseconds, ControlledFailureMaximumBackoff.TotalMilliseconds));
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
                last_error_code = $errorCode, last_error_message = $message, adapter_name = $adapterName,
                next_retry_at_utc = NULL, consecutive_failures = 0, consecutive_crash_recoveries = 0,
                retry_exhausted = 0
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
                   j.attempts, j.last_error_code, j.last_error_message, j.adapter_name,
                   j.next_retry_at_utc, j.consecutive_failures, j.consecutive_crash_recoveries, j.retry_exhausted,
                   j.validation_event_high_watermark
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
                   j.attempts, j.last_error_code, j.last_error_message, j.adapter_name,
                   j.next_retry_at_utc, j.consecutive_failures, j.consecutive_crash_recoveries, j.retry_exhausted,
                   j.validation_event_high_watermark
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
            reader.IsDBNull(11) ? null : reader.GetString(11),
            reader.IsDBNull(12) ? null : ParseUtc(reader.GetString(12)),
            reader.GetInt32(13),
            reader.GetInt32(14),
            reader.GetInt32(15) != 0,
            reader.GetInt64(16));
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
