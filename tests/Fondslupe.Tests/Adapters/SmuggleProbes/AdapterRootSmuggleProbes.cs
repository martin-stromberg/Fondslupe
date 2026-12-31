namespace Fondslupe.Web.Adapters;

/// <summary>Derived probe interface: the adapter SPI is reached only transitively, never as a direct interface entry.</summary>
internal interface IDerivedXmlFacadeAdapterProbe : IIssuerHoldingsAdapter
{
}

/// <summary>
/// Root-selection probe: this concrete type implements the adapter SPI only through a derived
/// interface. It additionally delegates the XmlUrlResolver facade to a helper outside the adapter
/// namespace, so a passing scan must prove both transitive root recognition and transitive hull
/// construction. The type is never executed.
/// </summary>
internal sealed class IndirectSpiXmlFacadeAdapterProbe : IDerivedXmlFacadeAdapterProbe
{
    public AdapterSelfDescription SelfDescription => throw new System.NotSupportedException();

    public bool Supports(string normalizedIsin) => false;

    public System.Threading.Tasks.Task<NormalizedAdapterSnapshot> RetrieveAndNormalizeAsync(
        string normalizedIsin,
        IIssuerEgressGateway gateway,
        System.Threading.CancellationToken cancellationToken = default)
        => throw new System.NotSupportedException();

    public object? Fetch(System.Uri uri)
        => Fondslupe.Web.Infrastructure.XmlFacadeEgressHelperProbe.Fetch(uri);
}
