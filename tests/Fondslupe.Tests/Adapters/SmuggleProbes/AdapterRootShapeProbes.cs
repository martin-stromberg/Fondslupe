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

/// <summary>
/// Round-6 external-chain probe: the only visible SPI implementation edge is carried by a generic
/// base in another assembly. Root recognition must resolve that external base or this concrete
/// adapter and its payload remain invisible.
/// </summary>
internal sealed class ExternalBaseRootProbe : Fondslupe.ExternalSpiBaseFixture.ExternalGenericAdapterBase<object>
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

// Round-6 committed depth probes: shapes the independent verifier previously exercised only in a
// temporary harness. They are intentionally repetitive — each concrete root carries the payload in
// its own compiled type, so root recognition rather than helper reachability is what is proven.
internal abstract class ChainLevelCProbe<T> : IIssuerHoldingsAdapter
{
    public abstract AdapterSelfDescription SelfDescription { get; }

    public abstract bool Supports(string normalizedIsin);

    public abstract System.Threading.Tasks.Task<NormalizedAdapterSnapshot> RetrieveAndNormalizeAsync(
        string normalizedIsin,
        IIssuerEgressGateway gateway,
        System.Threading.CancellationToken cancellationToken = default);
}

internal abstract class ChainLevelBProbe<T> : ChainLevelCProbe<T>
{
}

internal sealed class ChainLevelARootProbe : ChainLevelBProbe<int>
{
    public override AdapterSelfDescription SelfDescription => throw new System.NotSupportedException();

    public override bool Supports(string normalizedIsin) => false;

    public override System.Threading.Tasks.Task<NormalizedAdapterSnapshot> RetrieveAndNormalizeAsync(
        string normalizedIsin,
        IIssuerEgressGateway gateway,
        System.Threading.CancellationToken cancellationToken = default)
        => throw new System.NotSupportedException();

    private static void Payload()
    {
        _ = new System.Xml.XmlUrlResolver().GetEntity(
            new System.Uri("urn:scan-probe"), null, typeof(System.IO.Stream));
    }
}

internal abstract class DeepLevel4Probe<T> : IIssuerHoldingsAdapter
{
    public abstract AdapterSelfDescription SelfDescription { get; }

    public abstract bool Supports(string normalizedIsin);

    public abstract System.Threading.Tasks.Task<NormalizedAdapterSnapshot> RetrieveAndNormalizeAsync(
        string normalizedIsin,
        IIssuerEgressGateway gateway,
        System.Threading.CancellationToken cancellationToken = default);
}

internal abstract class DeepLevel3Probe<T> : DeepLevel4Probe<T>
{
}

internal abstract class DeepLevel2Probe<T> : DeepLevel3Probe<T>
{
}

internal abstract class DeepLevel1Probe<T> : DeepLevel2Probe<T>
{
}

internal sealed class DeepGenericChainRootProbe : DeepLevel1Probe<int>
{
    public override AdapterSelfDescription SelfDescription => throw new System.NotSupportedException();

    public override bool Supports(string normalizedIsin) => false;

    public override System.Threading.Tasks.Task<NormalizedAdapterSnapshot> RetrieveAndNormalizeAsync(
        string normalizedIsin,
        IIssuerEgressGateway gateway,
        System.Threading.CancellationToken cancellationToken = default)
        => throw new System.NotSupportedException();

    private static void Payload()
    {
        _ = new System.Xml.XmlUrlResolver().GetEntity(
            new System.Uri("urn:scan-probe"), null, typeof(System.IO.Stream));
    }
}

internal interface IGenericInterfaceLevel3Probe<T> : IIssuerHoldingsAdapter
{
}

internal interface IGenericInterfaceLevel2Probe<T> : IGenericInterfaceLevel3Probe<T>
{
}

internal interface IGenericInterfaceLevel1Probe<T> : IGenericInterfaceLevel2Probe<T>
{
}

internal sealed class GenericInterfaceChainRootProbe : IGenericInterfaceLevel1Probe<int>
{
    public AdapterSelfDescription SelfDescription => throw new System.NotSupportedException();

    public bool Supports(string normalizedIsin) => false;

    public System.Threading.Tasks.Task<NormalizedAdapterSnapshot> RetrieveAndNormalizeAsync(
        string normalizedIsin,
        IIssuerEgressGateway gateway,
        System.Threading.CancellationToken cancellationToken = default)
        => throw new System.NotSupportedException();

    private static void Payload()
    {
        _ = new System.Xml.XmlUrlResolver().GetEntity(
            new System.Uri("urn:scan-probe"), null, typeof(System.IO.Stream));
    }
}

internal interface IMixedGenericInterfaceProbe<T> : IIssuerHoldingsAdapter
{
}

internal abstract class MixedGenericBaseProbe<T> : IMixedGenericInterfaceProbe<T>
{
    public abstract AdapterSelfDescription SelfDescription { get; }

    public abstract bool Supports(string normalizedIsin);

    public abstract System.Threading.Tasks.Task<NormalizedAdapterSnapshot> RetrieveAndNormalizeAsync(
        string normalizedIsin,
        IIssuerEgressGateway gateway,
        System.Threading.CancellationToken cancellationToken = default);
}

internal sealed class MixedGenericRootProbe : MixedGenericBaseProbe<int>
{
    public override AdapterSelfDescription SelfDescription => throw new System.NotSupportedException();

    public override bool Supports(string normalizedIsin) => false;

    public override System.Threading.Tasks.Task<NormalizedAdapterSnapshot> RetrieveAndNormalizeAsync(
        string normalizedIsin,
        IIssuerEgressGateway gateway,
        System.Threading.CancellationToken cancellationToken = default)
        => throw new System.NotSupportedException();

    private static void Payload()
    {
        _ = new System.Xml.XmlUrlResolver().GetEntity(
            new System.Uri("urn:scan-probe"), null, typeof(System.IO.Stream));
    }
}

internal static class GenericOuterProbe<TOuter>
{
    internal abstract class NestedGenericBaseProbe<T> : IIssuerHoldingsAdapter
    {
        public abstract AdapterSelfDescription SelfDescription { get; }

        public abstract bool Supports(string normalizedIsin);

        public abstract System.Threading.Tasks.Task<NormalizedAdapterSnapshot> RetrieveAndNormalizeAsync(
            string normalizedIsin,
            IIssuerEgressGateway gateway,
            System.Threading.CancellationToken cancellationToken = default);
    }
}

internal sealed class NestedGenericBaseRootProbe : GenericOuterProbe<object>.NestedGenericBaseProbe<int>
{
    public override AdapterSelfDescription SelfDescription => throw new System.NotSupportedException();

    public override bool Supports(string normalizedIsin) => false;

    public override System.Threading.Tasks.Task<NormalizedAdapterSnapshot> RetrieveAndNormalizeAsync(
        string normalizedIsin,
        IIssuerEgressGateway gateway,
        System.Threading.CancellationToken cancellationToken = default)
        => throw new System.NotSupportedException();

    private static void Payload()
    {
        _ = new System.Xml.XmlUrlResolver().GetEntity(
            new System.Uri("urn:scan-probe"), null, typeof(System.IO.Stream));
    }
}

internal interface INonGenericInterfaceChainRootProbe : IGenericInterfaceLevel1Probe<int>
{
}

internal sealed class NonGenericInterfaceChainRootProbe : INonGenericInterfaceChainRootProbe
{
    public AdapterSelfDescription SelfDescription => throw new System.NotSupportedException();

    public bool Supports(string normalizedIsin) => false;

    public System.Threading.Tasks.Task<NormalizedAdapterSnapshot> RetrieveAndNormalizeAsync(
        string normalizedIsin,
        IIssuerEgressGateway gateway,
        System.Threading.CancellationToken cancellationToken = default)
        => throw new System.NotSupportedException();

    private static void Payload()
    {
        _ = new System.Xml.XmlUrlResolver().GetEntity(
            new System.Uri("urn:scan-probe"), null, typeof(System.IO.Stream));
    }
}

internal abstract class NonGenericIntermediateProbe : ChainLevelBProbe<int>
{
}

internal sealed class NonGenericIntermediateRootProbe : NonGenericIntermediateProbe
{
    public override AdapterSelfDescription SelfDescription => throw new System.NotSupportedException();

    public override bool Supports(string normalizedIsin) => false;

    public override System.Threading.Tasks.Task<NormalizedAdapterSnapshot> RetrieveAndNormalizeAsync(
        string normalizedIsin,
        IIssuerEgressGateway gateway,
        System.Threading.CancellationToken cancellationToken = default)
        => throw new System.NotSupportedException();

    private static void Payload()
    {
        _ = new System.Xml.XmlUrlResolver().GetEntity(
            new System.Uri("urn:scan-probe"), null, typeof(System.IO.Stream));
    }
}
