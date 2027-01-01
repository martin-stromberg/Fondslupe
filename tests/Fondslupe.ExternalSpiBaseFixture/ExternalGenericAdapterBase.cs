using Fondslupe.Web.Adapters;

namespace Fondslupe.ExternalSpiBaseFixture;

/// <summary>
/// External generic SPI-base fixture for the adapter metadata scan. It deliberately lives outside
/// the scanned test assembly so root recognition must resolve the external inheritance chain.
/// </summary>
public abstract class ExternalGenericAdapterBase<T> : IIssuerHoldingsAdapter
{
    /// <inheritdoc />
    public abstract AdapterSelfDescription SelfDescription { get; }

    /// <inheritdoc />
    public abstract bool Supports(string normalizedIsin);

    /// <inheritdoc />
    public abstract Task<NormalizedAdapterSnapshot> RetrieveAndNormalizeAsync(
        string normalizedIsin,
        IIssuerEgressGateway gateway,
        CancellationToken cancellationToken = default);
}
