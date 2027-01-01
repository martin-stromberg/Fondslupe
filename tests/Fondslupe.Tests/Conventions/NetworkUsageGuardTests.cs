namespace Fondslupe.Tests.Conventions;

/// <summary>
/// Repository-wide guard: neither the tests nor the production code of this step may
/// perform or invite external network access. The scan is source-based, deterministic
/// and network-independent itself.
/// </summary>
public sealed class NetworkUsageGuardTests
{
    private static readonly string[] ForbiddenPatterns =
    {
        "new HttpClient(",
        "HttpClient(",
        "System.Net.Sockets",
        "new TcpClient",
        "new UdpClient",
        "WebRequest.Create",
        "System.Net.WebSockets",
        "new WebClient",
        "WebClient.",
        "Dns.GetHost",
        "System.Net.Dns",
        "FtpWebRequest",
        "SmtpClient",
        "new Socket(",
        "new HttpListener",
        "NetworkStream",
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

    private static IEnumerable<string> EnumerateCSharpSources(string root, params string[] relativeDirectories)
    {
        foreach (var directory in relativeDirectories)
        {
            var start = Path.Combine(root, directory);
            if (!Directory.Exists(start))
            {
                continue;
            }

            foreach (var file in Directory.EnumerateFiles(start, "*.cs", SearchOption.AllDirectories))
            {
                if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                    || file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
                {
                    continue;
                }

                yield return file;
            }
        }
    }

    [Fact]
    public void NoSourceFile_UsesDirectNetworkClients()
    {
        var root = FindRepositoryRoot();
        var violations = new List<string>();

        foreach (var file in EnumerateCSharpSources(root, "src", "tests"))
        {
            // The guard itself must name the patterns - it is the single allowed test location.
            // HttpIssuerEgressGateway.cs is the single production network location: the one egress
            // gateway through which every issuer adapter retrieval must pass (AK 6.7).
            // AdapterArchitectureTests.cs, AdapterEgressScan.cs and AdapterMetadataScan.cs embed
            // the forbidden fragments as scan-input fixtures or metadata classifiers (smuggle
            // samples proving the adapter scans non-vacuously) — same scanning-mechanism exemption
            // as this guard file itself, never network execution.
            if (file.EndsWith("NetworkUsageGuardTests.cs", StringComparison.Ordinal)
                || file.EndsWith("AdapterArchitectureTests.cs", StringComparison.Ordinal)
                || file.EndsWith("AdapterEgressScan.cs", StringComparison.Ordinal)
                || file.EndsWith("AdapterMetadataScan.cs", StringComparison.Ordinal)
                || file.EndsWith("HttpIssuerEgressGateway.cs", StringComparison.Ordinal))
            {
                continue;
            }

            var content = File.ReadAllText(file);
            foreach (var pattern in ForbiddenPatterns)
            {
                if (content.Contains(pattern, StringComparison.Ordinal))
                {
                    violations.Add($"{Path.GetRelativePath(root, file)}: {pattern}");
                }
            }
        }

        Assert.True(violations.Count == 0,
            "Direct network usage detected (tests and this step's production code must be network-independent): "
            + string.Join("; ", violations));
    }

    [Fact]
    public void TestSources_DoNotReferenceExternalEndpoints()
    {
        var root = FindRepositoryRoot();
        var violations = new List<string>();

        var testFiles = EnumerateCSharpSources(root, "tests").ToArray();
        Assert.True(testFiles.Length > 0, "The endpoint guard must scan real test sources instead of running vacuously.");
        Assert.True(
            testFiles.Any(file => file.EndsWith("NetworkUsageGuardTests.cs", StringComparison.Ordinal)),
            "The endpoint guard scan root must include this test file.");

        foreach (var file in testFiles)
        {
            var content = File.ReadAllText(file);
            if (content.Contains("https://", StringComparison.Ordinal) && !file.EndsWith("NetworkUsageGuardTests.cs", StringComparison.Ordinal))
            {
                violations.Add(Path.GetRelativePath(root, file));
            }
        }

        Assert.True(violations.Count == 0,
            "External endpoints in tests are forbidden (fixture-based, network-independent tests only): "
            + string.Join("; ", violations));
    }
}
