using Fondslupe.Web.Holdings;

namespace Fondslupe.Web.Adapters;

/// <summary>Self-description of one issuer adapter for traceability and diagnostics.</summary>
/// <param name="AdapterName">Stable machine-readable adapter name.</param>
/// <param name="IssuerKey">Canonical issuer key used for persistence.</param>
/// <param name="IssuerDisplayName">Human-readable issuer name.</param>
/// <param name="SourceType">The technical source type (for example `xls-download`).</param>
/// <param name="SourceUrlTemplate">The documented issuer source URL or URL template.</param>
/// <param name="Coverage">The canonical coverage the adapter delivers.</param>
/// <param name="AdapterVersion">The adapter implementation version.</param>
public sealed record AdapterSelfDescription(
    string AdapterName,
    string IssuerKey,
    string IssuerDisplayName,
    string SourceType,
    string SourceUrlTemplate,
    SnapshotCoverage Coverage,
    string AdapterVersion);

/// <summary>
/// One issuer snapshot normalized into the unified position model. Optional position fields
/// remain null where the issuer does not deliver them; nothing is invented.
/// </summary>
public sealed record NormalizedAdapterSnapshot(
    string FundIsin,
    string IssuerKey,
    string IssuerDisplayName,
    DateOnly IssuerReferenceDate,
    DateTimeOffset RetrievedAtUtc,
    string SourceKey,
    string SourceUrl,
    SnapshotCoverage Coverage,
    IReadOnlyList<HoldingPosition> Positions,
    string RawFormat,
    long RawByteCount,
    string RawSha256);

/// <summary>Controlled adapter failure with a stable machine-readable error code. Never carries partial positions.</summary>
public sealed class AdapterException : Exception
{
    /// <summary>Initializes a controlled adapter failure.</summary>
    public AdapterException(string errorCode, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        ErrorCode = errorCode;
    }

    /// <summary>Gets the stable machine-readable error code.</summary>
    public string ErrorCode { get; }
}

/// <summary>
/// Plugin seam for issuer-specific holdings retrieval. Implementations must use the supplied
/// egress gateway for every network access and must never build their own network clients.
/// </summary>
public interface IIssuerHoldingsAdapter
{
    /// <summary>Gets the adapter self-description.</summary>
    AdapterSelfDescription SelfDescription { get; }

    /// <summary>Determines without any network access whether this adapter explicitly supports the ISIN.</summary>
    /// <param name="normalizedIsin">The canonical uppercase ISIN.</param>
    bool Supports(string normalizedIsin);

    /// <summary>
    /// Performs the necessary retrieval for exactly this ISIN through the egress gateway and
    /// normalizes the complete response. Throws <see cref="AdapterException"/> for every
    /// controlled failure; partial positions are never returned.
    /// </summary>
    Task<NormalizedAdapterSnapshot> RetrieveAndNormalizeAsync(
        string normalizedIsin,
        IIssuerEgressGateway gateway,
        CancellationToken cancellationToken = default);
}
