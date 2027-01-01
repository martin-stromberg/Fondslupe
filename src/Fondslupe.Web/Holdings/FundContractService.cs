using System.Text.Json;

namespace Fondslupe.Web.Holdings;

/// <summary>
/// Builds the machine-facing fund contract strictly from validated input and persistent facts.
/// Unknown or still dataless registered ISIN receive exactly one durable lazy initial-retrieval
/// job; the HTTP request itself never waits for issuer retrieval and never fabricates positions.
/// </summary>
public sealed class FundContractService
{
    private readonly HoldingsSnapshotService _snapshots;
    private readonly IFundInitialRetrievalScheduler _initialRetrievalScheduler;
    private readonly FundInitialRetrievalJobStore _initialRetrievalJobs;

    /// <summary>Initializes the contract service.</summary>
    public FundContractService(
        HoldingsSnapshotService snapshots,
        IFundInitialRetrievalScheduler initialRetrievalScheduler,
        FundInitialRetrievalJobStore initialRetrievalJobs)
    {
        _snapshots = snapshots;
        _initialRetrievalScheduler = initialRetrievalScheduler;
        _initialRetrievalJobs = initialRetrievalJobs;
    }

    /// <summary>Registers the normalized ISIN idempotently, triggers lazy retrieval when needed and returns its current status.</summary>
    public FundStatusResponse GetStatus(string normalizedIsin)
    {
        var facts = RegisterScheduleAndReadFacts(normalizedIsin);
        return new FundStatusResponse(
            normalizedIsin,
            facts.StateName,
            facts.ReasonCode,
            facts.Message,
            Registered: true,
            facts.EvaluatedAtUtc,
            FundRetrievalDisclosure.LazyInitialRetrieval(facts.Job),
            facts.Snapshot is not null,
            facts.SnapshotMetadata,
            facts.Issuer?.IssuerKey,
            facts.Issuer?.DisplayName,
            facts.LastSuccessfulRetrievalAtUtc,
            facts.ValidationMetrics);
    }

    /// <summary>Registers the normalized ISIN idempotently, triggers lazy retrieval when needed and returns current holdings facts.</summary>
    public FundHoldingsResponse GetHoldings(string normalizedIsin)
    {
        var facts = RegisterScheduleAndReadFacts(normalizedIsin);
        return new FundHoldingsResponse(
            normalizedIsin,
            facts.StateName,
            facts.ReasonCode,
            facts.Message,
            Registered: true,
            facts.EvaluatedAtUtc,
            FundRetrievalDisclosure.LazyInitialRetrieval(facts.Job),
            facts.Snapshot is not null,
            facts.SnapshotMetadata,
            facts.Snapshot?.Positions.Select(MapPosition).ToArray(),
            facts.Issuer?.IssuerKey,
            facts.Issuer?.DisplayName,
            facts.LastSuccessfulRetrievalAtUtc,
            facts.ValidationMetrics);
    }

    private ContractFacts RegisterScheduleAndReadFacts(string normalizedIsin)
    {
        _snapshots.EnsureFund(normalizedIsin);

        var firstState = _snapshots.GetFundState(normalizedIsin);
        var firstSnapshot = _snapshots.GetLatestValidSnapshot(normalizedIsin);
        FundInitialRetrievalScheduleResult? schedule = null;
        if (firstSnapshot is null && firstState.State == FundDataState.Pending)
        {
            // An existing failed/unsupported job row must not be duplicated or retriggered on every
            // read; any retry belongs exclusively to the worker-owned durable row. Only a truly
            // missing job enters the idempotent scheduling boundary; the unique database key still
            // owns the parallel race when two readers both observe "missing".
            var existingJob = _initialRetrievalJobs.GetJob(normalizedIsin);
            if (existingJob is null)
            {
                schedule = _initialRetrievalScheduler.ScheduleInitialRetrieval(normalizedIsin);
            }
        }

        // A job created by this very request is reported as pending/queued from the scheduling
        // transaction. This is deliberately deterministic: the worker may legitimately claim it a
        // microsecond later, but the registration-time fact represented to the non-blocking caller
        // is the durable queued job. Subsequent requests always evaluate current persistent state.
        // The same determinism must apply to the fund-core read: the unsupported-resolution path is
        // network-free and fast enough to mark the fund unsupported before this response is even
        // assembled, so re-reading the mutable core state here would make the first answer a race
        // against the worker. Because scheduling only happens for a fund that was pending with no
        // snapshot at first read, the first-read core fact is the honest registration-time fact.
        var job = schedule is { Created: true }
            ? schedule.Job
            : _initialRetrievalJobs.GetJob(normalizedIsin) ?? schedule?.Job;

        var core = schedule is { Created: true }
            ? firstState
            : _snapshots.GetFundState(normalizedIsin);
        var snapshot = _snapshots.GetLatestValidSnapshot(normalizedIsin);
        SnapshotValidationEventRecord? validationEvent = null;
        FundValidationMetricsResponse? validationMetrics = null;
        FundSnapshotMetadataResponse? metadata = null;
        if (snapshot is not null)
        {
            validationEvent = _snapshots.GetAcceptedValidationEventForSnapshot(snapshot.Id)
                ?? throw new InvalidOperationException($"Validated snapshot {snapshot.Id} has no accepted validation event; refusing to invent validation metrics.");
            validationMetrics = ParseValidationMetrics(validationEvent.MetricsJson);
            metadata = MapMetadata(snapshot, validationMetrics);
        }

        var issuer = _snapshots.GetFundIssuer(normalizedIsin);
        var evaluation = EvaluateState(core, snapshot, job);
        return new ContractFacts(
            evaluation.State,
            evaluation.StateName,
            evaluation.ReasonCode,
            evaluation.Message,
            core.EvaluatedAtUtc,
            job,
            snapshot,
            metadata,
            issuer,
            validationEvent?.OccurredAtUtc,
            validationMetrics);
    }

    private static (FundDataState State, string StateName, string ReasonCode, string Message) EvaluateState(
        FundStateSnapshot core,
        StoredSnapshot? snapshot,
        FundInitialRetrievalJob? job)
    {
        if (core.State == FundDataState.Unsupported)
        {
            var unsupportedCode = job?.State == InitialRetrievalJobState.Unsupported && !string.IsNullOrWhiteSpace(job.LastErrorCode)
                ? "unsupported:" + job.LastErrorCode
                : "unsupported";
            return (FundDataState.Unsupported, "unsupported", unsupportedCode, string.IsNullOrWhiteSpace(core.Reason) ? "The fund or issuer is unsupported." : core.Reason);
        }

        if (snapshot is not null)
        {
            return core.State == FundDataState.Stale
                ? (FundDataState.Stale, "stale", "valid-snapshot-stale", "A validated snapshot exists, but the configured freshness window has elapsed without a successful validated refresh.")
                : (FundDataState.Available, "available", "valid-snapshot-fresh", "A validated snapshot exists and is inside the configured freshness window.");
        }

        if (job is null)
        {
            return (FundDataState.Pending, "pending", "registered-no-initial-retrieval-job", "The ISIN is registered as desired, but no durable initial-retrieval job exists yet.");
        }

        return job.State switch
        {
            InitialRetrievalJobState.Queued => (FundDataState.Pending, "pending", "initial-retrieval-queued", "The ISIN is registered as desired and its durable initial-retrieval job is queued."),
            InitialRetrievalJobState.Running => (FundDataState.InProgress, "in-progress", "initial-retrieval-in-progress", "The durable initial retrieval is actively executing; no validated holdings exist yet."),
            InitialRetrievalJobState.Failed => (
                FundDataState.Failed,
                "failed",
                "initial-retrieval-failed:" + (string.IsNullOrWhiteSpace(job.LastErrorCode) ? "unknown" : job.LastErrorCode),
                FailedInitialRetrievalMessage(job)),
            InitialRetrievalJobState.Unsupported => (
                FundDataState.Unsupported,
                "unsupported",
                "unsupported:" + (string.IsNullOrWhiteSpace(job.LastErrorCode) ? "no-adapter-for-issuer" : job.LastErrorCode),
                "No adapter explicitly supports this ISIN; no holdings data exists."),
            InitialRetrievalJobState.Succeeded => (
                FundDataState.Failed,
                "failed",
                "initial-retrieval-inconsistent-missing-snapshot",
                "The durable retrieval job is marked successful but no validated snapshot exists; refusing to invent holdings data."),
            _ => (FundDataState.Failed, "failed", "initial-retrieval-unknown-job-state", "The durable initial-retrieval job state is invalid; refusing to invent holdings data."),
        };
    }

    private static string FailedInitialRetrievalMessage(FundInitialRetrievalJob job)
    {
        var failure = "The initial retrieval failed before a validated snapshot existed: "
            + (string.IsNullOrWhiteSpace(job.LastErrorMessage) ? "controlled failure without detail" : job.LastErrorMessage);
        return job.NextRetryAtUtc is { } nextRetryAtUtc
            ? failure + $" The next automatic retry is scheduled no earlier than {nextRetryAtUtc:O}; repeated API reads do not accelerate it."
            : failure + " No further automatic retry is scheduled because the documented retry budget is exhausted or no retryable outcome exists.";
    }

    private static FundSnapshotMetadataResponse MapMetadata(StoredSnapshot snapshot, FundValidationMetricsResponse validationMetrics)
    {
        return new FundSnapshotMetadataResponse(
            snapshot.Id,
            snapshot.IssuerReferenceDate,
            snapshot.RetrievedAtUtc,
            snapshot.ImportedAtUtc,
            snapshot.SourceKey,
            snapshot.SourceUrl,
            snapshot.Coverage.Kind,
            snapshot.Coverage.Profile,
            snapshot.ContentHash,
            snapshot.PositionCount,
            validationMetrics);
    }

    private static FundValidationMetricsResponse ParseValidationMetrics(string metricsJson)
    {
        using var document = JsonDocument.Parse(metricsJson);
        var root = document.RootElement;
        return new FundValidationMetricsResponse(
            RequiredString(root, "coverageKind"),
            RequiredString(root, "coverageProfile"),
            RequiredInt32(root, "positionCount"),
            RequiredDecimal(root, "weightSumPercent"),
            RequiredInt32(root, "referenceDateAgeDays"),
            OptionalInt64(root, "baselineSnapshotId"),
            OptionalInt32(root, "baselinePositionCount"),
            OptionalDecimal(root, "rowCountDeviationPercent"));
    }

    private static string RequiredString(JsonElement root, string property)
        => root.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()!
            : throw new InvalidOperationException($"Persisted validation metrics lack string property '{property}'.");

    private static int RequiredInt32(JsonElement root, string property)
        => root.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var result)
            ? result
            : throw new InvalidOperationException($"Persisted validation metrics lack integer property '{property}'.");

    private static int? OptionalInt32(JsonElement root, string property)
        => !root.TryGetProperty(property, out var value) || value.ValueKind == JsonValueKind.Null
            ? null
            : value.TryGetInt32(out var result)
                ? result
                : throw new InvalidOperationException($"Persisted validation metrics contain non-integer property '{property}'.");

    private static long? OptionalInt64(JsonElement root, string property)
        => !root.TryGetProperty(property, out var value) || value.ValueKind == JsonValueKind.Null
            ? null
            : value.TryGetInt64(out var result)
                ? result
                : throw new InvalidOperationException($"Persisted validation metrics contain non-integer property '{property}'.");

    private static decimal RequiredDecimal(JsonElement root, string property)
        => root.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var result)
            ? result
            : throw new InvalidOperationException($"Persisted validation metrics lack decimal property '{property}'.");

    private static decimal? OptionalDecimal(JsonElement root, string property)
        => !root.TryGetProperty(property, out var value) || value.ValueKind == JsonValueKind.Null
            ? null
            : value.TryGetDecimal(out var result)
                ? result
                : throw new InvalidOperationException($"Persisted validation metrics contain non-decimal property '{property}'.");

    private static FundHoldingPositionResponse MapPosition(StoredPosition position)
    {
        return new FundHoldingPositionResponse(
            position.PositionIndex,
            position.Isin,
            position.Name,
            position.Ticker,
            position.WeightPercent,
            position.Country,
            position.Sector,
            position.Currency,
            position.AssetClass);
    }

    private sealed record ContractFacts(
        FundDataState State,
        string StateName,
        string ReasonCode,
        string Message,
        DateTimeOffset EvaluatedAtUtc,
        FundInitialRetrievalJob? Job,
        StoredSnapshot? Snapshot,
        FundSnapshotMetadataResponse? SnapshotMetadata,
        FundIssuerInfo? Issuer,
        DateTimeOffset? LastSuccessfulRetrievalAtUtc,
        FundValidationMetricsResponse? ValidationMetrics);
}
