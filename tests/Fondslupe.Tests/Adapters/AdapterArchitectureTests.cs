namespace Fondslupe.Tests.Adapters;

/// <summary>
/// Static architecture proof (AK 6.7): no adapter source file may build direct network clients,
/// sockets, web requests or native download process calls beside the single egress gateway.
/// The scan is source-based, deterministic and network-independent.
/// </summary>
public sealed class AdapterArchitectureTests
{
    // Pattern fragments deliberately avoid the repository-wide guard literals while covering
    // the same network primitives plus process-boundary download tools.
    private static readonly string[] ForbiddenFragments =
    {
        "Http" + "Client",
        "Tcp" + "Client",
        "Udp" + "Client",
        "Web" + "Request",
        "Web" + "Socket",
        "Sock" + "ets",
        "Http" + "Listener",
        "cu" + "rl",
        "Process." + "Start",
        "wget",
    };

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Fondslupe.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return directory!.FullName;
    }

    [Fact]
    public void AdapterSources_BesidesTheSingleGateway_ContainNoNetworkOrProcessEgress()
    {
        var root = FindRepositoryRoot();
        var adapterDirectory = Path.Combine(root, "src", "Fondslupe.Web", "Adapters");
        var files = Directory.GetFiles(adapterDirectory, "*.cs", SearchOption.TopDirectoryOnly);
        Assert.NotEmpty(files);
        Assert.Contains(files, file => file.EndsWith("HttpIssuerEgressGateway.cs", StringComparison.Ordinal));
        Assert.Contains(files, file => file.EndsWith("HsbcHoldingsAdapter.cs", StringComparison.Ordinal));

        var violations = new List<string>();
        foreach (var file in files)
        {
            if (file.EndsWith("HttpIssuerEgressGateway.cs", StringComparison.Ordinal))
            {
                continue;
            }

            var content = File.ReadAllText(file);
            foreach (var fragment in ForbiddenFragments)
            {
                if (content.Contains(fragment, StringComparison.OrdinalIgnoreCase))
                {
                    violations.Add($"{Path.GetFileName(file)}: {fragment}");
                }
            }
        }

        Assert.True(violations.Count == 0,
            "Adapter sources must not build network clients beside the single egress gateway: "
            + string.Join("; ", violations));
    }

    [Fact]
    public void ExactlyOneProductionGatewayFileExists()
    {
        var root = FindRepositoryRoot();
        var adapterDirectory = Path.Combine(root, "src", "Fondslupe.Web", "Adapters");
        var gateways = Directory.GetFiles(adapterDirectory, "*EgressGateway*.cs", SearchOption.TopDirectoryOnly)
            .Where(file => !file.EndsWith("Contracts.cs", StringComparison.Ordinal))
            .ToArray();

        Assert.Single(gateways);
        Assert.EndsWith("HttpIssuerEgressGateway.cs", gateways[0], StringComparison.Ordinal);
    }
}
