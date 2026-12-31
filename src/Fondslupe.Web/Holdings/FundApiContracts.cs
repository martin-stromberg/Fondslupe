namespace Fondslupe.Web.Holdings;

/// <summary>Machine-readable retrieval disclosure of the contract-only milestone.</summary>
/// <param name="IssuerRequestTriggered">Whether this service triggered issuer egress. Always false in step 5.</param>
/// <param name="BackgroundJobQueued">Whether this service queued background work. Always false in step 5.</param>
/// <param name="Mode">Stable processing mode of this API version.</param>
/// <param name="Message">Consumer-readable explanation without operational secrets.</param>
public sealed record FundRetrievalDisclosure(
    bool IssuerRequestTriggered,
    bool BackgroundJobQueued,
    string Mode,
    string Message)
{
    /// <summary>Creates the truthful disclosure of the contract-only milestone.</summary>
    public static FundRetrievalDisclosure ContractMilestoneDisabled() => new(
        false,
        false,
        "disabled-no-retrieval-pipeline",
        "The ISIN is registered, but this contract milestone does not trigger issuer retrieval or background work.");
}

/// <summary>Public metadata of one persisted valid snapshot. Values are copied from storage and never synthesized.</summary>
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
    int PositionCount);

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
/// <param name="State">Machine-readable state such as pending, available, stale or unsupported.</param>
/// <param name="ReasonCode">Stable machine-readable reason for the current contract interpretation.</param>
/// <param name="Message">Consumer-readable explanation.</param>
/// <param name="Registered">Whether the ISIN is registered as desired.</param>
/// <param name="EvaluatedAtUtc">UTC time at which persistent facts were evaluated.</param>
/// <param name="Retrieval">Truthful disclosure of retrieval/background behavior.</param>
/// <param name="HoldingsAvailable">Whether a valid persisted holdings snapshot exists. This is independent of the lifecycle state.</param>
/// <param name="LatestSnapshot">Metadata of the latest valid persisted snapshot, or null when none exists.</param>
public sealed record FundStatusResponse(
    string Isin,
    string State,
    string ReasonCode,
    string Message,
    bool Registered,
    DateTimeOffset EvaluatedAtUtc,
    FundRetrievalDisclosure Retrieval,
    bool HoldingsAvailable,
    FundSnapshotMetadataResponse? LatestSnapshot);

/// <summary>Holdings response of the machine-facing fund contract.</summary>
/// <param name="Isin">Canonical uppercase ISIN.</param>
/// <param name="State">Machine-readable state such as pending, available, stale or unsupported.</param>
/// <param name="ReasonCode">Stable machine-readable reason for the current contract interpretation.</param>
/// <param name="Message">Consumer-readable explanation.</param>
/// <param name="Registered">Whether the ISIN is registered as desired.</param>
/// <param name="EvaluatedAtUtc">UTC time at which persistent facts were evaluated.</param>
/// <param name="Retrieval">Truthful disclosure of retrieval/background behavior.</param>
/// <param name="HoldingsAvailable">Whether a valid persisted holdings snapshot exists. This is independent of the lifecycle state.</param>
/// <param name="Snapshot">Metadata of the latest valid persisted snapshot, or null when none exists.</param>
/// <param name="Positions">Persisted positions when a valid snapshot exists; null when no holdings data exists. Null never means an empty portfolio.</param>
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
    IReadOnlyList<FundHoldingPositionResponse>? Positions);
