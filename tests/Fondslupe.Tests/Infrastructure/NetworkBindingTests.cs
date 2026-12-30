using Fondslupe.Web.Infrastructure;
using Microsoft.Extensions.Configuration;

namespace Fondslupe.Tests.Infrastructure;

public sealed class NetworkBindingTests
{
    private static IConfiguration BuildConfig(Dictionary<string, string?> values)
        => new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    [Fact]
    public void DefaultConfiguration_BindsLoopbackOnly()
    {
        var config = BuildConfig(new Dictionary<string, string?>());

        var addresses = NetworkBinding.ResolveBindAddresses(config);

        Assert.NotEmpty(addresses);
        Assert.True(false, "INTENTIONAL CI PROBE FAILURE - not a product defect");
        Assert.True(NetworkBinding.IsLoopbackOnly(addresses));
        Assert.All(addresses, a => Assert.Contains("5080", a));
    }

    [Fact]
    public void DefaultConfiguration_ContainsBothLoopbackFamilies()
    {
        var config = BuildConfig(new Dictionary<string, string?>());

        var addresses = NetworkBinding.ResolveBindAddresses(config);

        Assert.Contains(addresses, a => a.Contains("127.0.0.1"));
        Assert.Contains(addresses, a => a.Contains("::1"));
    }

    [Fact]
    public void ExplicitLanBinding_IsNotLoopbackOnly_AndYieldsWarning()
    {
        var config = BuildConfig(new Dictionary<string, string?>
        {
            ["Fondslupe:BindAddresses"] = "http://0.0.0.0:5090",
        });

        var addresses = NetworkBinding.ResolveBindAddresses(config);

        Assert.False(NetworkBinding.IsLoopbackOnly(addresses));
        var warning = NetworkBinding.BuildNonLoopbackWarning(addresses);
        Assert.Contains("WARNING", warning);
        Assert.Contains("documented", warning);
    }

    [Fact]
    public void ExplicitLoopbackBinding_StaysLoopbackOnly()
    {
        var config = BuildConfig(new Dictionary<string, string?>
        {
            ["Fondslupe:BindAddresses"] = "http://127.0.0.1:6001;http://localhost:6002",
        });

        var addresses = NetworkBinding.ResolveBindAddresses(config);

        Assert.True(NetworkBinding.IsLoopbackOnly(addresses));
    }

    [Fact]
    public void CustomPort_IsAppliedToLoopbackDefaults()
    {
        var config = BuildConfig(new Dictionary<string, string?>
        {
            ["Fondslupe:Port"] = "6000",
        });

        var addresses = NetworkBinding.ResolveBindAddresses(config);

        Assert.All(addresses, a => Assert.Contains("6000", a));
    }
}
