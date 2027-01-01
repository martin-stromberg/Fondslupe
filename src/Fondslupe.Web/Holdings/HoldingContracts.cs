using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace Fondslupe.Web.Holdings;

/// <summary>Machine-readable state of a fund's validated holdings data.</summary>
public enum FundDataState
{
    /// <summary>A valid snapshot exists and the last successful validation is inside the freshness window.</summary>
    Available,

    /// <summary>No valid snapshot exists yet; initial retrieval is durably queued but not actively executing.</summary>
    Pending,

    /// <summary>No valid snapshot exists yet; the durable initial-retrieval job is actively executing.</summary>
    InProgress,

    /// <summary>No valid snapshot exists because the controlled initial retrieval or validation failed.</summary>
    Failed,

    /// <summary>The fund or its issuer has explicitly been marked as unsupported.</summary>
    Unsupported,

    /// <summary>A valid snapshot exists, but no successful validated refresh occurred inside the freshness window.</summary>
    Stale,
}

/// <summary>Result category of one snapshot import attempt.</summary>
public enum SnapshotImportOutcome
{
    /// <summary>A new valid snapshot was appended.</summary>
    Accepted,

    /// <summary>The exact source content was already present; no duplicate snapshot was appended.</summary>
    AcceptedExisting,

    /// <summary>The imported content failed validation and no valid snapshot was written.</summary>
    Rejected,
}

/// <summary>Canonical coverage identity of a holdings snapshot.</summary>
public sealed record SnapshotCoverage
{
    private SnapshotCoverage(string kind, string profile)
    {
        Kind = kind;
        Profile = profile;
    }

    /// <summary>Gets the canonical full-coverage identity.</summary>
    public static SnapshotCoverage Full { get; } = new("full", "full");

    /// <summary>Gets the persisted coverage kind (`full` or `partial`).</summary>
    public string Kind { get; }

    /// <summary>Gets the source-specific coverage profile. Full coverage always uses `full`.</summary>
    public string Profile { get; }

    /// <summary>Gets whether this identity is full coverage.</summary>
    public bool IsFull => Kind == "full";

    /// <summary>Creates a partial-coverage identity with a mandatory non-empty profile.</summary>
    public static SnapshotCoverage Partial(string profile)
    {
        if (string.IsNullOrWhiteSpace(profile))
        {
            throw new ArgumentException("A partial coverage profile must not be empty.", nameof(profile));
        }

        var normalized = profile.Trim();
        if (normalized.Equals("full", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("The profile name 'full' is reserved for full coverage.", nameof(profile));
        }

        return new SnapshotCoverage("partial", normalized);
    }

    /// <summary>Rehydrates a coverage identity persisted by this application.</summary>
    public static SnapshotCoverage FromStorage(string kind, string profile)
    {
        if (kind == "full" && profile == "full")
        {
            return Full;
        }

        if (kind == "partial" && !string.IsNullOrWhiteSpace(profile) && profile != "full")
        {
            return new SnapshotCoverage(kind, profile);
        }

        throw new InvalidOperationException($"Invalid persisted coverage identity '{kind}/{profile}'.");
    }
}

/// <summary>One normalized position as delivered by a source. Optional values remain null when not delivered.</summary>
public sealed record HoldingPosition(
    string? Isin,
    string? Name,
    string? Ticker,
    decimal WeightPercent,
    string? Country,
    string? Sector,
    string? Currency,
    string? AssetClass);

/// <summary>Input for validation and append-only persistence of one source snapshot.</summary>
public sealed record SnapshotImport(
    string FundIsin,
    string? IssuerKey,
    string? IssuerDisplayName,
    DateOnly IssuerReferenceDate,
    DateTimeOffset RetrievedAtUtc,
    string? SourceKey,
    string? SourceUrl,
    SnapshotCoverage Coverage,
    IReadOnlyList<HoldingPosition>? Positions);

/// <summary>Result of one import attempt.</summary>
public sealed record SnapshotImportResult(
    SnapshotImportOutcome Outcome,
    long? SnapshotId,
    string? ViolationCode,
    string Message,
    IReadOnlyDictionary<string, object?> Metrics)
{
    /// <summary>Gets whether validation accepted the input, including an already existing exact duplicate.</summary>
    public bool Accepted => Outcome is SnapshotImportOutcome.Accepted or SnapshotImportOutcome.AcceptedExisting;
}

/// <summary>One persisted position including its stable source order.</summary>
public sealed record StoredPosition(
    int PositionIndex,
    string? Isin,
    string? Name,
    string? Ticker,
    decimal WeightPercent,
    string? Country,
    string? Sector,
    string? Currency,
    string? AssetClass);

/// <summary>One immutable valid snapshot with all positions.</summary>
public sealed record StoredSnapshot(
    long Id,
    string FundIsin,
    DateOnly IssuerReferenceDate,
    DateTimeOffset RetrievedAtUtc,
    DateTimeOffset ImportedAtUtc,
    string SourceKey,
    string SourceUrl,
    SnapshotCoverage Coverage,
    string ContentHash,
    int PositionCount,
    IReadOnlyList<StoredPosition> Positions);

/// <summary>One persisted validation decision prepared for later adapter-health reporting.</summary>
public sealed record SnapshotValidationEventRecord(
    long Id,
    DateTimeOffset OccurredAtUtc,
    string FundIsin,
    string SourceKey,
    string SourceUrl,
    SnapshotCoverage Coverage,
    DateOnly? IssuerReferenceDate,
    string Outcome,
    string? ViolationCode,
    string Message,
    string MetricsJson,
    long? SnapshotId);

/// <summary>Deterministic fund data state derived from persistent facts at a specific evaluation time.</summary>
public sealed record FundStateSnapshot(
    string Isin,
    FundDataState State,
    string Reason,
    DateTimeOffset EvaluatedAtUtc,
    long? LatestValidSnapshotId,
    DateOnly? LatestIssuerReferenceDate,
    DateTimeOffset? LastSuccessfulValidationAtUtc)
{
    /// <summary>Gets the lower-case wire/state name required by the project contract.</summary>
    public string StateName => State == FundDataState.InProgress ? "in-progress" : State.ToString().ToLowerInvariant();
}

/// <summary>Issuer facts attached to a registered fund. Values are persistent facts, never inferred from the ISIN.</summary>
/// <param name="IssuerKey">Canonical issuer key.</param>
/// <param name="DisplayName">Issuer display name.</param>
/// <param name="SupportState">Persistent issuer support state.</param>
public sealed record FundIssuerInfo(string IssuerKey, string DisplayName, string SupportState);

/// <summary>Configurable validation thresholds; the defaults are the binding project acceptance values.</summary>
public sealed record SnapshotValidationOptions
{
    private const string Prefix = "Fondslupe:SnapshotValidation:";

    /// <summary>Gets the minimum inclusive full-coverage weight sum in percent.</summary>
    public decimal FullCoverageMinimumWeightPercent { get; init; } = 98m;

    /// <summary>Gets the maximum inclusive full-coverage weight sum in percent.</summary>
    public decimal FullCoverageMaximumWeightPercent { get; init; } = 102m;

    /// <summary>Gets the maximum accepted calendar age of the issuer reference date.</summary>
    public int ReferenceDataMaximumAgeDays { get; init; } = 10;

    /// <summary>Gets the number of hours without successful validation after which data is stale.</summary>
    public int StaleAfterHours { get; init; } = 72;

    /// <summary>Gets the staleness threshold as a time span.</summary>
    public TimeSpan StaleAfter => TimeSpan.FromHours(StaleAfterHours);

    /// <summary>Loads options from configuration, preserving binding project defaults for missing values.</summary>
    public static SnapshotValidationOptions Load(IConfiguration? configuration)
    {
        var options = new SnapshotValidationOptions
        {
            FullCoverageMinimumWeightPercent = GetDecimal(configuration, nameof(FullCoverageMinimumWeightPercent), 98m),
            FullCoverageMaximumWeightPercent = GetDecimal(configuration, nameof(FullCoverageMaximumWeightPercent), 102m),
            ReferenceDataMaximumAgeDays = GetInt32(configuration, nameof(ReferenceDataMaximumAgeDays), 10),
            StaleAfterHours = GetInt32(configuration, nameof(StaleAfterHours), 72),
        };
        options.Validate();
        return options;
    }

    /// <summary>Validates the effective threshold relation.</summary>
    public void Validate()
    {
        if (FullCoverageMinimumWeightPercent < 0m
            || FullCoverageMaximumWeightPercent < FullCoverageMinimumWeightPercent
            || ReferenceDataMaximumAgeDays < 0
            || StaleAfterHours <= 0)
        {
            throw new InvalidOperationException(
                "Invalid snapshot validation thresholds. Require 0 <= minimum <= maximum, maximum age >= 0 and stale hours > 0.");
        }
    }

    private static decimal GetDecimal(IConfiguration? configuration, string key, decimal fallback)
    {
        var raw = configuration?[Prefix + key];
        if (string.IsNullOrWhiteSpace(raw))
        {
            return fallback;
        }

        if (!decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var value))
        {
            throw new InvalidOperationException($"Configuration value '{Prefix}{key}' is not an invariant decimal number.");
        }

        return value;
    }

    private static int GetInt32(IConfiguration? configuration, string key, int fallback)
    {
        var raw = configuration?[Prefix + key];
        if (string.IsNullOrWhiteSpace(raw))
        {
            return fallback;
        }

        if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
        {
            throw new InvalidOperationException($"Configuration value '{Prefix}{key}' is not an integer.");
        }

        return value;
    }
}
