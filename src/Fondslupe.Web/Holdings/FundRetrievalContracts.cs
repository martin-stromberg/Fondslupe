namespace Fondslupe.Web.Holdings;

/// <summary>
/// Future trigger boundary for lazy initial retrieval. Step 5 deliberately never invokes it;
/// later adapter/lazy-loading steps replace the inert implementation with real scheduling.
/// </summary>
public interface IFundInitialRetrievalScheduler
{
    /// <summary>Schedules exactly one initial retrieval for a normalized ISIN in a future implementation.</summary>
    /// <param name="normalizedIsin">The canonical uppercase ISIN.</param>
    void ScheduleInitialRetrieval(string normalizedIsin);
}

/// <summary>Inert production implementation for the contract-only milestone.</summary>
public sealed class DisabledFundInitialRetrievalScheduler : IFundInitialRetrievalScheduler
{
    /// <inheritdoc />
    public void ScheduleInitialRetrieval(string normalizedIsin)
    {
        // Intentionally no operation. Step 5 must not create background work, issuer egress
        // or the illusion of a retrieval pipeline. The method exists so the later lazy-loading
        // step has one explicit boundary to implement rather than a parallel architecture.
    }
}
