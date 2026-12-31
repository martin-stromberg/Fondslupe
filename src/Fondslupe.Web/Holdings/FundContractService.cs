namespace Fondslupe.Web.Holdings;

/// <summary>
/// Builds the machine-facing fund contract strictly from validated input and persistent facts.
/// The service registers desired ISIN but deliberately performs no issuer or background retrieval.
/// </summary>
public sealed class FundContractService
{
    private readonly HoldingsSnapshotService _snapshots;

    /// <summary>Initializes the contract service.</summary>
    /// <param name="snapshots">Existing snapshot and registration core.</param>
    /// <param name="initialRetrievalScheduler">
    /// Future retrieval boundary. It is required by this service so tests can prove that the
    /// contract milestone never reaches it; step 5 intentionally performs no scheduling call.
    /// </param>
    public FundContractService(HoldingsSnapshotService snapshots, IFundInitialRetrievalScheduler initialRetrievalScheduler)
    {
        _snapshots = snapshots;
        ArgumentNullException.ThrowIfNull(initialRetrievalScheduler);
    }

    /// <summary>Registers the normalized ISIN idempotently and returns its current status.</summary>
    /// <param name="normalizedIsin">A syntactically valid canonical uppercase ISIN.</param>
    /// <returns>The machine-readable status response.</returns>
    public FundStatusResponse GetStatus(string normalizedIsin)
    {
        var state = RegisterAndReadState(normalizedIsin);
        var snapshot = ReadLatestSnapshot(normalizedIsin);
        return new FundStatusResponse(
            normalizedIsin,
            state.StateName,
            ReasonCodeFor(state),
            MessageFor(state),
            Registered: true,
            state.EvaluatedAtUtc,
            FundRetrievalDisclosure.ContractMilestoneDisabled(),
            snapshot is not null,
            snapshot is null ? null : MapMetadata(snapshot));
    }

    /// <summary>Registers the normalized ISIN idempotently and returns current holdings facts.</summary>
    /// <param name="normalizedIsin">A syntactically valid canonical uppercase ISIN.</param>
    /// <returns>The machine-readable holdings response.</returns>
    public FundHoldingsResponse GetHoldings(string normalizedIsin)
    {
        var state = RegisterAndReadState(normalizedIsin);
        var snapshot = ReadLatestSnapshot(normalizedIsin);
        return new FundHoldingsResponse(
            normalizedIsin,
            state.StateName,
            ReasonCodeFor(state),
            MessageFor(state),
            Registered: true,
            state.EvaluatedAtUtc,
            FundRetrievalDisclosure.ContractMilestoneDisabled(),
            snapshot is not null,
            snapshot is null ? null : MapMetadata(snapshot),
            snapshot?.Positions.Select(MapPosition).ToArray());
    }

    private FundStateSnapshot RegisterAndReadState(string normalizedIsin)
    {
        // This is deliberately only a registration. In particular, the future retrieval scheduler
        // is not invoked here. Step 7 will introduce exactly one deduplicated lazy-retrieval trigger;
        // treating this contract milestone as if that pipeline already existed would be dishonest.
        _snapshots.EnsureFund(normalizedIsin);
        return _snapshots.GetFundState(normalizedIsin);
    }

    private StoredSnapshot? ReadLatestSnapshot(string normalizedIsin) => _snapshots.GetLatestValidSnapshot(normalizedIsin);

    private static string ReasonCodeFor(FundStateSnapshot state)
    {
        return state.State switch
        {
            FundDataState.Pending => "registered-no-retrieval-pipeline",
            FundDataState.Available => "valid-snapshot-fresh",
            FundDataState.Stale => "valid-snapshot-stale",
            FundDataState.Unsupported => "unsupported",
            _ => "unknown",
        };
    }

    private static string MessageFor(FundStateSnapshot state)
    {
        return state.State switch
        {
            FundDataState.Pending =>
                "The ISIN is registered as desired. No issuer retrieval pipeline has run in this contract milestone, so no holdings data exists yet.",
            FundDataState.Available => "A validated snapshot exists and is inside the configured freshness window.",
            FundDataState.Stale => "A validated snapshot exists, but the configured freshness window has elapsed without a successful validated refresh.",
            FundDataState.Unsupported => string.IsNullOrWhiteSpace(state.Reason) ? "The fund or issuer is unsupported." : state.Reason,
            _ => state.Reason,
        };
    }

    private static FundSnapshotMetadataResponse MapMetadata(StoredSnapshot snapshot)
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
            snapshot.PositionCount);
    }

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
}
