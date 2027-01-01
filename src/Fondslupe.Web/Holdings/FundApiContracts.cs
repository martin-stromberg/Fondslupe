namespace Fondslupe.Web.Holdings;

/// <summary>Machine-readable disclosure of lazy retrieval processing.</summary>
/// <param name="IssuerRequestTriggered">Whether durable initial-retrieval execution has already been claimed for this ISIN. A newly queued job without attempts has not yet reached issuer execution.</param>
/// <param name="BackgroundJobQueued">Whether a durable background job is currently queued or actively running.</param>
/// <param name="Mode">Stable processing mode of this API version.</param>
/// <param name="Message">Consumer-readable explanation without operational secrets.</param>
/// <param name="NextRetryAtUtc">Durable automatic retry/recovery instant, or null when execution is immediately due or no retry is planned.</param>
/// <param name="Attempts">Number of durable execution claims of the single job row, including interrupted attempts.</param>
/// <param name="LastErrorCode">Stable reason of the latest controlled interruption or failure, when one exists.</param>
public sealed record FundRetrievalDisclosure(
    bool IssuerRequestTriggered,
    bool BackgroundJobQueued,
    string Mode,
    string Message,
    DateTimeOffset? NextRetryAtUtc,
    int Attempts,
    string? LastErrorCode)
{
    /// <summary>Creates the truthful disclosure for the active lazy-loading pipeline.</summary>
    public static FundRetrievalDisclosure LazyInitialRetrieval(FundInitialRetrievalJob? job)
    {
        if (job is null)
        {
            return new FundRetrievalDisclosure(
                false,
                false,
                "lazy-initial-retrieval",
                "No initial-retrieval job exists for the current persistent fund state.",
                null,
                0,
                null);
        }

        var active = job.State is InitialRetrievalJobState.Queued or InitialRetrievalJobState.Running;
        var executionTriggered = job.State is not InitialRetrievalJobState.Unsupported && job.Attempts > 0;
        var message = job.State switch
        {
            InitialRetrievalJobState.Queued => job.Attempts > 0
                ? "The same durable initial-retrieval job is queued again after an interrupted or failed attempt; the HTTP request did not wait for issuer retrieval."
                : "A durable initial-retrieval job is queued; the HTTP request did not wait for issuer retrieval.",
            InitialRetrievalJobState.Running => "The durable initial-retrieval job is actively executing; the HTTP request did not wait for completion.",
            InitialRetrievalJobState.Succeeded => "The durable initial-retrieval job completed; snapshot facts decide the API state.",
            InitialRetrievalJobState.Failed => job.NextRetryAtUtc is not null
                ? "The durable initial-retrieval job failed controlled; the next automatic retry is durably scheduled and repeated API reads do not accelerate it."
                : "The durable initial-retrieval job failed controlled and its documented automatic retry budget is exhausted.",
            InitialRetrievalJobState.Unsupported => "Issuer recognition completed without a supporting adapter; no issuer retrieval is possible.",
            _ => "The durable initial-retrieval job state is unknown.",
        };
        return new FundRetrievalDisclosure(
            executionTriggered,
            active,
            "lazy-initial-retrieval",
            message,
            job.NextRetryAtUtc,
            job.Attempts,
            job.LastErrorCode);
    }
}

/// <summary>Validation metrics copied from the accepted validation event of a snapshot.</summary>
/// <param name="CoverageKind">Coverage kind evaluated by validation.</param>
/// <param name="CoverageProfile">Coverage profile evaluated by validation.</param>
/// <param name="PositionCount">Number of positions evaluated by validation.</param>
/// <param name="WeightSumPercent">Total weight sum in percent evaluated by validation.</param>
/// <param name="ReferenceDateAgeDays">Calendar age of the issuer reference date at validation time.</param>
/// <param name="BaselineSnapshotId">Snapshot baseline of the row-count rule, when one existed.</param>
/// <param name="BaselinePositionCount">Position count of that baseline, when one existed.</param>
/// <param name="RowCountDeviationPercent">Row-count deviation evaluated by validation, when a baseline existed.</param>
public sealed record FundValidationMetricsResponse(
    string CoverageKind,
    string CoverageProfile,
    int PositionCount,
    decimal WeightSumPercent,
    int ReferenceDateAgeDays,
    long? BaselineSnapshotId,
    int? BaselinePositionCount,
    decimal? RowCountDeviationPercent);

/// <summary>Public metadata of one persisted valid snapshot. Values are copied from storage and validation events, never synthesized.</summary>
/// <param name="SnapshotId">Persistent snapshot identity.</param>
/// <param name="IssuerReferenceDate">Issuer-supplied reference date.</param>
/// <param name="RetrievedAtUtc">Original retrieval timestamp.</param>
/// <param name="ImportedAtUtc">Local import timestamp.</param>
/// <param name="SourceKey">Stable source key.</param>
/// <param name="SourceUrl">Source location as recorded by the adapter/import.</param>
/// <param name="CoverageKind">Coverage kind, for example full or partial.</param>
/// <param name="CoverageProfile">Canonical coverage profile.</param>
/// <param name="ContentHash">Canonical content hash of the validated import.</param>
/// <param name="PositionCount">Number of positions in the snapshot.</param>
/// <param name="ValidationMetrics">Metrics of the accepted validation event that admitted this snapshot.</param>
public sealed record FundSnapshotMetadataResponse(
    long SnapshotId,
    DateOnly IssuerReferenceDate,
    DateTimeOffset RetrievedAtUtc,
    DateTimeOffset ImportedAtUtc,
    string SourceKey,
    string SourceUrl,
    string CoverageKind,
    string CoverageProfile,
    string ContentHash,
    int PositionCount,
    FundValidationMetricsResponse ValidationMetrics);

/// <summary>One position of a persisted holdings snapshot. Optional source fields remain null when not delivered.</summary>
/// <param name="PositionIndex">Stable source order.</param>
/// <param name="Isin">Position ISIN when delivered.</param>
/// <param name="Name">Position name when delivered.</param>
/// <param name="Ticker">Position ticker when delivered.</param>
/// <param name="WeightPercent">Position weight in percent.</param>
/// <param name="Country">Country when delivered.</param>
/// <param name="Sector">Sector when delivered.</param>
/// <param name="Currency">Currency when delivered.</param>
/// <param name="AssetClass">Asset class when delivered.</param>
public sealed record FundHoldingPositionResponse(
    int PositionIndex,
    string? Isin,
    string? Name,
    string? Ticker,
    decimal WeightPercent,
    string? Country,
    string? Sector,
    string? Currency,
    string? AssetClass);

/// <summary>Status response of the machine-facing fund contract.</summary>
/// <param name="Isin">Canonical uppercase ISIN.</param>
/// <param name="State">Machine-readable state such as pending, in-progress, available, failed, stale or unsupported.</param>
/// <param name="ReasonCode">Stable machine-readable reason for the current contract interpretation.</param>
/// <param name="Message">Consumer-readable explanation.</param>
/// <param name="Registered">Whether the ISIN is registered as desired.</param>
/// <param name="EvaluatedAtUtc">UTC time at which persistent facts were evaluated.</param>
/// <param name="Retrieval">Truthful disclosure of retrieval/background behavior.</param>
/// <param name="HoldingsAvailable">Whether a valid persisted holdings snapshot exists. This is independent of the lifecycle state.</param>
/// <param name="LatestSnapshot">Metadata of the latest valid persisted snapshot, or null when none exists.</param>
/// <param name="IssuerKey">Persistent issuer key when recognition/import attached one; otherwise null.</param>
/// <param name="IssuerDisplayName">Persistent issuer display name when attached; otherwise null.</param>
/// <param name="LastSuccessfulRetrievalAtUtc">Newest accepted validation/retrieval completion time when one exists.</param>
/// <param name="ValidationMetrics">Validation metrics of the latest valid snapshot, or null when no valid snapshot exists.</param>
public sealed record FundStatusResponse(
    string Isin,
    string State,
    string ReasonCode,
    string Message,
    bool Registered,
    DateTimeOffset EvaluatedAtUtc,
    FundRetrievalDisclosure Retrieval,
    bool HoldingsAvailable,
    FundSnapshotMetadataResponse? LatestSnapshot,
    string? IssuerKey,
    string? IssuerDisplayName,
    DateTimeOffset? LastSuccessfulRetrievalAtUtc,
    FundValidationMetricsResponse? ValidationMetrics);

/// <summary>Holdings response of the machine-facing fund contract.</summary>
/// <param name="Isin">Canonical uppercase ISIN.</param>
/// <param name="State">Machine-readable state such as pending, in-progress, available, failed, stale or unsupported.</param>
/// <param name="ReasonCode">Stable machine-readable reason for the current contract interpretation.</param>
/// <param name="Message">Consumer-readable explanation.</param>
/// <param name="Registered">Whether the ISIN is registered as desired.</param>
/// <param name="EvaluatedAtUtc">UTC time at which persistent facts were evaluated.</param>
/// <param name="Retrieval">Truthful disclosure of retrieval/background behavior.</param>
/// <param name="HoldingsAvailable">Whether a valid persisted holdings snapshot exists. This is independent of the lifecycle state.</param>
/// <param name="Snapshot">Metadata of the latest valid persisted snapshot, or null when none exists.</param>
/// <param name="Positions">Persisted positions when a valid snapshot exists; null when no holdings data exists. Null never means an empty portfolio.</param>
/// <param name="IssuerKey">Persistent issuer key when recognition/import attached one; otherwise null.</param>
/// <param name="IssuerDisplayName">Persistent issuer display name when attached; otherwise null.</param>
/// <param name="LastSuccessfulRetrievalAtUtc">Newest accepted validation/retrieval completion time when one exists.</param>
/// <param name="ValidationMetrics">Validation metrics of the latest valid snapshot, or null when no valid snapshot exists.</param>
public sealed record FundHoldingsResponse(
    string Isin,
    string State,
    string ReasonCode,
    string Message,
    bool Registered,
    DateTimeOffset EvaluatedAtUtc,
    FundRetrievalDisclosure Retrieval,
    bool HoldingsAvailable,
    FundSnapshotMetadataResponse? Snapshot,
    IReadOnlyList<FundHoldingPositionResponse>? Positions,
    string? IssuerKey,
    string? IssuerDisplayName,
    DateTimeOffset? LastSuccessfulRetrievalAtUtc,
    FundValidationMetricsResponse? ValidationMetrics);
