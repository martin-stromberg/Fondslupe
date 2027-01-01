using Microsoft.Extensions.Configuration;

namespace Fondslupe.Web.Holdings;

/// <summary>Persistent lifecycle state of the single initial-retrieval job of one fund.</summary>
public enum InitialRetrievalJobState
{
    /// <summary>The job is durable and waits for the background worker.</summary>
    Queued,

    /// <summary>The background worker has claimed the job and is executing it.</summary>
    Running,

    /// <summary>The retrieval and mandatory validation completed successfully.</summary>
    Succeeded,

    /// <summary>The retrieval or validation failed controlled; any retry is explicit, durable, delayed and attempts-bounded.</summary>
    Failed,

    /// <summary>Issuer recognition proved that no adapter supports the fund.</summary>
    Unsupported,
}

/// <summary>Durable facts of one initial-retrieval job.</summary>
/// <param name="Id">Persistent job identity.</param>
/// <param name="FundId">Persistent fund identity.</param>
/// <param name="Isin">Canonical fund ISIN copied for diagnostics and worker execution.</param>
/// <param name="State">Durable job lifecycle state.</param>
/// <param name="CreatedAtUtc">Creation time of the deduplicated job.</param>
/// <param name="UpdatedAtUtc">Last durable state transition.</param>
/// <param name="StartedAtUtc">Last claim time, if the job was ever started.</param>
/// <param name="FinishedAtUtc">Terminal completion time, if any.</param>
/// <param name="Attempts">Number of worker claims of this single job.</param>
/// <param name="LastErrorCode">Stable failure reason code, if failed.</param>
/// <param name="LastErrorMessage">Controlled failure message without secrets.</param>
/// <param name="AdapterName">Adapter that executed the retrieval, when resolution reached one.</param>
/// <param name="NextRetryAtUtc">Earliest automatic retry/recovery time of this job, or null when execution is immediately due or no retry is planned.</param>
/// <param name="ConsecutiveFailures">Number of consecutive controlled retrieval/validation failures in the current retry chain.</param>
/// <param name="ConsecutiveCrashRecoveries">Number of consecutive interrupted executions (crashes or orderly shutdowns) without a controlled outcome.</param>
/// <param name="RetryExhausted">Whether the documented retry policy has definitively stopped automatic re-arming.</param>
/// <param name="ValidationEventHighWatermark">
/// Append-only validation-event high watermark captured atomically with the running transition.
/// Because event ids are strictly monotonic and the table is insert-only, exactly the events with a
/// higher id can belong to the current attempt; correlation never depends on the wall clock.
/// </param>
public sealed record FundInitialRetrievalJob(
    long Id,
    long FundId,
    string Isin,
    InitialRetrievalJobState State,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    DateTimeOffset? StartedAtUtc,
    DateTimeOffset? FinishedAtUtc,
    int Attempts,
    string? LastErrorCode,
    string? LastErrorMessage,
    string? AdapterName,
    DateTimeOffset? NextRetryAtUtc,
    int ConsecutiveFailures,
    int ConsecutiveCrashRecoveries,
    bool RetryExhausted,
    long ValidationEventHighWatermark);

/// <summary>Result of the idempotent scheduling boundary.</summary>
/// <param name="Created">Whether this call created the durable job; false means the pre-existing deduplicated job was retained.</param>
/// <param name="Job">The durable job as observed by the scheduling transaction.</param>
public sealed record FundInitialRetrievalScheduleResult(bool Created, FundInitialRetrievalJob Job);

/// <summary>Runtime options of the initial-retrieval worker.</summary>
public sealed record InitialRetrievalOptions
{
    private const string Prefix = "Fondslupe:InitialRetrieval:";

    /// <summary>Gets whether the background worker executes durable jobs. The public production default is true; tests may disable it explicitly.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>Gets how often the worker checks whether delayed crash recoveries or failed-job retries have become due.</summary>
    public TimeSpan DueJobPollInterval { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>Loads the worker options from configuration.</summary>
    public static InitialRetrievalOptions Load(IConfiguration? configuration)
    {
        var value = configuration?[Prefix + "Enabled"];
        var pollMilliseconds = 60_000;
        if (int.TryParse(configuration?[Prefix + "DueJobPollIntervalMilliseconds"], out var configuredPollMilliseconds))
        {
            pollMilliseconds = Math.Clamp(configuredPollMilliseconds, 100, 3_600_000);
        }

        return new InitialRetrievalOptions
        {
            Enabled = !bool.TryParse(value, out var enabled) || enabled,
            DueJobPollInterval = TimeSpan.FromMilliseconds(pollMilliseconds),
        };
    }
}
