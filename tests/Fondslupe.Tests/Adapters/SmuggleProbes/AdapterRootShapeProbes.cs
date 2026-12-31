// Root-recognition fixtures (round-5 correction, AK 6.7). These types exist as COMPILED artifacts
// in the test assembly and are never executed. Every shape carries the examiner's exact payload —
// System.Xml.XmlUrlResolver, HTTP-capable without any System.Net metadata — so a failing root
// recognition cannot hide behind a green inventory diff: each shape has its own regression test
// asserting that the strict scan reports the payload inside that shape's hull.

namespace Fondslupe.Web.Adapters;

/// <summary>Shape A: direct SPI implementation carrying the XmlUrlResolver facade payload.</summary>
internal sealed class DirectSpiXmlEgressShapeProbe : IIssuerHoldingsAdapter
{
    public AdapterSelfDescription SelfDescription => throw new System.NotSupportedException();

    public bool Supports(string normalizedIsin) => false;

    public System.Threading.Tasks.Task<NormalizedAdapterSnapshot> RetrieveAndNormalizeAsync(
        string normalizedIsin,
        IIssuerEgressGateway gateway,
        System.Threading.CancellationToken cancellationToken = default)
    {
        _ = new System.Xml.XmlUrlResolver().GetEntity(
            new System.Uri("urn:scan-probe"), null, typeof(System.IO.Stream));
        throw new System.NotSupportedException();
    }
}

/// <summary>Shape B base: non-generic abstract base implementing the SPI. Must never be a root itself.</summary>
internal abstract class NonGenericBaseShapeProbe : IIssuerHoldingsAdapter
{
    public abstract AdapterSelfDescription SelfDescription { get; }

    public abstract bool Supports(string normalizedIsin);

    public abstract System.Threading.Tasks.Task<NormalizedAdapterSnapshot> RetrieveAndNormalizeAsync(
        string normalizedIsin,
        IIssuerEgressGateway gateway,
        System.Threading.CancellationToken cancellationToken = default);
}

/// <summary>Shape B: concrete derivative over a non-generic abstract base, carrying the payload.</summary>
internal sealed class NonGenericDerivedXmlEgressShapeProbe : NonGenericBaseShapeProbe
{
    public override AdapterSelfDescription SelfDescription => throw new System.NotSupportedException();

    public override bool Supports(string normalizedIsin) => false;

    public override System.Threading.Tasks.Task<NormalizedAdapterSnapshot> RetrieveAndNormalizeAsync(
        string normalizedIsin,
        IIssuerEgressGateway gateway,
        System.Threading.CancellationToken cancellationToken = default)
    {
        _ = new System.Xml.XmlUrlResolver().GetEntity(
            new System.Uri("urn:scan-probe"), null, typeof(System.IO.Stream));
        throw new System.NotSupportedException();
    }
}

/// <summary>
/// Shape C base: the examiner's exact round-5 evasion form — an abstract GENERIC base implementing
/// the SPI. Alone it is harmless and must never be a root; the danger sits in the closed derivative.
/// </summary>
internal abstract class GenericBaseShapeProbe<T> : IIssuerHoldingsAdapter
{
    public abstract AdapterSelfDescription SelfDescription { get; }

    public abstract bool Supports(string normalizedIsin);

    public abstract System.Threading.Tasks.Task<NormalizedAdapterSnapshot> RetrieveAndNormalizeAsync(
        string normalizedIsin,
        IIssuerEgressGateway gateway,
        System.Threading.CancellationToken cancellationToken = default);
}

/// <summary>
/// Shape C: the exact examiner probe — concrete adapter hidden behind a generic base-class
/// instantiation. Before the correction this type was invisible to root selection because its
/// compiled base type is a GenericInstanceType, so its XmlUrlResolver passed all scan tests.
/// </summary>
internal sealed class GenericBaseXmlEgressShapeProbe : GenericBaseShapeProbe<object>
{
    public override AdapterSelfDescription SelfDescription => throw new System.NotSupportedException();

    public override bool Supports(string normalizedIsin) => false;

    public override System.Threading.Tasks.Task<NormalizedAdapterSnapshot> RetrieveAndNormalizeAsync(
        string normalizedIsin,
        IIssuerEgressGateway gateway,
        System.Threading.CancellationToken cancellationToken = default)
    {
        _ = new System.Xml.XmlUrlResolver().GetEntity(
            new System.Uri("urn:scan-probe"), null, typeof(System.IO.Stream));
        throw new System.NotSupportedException();
    }
}

/// <summary>Shape D interface: derived generic SPI interface; implementations compile to generic instance interface entries.</summary>
internal interface IGenericSpiShapeProbe<T> : IIssuerHoldingsAdapter
{
}

/// <summary>Shape D: concrete implementation of a generically instantiated derived interface, carrying the payload.</summary>
internal sealed class GenericInterfaceXmlEgressShapeProbe : IGenericSpiShapeProbe<object>
{
    public AdapterSelfDescription SelfDescription => throw new System.NotSupportedException();

    public bool Supports(string normalizedIsin) => false;

    public System.Threading.Tasks.Task<NormalizedAdapterSnapshot> RetrieveAndNormalizeAsync(
        string normalizedIsin,
        IIssuerEgressGateway gateway,
        System.Threading.CancellationToken cancellationToken = default)
    {
        _ = new System.Xml.XmlUrlResolver().GetEntity(
            new System.Uri("urn:scan-probe"), null, typeof(System.IO.Stream));
        throw new System.NotSupportedException();
    }
}

/// <summary>
/// Negative shape: an open generic type definition can never be instantiated without a
/// construction and therefore must never be a scan root; its closed derivatives are roots instead.
/// </summary>
internal class OpenGenericShapeProbe<T> : IIssuerHoldingsAdapter
{
    public AdapterSelfDescription SelfDescription => throw new System.NotSupportedException();

    public bool Supports(string normalizedIsin) => false;

    public System.Threading.Tasks.Task<NormalizedAdapterSnapshot> RetrieveAndNormalizeAsync(
        string normalizedIsin,
        IIssuerEgressGateway gateway,
        System.Threading.CancellationToken cancellationToken = default)
        => throw new System.NotSupportedException();
}
