using Fondslupe.Web.Holdings;

namespace Fondslupe.Web.Adapters;

/// <summary>Outcome category of one headless adapter retrieval.</summary>
public enum AdapterRetrievalOutcome
{
    /// <summary>The normalized snapshot passed validation and was persisted (or was an exact duplicate).</summary>
    Imported,

    /// <summary>The adapter delivered a complete snapshot, but the mandatory validation rejected it.</summary>
    ValidationRejected,

    /// <summary>The adapter failed in a controlled way; nothing was persisted.</summary>
    AdapterFailed,

    /// <summary>No adapter explicitly supports the ISIN; the fund was marked unsupported without any network access.</summary>
    Unsupported,

    /// <summary>The supplied ISIN is syntactically invalid; nothing was persisted or fetched.</summary>
    InvalidIsin,
}

/// <summary>Result of one headless adapter retrieval execution.</summary>
public sealed record AdapterRetrievalResult(
    AdapterRetrievalOutcome Outcome,
    string? ErrorCode,
    string Message,
    long? SnapshotId = null,
    string? AdapterName = null);

/// <summary>
/// Headless execution path for issuer adapter retrieval: ISIN validation, explicit issuer
/// recognition, exactly one adapter retrieval through the single egress gateway, mandatory
/// validation and append-only persistence. The service performs no scheduling itself; step 7
/// wires it into lazy loading. Failures never alter existing valid snapshots.
/// </summary>
public sealed class IssuerAdapterRetrievalService
{
    private readonly HoldingsSnapshotService _snapshots;
    private readonly IssuerAdapterResolver _resolver;
    private readonly IIssuerEgressGateway _gateway;
    private readonly ILogger<IssuerAdapterRetrievalService> _logger;

    /// <summary>Initializes the headless retrieval service.</summary>
    public IssuerAdapterRetrievalService(
        HoldingsSnapshotService snapshots,
        IssuerAdapterResolver resolver,
        IIssuerEgressGateway gateway,
        ILogger<IssuerAdapterRetrievalService> logger)
    {
        _snapshots = snapshots;
        _resolver = resolver;
        _gateway = gateway;
        _logger = logger;
    }

    /// <summary>Executes exactly one retrieval for one ISIN without any UI involvement.</summary>
    public async Task<AdapterRetrievalResult> RetrieveOnceAsync(string isin, CancellationToken cancellationToken = default)
    {
        if (!IsinValidator.TryNormalize(isin, out var normalizedIsin))
        {
            _logger.LogWarning("Adapter retrieval rejected: invalid ISIN input");
            return new AdapterRetrievalResult(AdapterRetrievalOutcome.InvalidIsin, "invalid-isin", "The ISIN is syntactically invalid.");
        }

        IIssuerHoldingsAdapter adapter;
        try
        {
            var resolved = _resolver.Resolve(normalizedIsin);
            if (resolved is null)
            {
                const string reason = "no-adapter-for-issuer";
                _snapshots.MarkFundUnsupported(normalizedIsin, reason);
                _logger.LogInformation("Adapter retrieval for {FundIsin}: no supporting adapter; fund marked unsupported without network access", normalizedIsin);
                return new AdapterRetrievalResult(AdapterRetrievalOutcome.Unsupported, reason, "No adapter explicitly supports this ISIN; the fund was marked unsupported.");
            }

            adapter = resolved;
        }
        catch (InvalidOperationException exception)
        {
            _logger.LogError(exception, "Adapter retrieval for {FundIsin} failed closed: ambiguous adapter configuration", normalizedIsin);
            return new AdapterRetrievalResult(AdapterRetrievalOutcome.AdapterFailed, "ambiguous-adapter-configuration", exception.Message);
        }

        _logger.LogInformation(
            "Adapter retrieval started for {FundIsin} via {AdapterName} ({AdapterVersion})",
            normalizedIsin,
            adapter.SelfDescription.AdapterName,
            adapter.SelfDescription.AdapterVersion);

        NormalizedAdapterSnapshot normalized;
        try
        {
            normalized = await adapter.RetrieveAndNormalizeAsync(normalizedIsin, _gateway, cancellationToken).ConfigureAwait(false);
        }
        catch (AdapterException exception)
        {
            _logger.LogWarning(
                "Adapter retrieval for {FundIsin} failed controlled with {AdapterErrorCode}: {AdapterErrorMessage}",
                normalizedIsin,
                exception.ErrorCode,
                exception.Message);
            return new AdapterRetrievalResult(AdapterRetrievalOutcome.AdapterFailed, exception.ErrorCode, exception.Message, AdapterName: adapter.SelfDescription.AdapterName);
        }

        var import = new SnapshotImport(
            normalized.FundIsin,
            normalized.IssuerKey,
            normalized.IssuerDisplayName,
            normalized.IssuerReferenceDate,
            normalized.RetrievedAtUtc,
            normalized.SourceKey,
            normalized.SourceUrl,
            normalized.Coverage,
            normalized.Positions);

        var importResult = _snapshots.ImportSnapshot(import);
        if (importResult.Outcome == SnapshotImportOutcome.Rejected)
        {
            _logger.LogWarning(
                "Adapter retrieval for {FundIsin}: validation rejected the snapshot with {ValidationCode}: {ValidationMessage}",
                normalizedIsin,
                importResult.ViolationCode,
                importResult.Message);
            return new AdapterRetrievalResult(
                AdapterRetrievalOutcome.ValidationRejected,
                importResult.ViolationCode,
                importResult.Message,
                AdapterName: adapter.SelfDescription.AdapterName);
        }

        _logger.LogInformation(
            "Adapter retrieval for {FundIsin} completed: {ImportOutcome}, snapshot {SnapshotId}, reference date {ReferenceDate}, source {SourceUrl}",
            normalizedIsin,
            importResult.Outcome,
            importResult.SnapshotId,
            normalized.IssuerReferenceDate,
            normalized.SourceUrl);
        return new AdapterRetrievalResult(
            AdapterRetrievalOutcome.Imported,
            null,
            importResult.Message,
            importResult.SnapshotId,
            adapter.SelfDescription.AdapterName);
    }
}
