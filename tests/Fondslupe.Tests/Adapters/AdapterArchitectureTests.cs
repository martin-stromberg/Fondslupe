namespace Fondslupe.Tests.Adapters;

/// <summary>
/// Static architecture proof (AK 6.7): no adapter source file may build direct network clients,
/// sockets, web requests, DNS lookups or native download process calls beside the single egress
/// gateway, nor use reflection/dynamic loading or instantiate a second gateway. The scan covers
/// every adapter source file recursively and is verified non-vacuously against smuggle samples.
/// The scan is source-based, deterministic and network-independent.
/// </summary>
public sealed class AdapterArchitectureTests
{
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

    private static string AdapterDirectory()
        => Path.Combine(FindRepositoryRoot(), "src", "Fondslupe.Web", "Adapters");

    [Fact]
    public void AdapterSources_BesidesTheSingleGateway_ContainNoNetworkOrProcessEgress()
    {
        var root = FindRepositoryRoot();
        var files = AdapterEgressScan.EnumerateAdapterSources(AdapterDirectory());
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
            foreach (var fragment in AdapterEgressScan.FindViolations(content))
            {
                violations.Add($"{Path.GetRelativePath(root, file)}: {fragment}");
            }
        }

        Assert.True(violations.Count == 0,
            "Adapter sources must not build network clients beside the single egress gateway: "
            + string.Join("; ", violations));
    }

    /// <summary>
    /// Parser-boundary regression proof for the final OLE hardening: the HSBC adapter must pass
    /// only the guard-extracted workbook bytes as raw BIFF to ExcelDataReader. The tolerant
    /// compound-document auto-detection must not receive the untrusted outer container again.
    /// This source-shape assertion is deliberately direct: all behavioral corruption tests can
    /// stay green even if a future change accidentally reintroduces the second OLE parse.
    /// </summary>
    [Fact]
    public void HsbcAdapter_PassesOnlyGuardExtractedRawBiffToBinaryReader()
    {
        var content = File.ReadAllText(Path.Combine(AdapterDirectory(), "HsbcHoldingsAdapter.cs"));

        Assert.Contains("ExtractValidatedWorkbookStream(body)", content, StringComparison.Ordinal);
        Assert.Contains("new MemoryStream(workbookBytes", content, StringComparison.Ordinal);
        Assert.Contains("CreateBinaryReader(stream)", content, StringComparison.Ordinal);
        Assert.DoesNotContain("CreateReader(stream)", content, StringComparison.Ordinal);
        Assert.DoesNotContain("new MemoryStream(body", content, StringComparison.Ordinal);
    }

    [Fact]
    public void ExactlyOneNetworkGatewayFilePlusOneNonDisposableProxyFileExists()
    {
        var gateways = AdapterEgressScan.EnumerateAdapterSources(AdapterDirectory())
            .Where(file => file.Contains("EgressGateway", StringComparison.Ordinal))
            .Where(file => !file.EndsWith("Contracts.cs", StringComparison.Ordinal))
            .OrderBy(file => file, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(2, gateways.Length);
        Assert.EndsWith("HttpIssuerEgressGateway.cs", gateways[0], StringComparison.Ordinal);
        Assert.EndsWith("IssuerEgressGatewayProxy.cs", gateways[1], StringComparison.Ordinal);
    }

    /// <summary>
    /// Non-vacuous regression proof: the scan must detect every realistic direct bypass variant.
    /// Each sample mimics a smuggling attempt an adapter author could write; detection is
    /// mandatory. C# is case-sensitive, so type names must appear in exact casing to compile —
    /// whitespace obfuscation and fully qualified forms are the realistic evasion angles.
    /// </summary>
    [Theory]
    [InlineData("using System.Net.Http; var c = new HttpClient();", "namespace/client")]
    [InlineData("var c = new System.Net.Http.HttpClient();", "fully qualified client")]
    [InlineData("var c = new WebClient();", "web client")]
    [InlineData("var c = new System.Net.WebClient();", "fully qualified web client")]
    [InlineData("var s = new TcpClient();", "tcp client")]
    [InlineData("var s = new UdpClient();", "udp client")]
    [InlineData("var s = new Socket(SocketType.Stream, ProtocolType.Tcp);", "raw socket")]
    [InlineData("var w = WebRequest.Create(\"x\");", "web request")]
    [InlineData("var w = HttpWebRequest.Create(\"x\");", "http web request")]
    [InlineData("var ip = Dns.GetHostAddresses(\"x\");", "dns lookup")]
    [InlineData("var ip = System.Net.Dns.GetHostEntry(\"x\");", "fully qualified dns")]
    [InlineData("using System.Net.Sockets;", "sockets namespace import")]
    [InlineData("using System.Net;", "network namespace import")]
    [InlineData("var ws = new ClientWebSocket();", "web socket")]
    [InlineData("Process.Start(\"curl\", url);", "curl process")]
    [InlineData("Process . Start ( \"wget\", url );", "whitespace-obfuscated process start")]
    [InlineData("var t = Type.GetType(\"System.Net.Web\" + \"Client\");", "dynamic type resolution")]
    [InlineData("var a = Assembly.Load(\"System.Net.Http\");", "dynamic assembly load")]
    [InlineData("using System.Reflection;", "reflection namespace import")]
    [InlineData("var x = Activator.CreateInstance(t);", "dynamic activation")]
    [InlineData("var g = new HttpIssuerEgressGateway();", "second gateway instance")]
    [InlineData("using System.Net.Http;\npublic sealed class X { }", "multiline namespace import")]
    public void Scan_DetectsRealisticSmuggleVariants(string smuggledSource, string scenario)
    {
        var violations = AdapterEgressScan.FindViolations(smuggledSource);
        Assert.True(violations.Count > 0, $"The scan must detect the smuggle variant '{scenario}'.");
    }

    [Fact]
    public void Scan_AcceptsLegitimateAdapterShape()
    {
        // A legitimate adapter receives the gateway interface and uses only parsing logic.
        const string legitimateSource = """
            using System.Globalization;
            using ExcelDataReader;
            using Fondslupe.Web.Holdings;

            public sealed class ExampleAdapter
            {
                public async Task<object> RetrieveAsync(IIssuerEgressGateway gateway)
                {
                    var response = await gateway.GetAsync(new Uri("urn:fixture:example"), CancellationToken.None);
                    return response.StatusCode;
                }
            }
            """;
        Assert.Empty(AdapterEgressScan.FindViolations(legitimateSource));
    }

    [Fact]
    public void Scan_IsNonVacuousOnRealAdapterSources()
    {
        // The current HSBC adapter is the positive control: it must scan clean while the
        // fragment list itself is extensive enough to matter.
        var adapterFile = Path.Combine(AdapterDirectory(), "HsbcHoldingsAdapter.cs");
        Assert.True(File.Exists(adapterFile));
        Assert.Empty(AdapterEgressScan.FindViolations(File.ReadAllText(adapterFile)));
        Assert.True(AdapterEgressScan.ForbiddenFragments.Length >= 20, "The fragment list must cover the full realistic surface.");
    }
}
