using Fondslupe.Tests.Holdings;
using Fondslupe.Web.Adapters;

namespace Fondslupe.Tests.Adapters;

/// <summary>Verification of issuer recognition and adapter selection without guessing (AK 6.1).</summary>
public sealed class IssuerAdapterResolverTests
{
    private static HsbcHoldingsAdapter CreateHsbcAdapter()
        => new(new ControlledTimeProvider(new DateTimeOffset(2026, 12, 12, 8, 0, 0, TimeSpan.Zero)));

    [Fact]
    public void Resolve_ReturnsTheSingleSupportingAdapter()
    {
        var hsbc = CreateHsbcAdapter();
        var resolver = new IssuerAdapterResolver(new IIssuerHoldingsAdapter[] { hsbc });

        var resolved = resolver.Resolve(HsbcHoldingsAdapter.VerificationIsin);

        Assert.Same(hsbc, resolved);
    }

    [Fact]
    public void Resolve_UnknownIsin_ReturnsNullInsteadOfGuessing()
    {
        var resolver = new IssuerAdapterResolver(new IIssuerHoldingsAdapter[] { CreateHsbcAdapter() });

        Assert.Null(resolver.Resolve("US0378331005"));
    }

    [Fact]
    public void Resolve_AmbiguousConfiguration_FailsClosed()
    {
        var resolver = new IssuerAdapterResolver(new IIssuerHoldingsAdapter[] { CreateHsbcAdapter(), CreateHsbcAdapter() });

        Assert.Throws<InvalidOperationException>(() => resolver.Resolve(HsbcHoldingsAdapter.VerificationIsin));
    }

    [Fact]
    public void DescribeAdapters_ExposesSelfDescriptions()
    {
        var resolver = new IssuerAdapterResolver(new IIssuerHoldingsAdapter[] { CreateHsbcAdapter() });

        var descriptions = resolver.DescribeAdapters();

        var hsbc = Assert.Single(descriptions);
        Assert.Equal("hsbc", hsbc.IssuerKey);
        Assert.False(string.IsNullOrWhiteSpace(hsbc.AdapterVersion));
    }
}
