namespace Fondslupe.Web.Adapters;

/// <summary>
/// Selects the one adapter that explicitly supports a normalized ISIN. The resolution never
/// guesses: no match means unsupported, multiple matches are a fail-closed configuration error.
/// Resolution performs no network access.
/// </summary>
public sealed class IssuerAdapterResolver
{
    private readonly IReadOnlyList<IIssuerHoldingsAdapter> _adapters;

    /// <summary>Initializes the resolver with all registered adapters.</summary>
    public IssuerAdapterResolver(IEnumerable<IIssuerHoldingsAdapter> adapters)
    {
        _adapters = adapters.ToArray();
    }

    /// <summary>Gets the self-descriptions of all registered adapters.</summary>
    public IReadOnlyList<AdapterSelfDescription> DescribeAdapters()
        => _adapters.Select(adapter => adapter.SelfDescription).ToArray();

    /// <summary>Resolves the single supporting adapter or returns null when no adapter explicitly supports the ISIN.</summary>
    /// <exception cref="InvalidOperationException">More than one adapter claims the same ISIN.</exception>
    public IIssuerHoldingsAdapter? Resolve(string normalizedIsin)
    {
        var matches = _adapters.Where(adapter => adapter.Supports(normalizedIsin)).ToArray();
        if (matches.Length > 1)
        {
            throw new InvalidOperationException(
                $"Ambiguous adapter configuration: {matches.Length} adapters claim ISIN '{normalizedIsin}'. Refusing to guess.");
        }

        return matches.Length == 1 ? matches[0] : null;
    }
}
