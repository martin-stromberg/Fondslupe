namespace Fondslupe.Tests.Adapters;

/// <summary>
/// Shared detection logic of the adapter architecture proof (AK 6.7). Scans adapter source
/// text for every realistic direct network/process egress and for the dynamic-loading
/// primitives that could bypass a static scan. Both the raw source and a whitespace-stripped
/// normal form are scanned, so whitespace-obfuscated forms like `Process . Start` (valid C#)
/// are detected as well. The fragments are string-concatenated so this file itself does not
/// trip the repository-wide network guard.
/// </summary>
internal static class AdapterEgressScan
{
    /// <summary>
    /// Forbidden fragments, case-insensitively matched in raw and whitespace-stripped source.
    /// Covers the complete realistic surface of .NET network APIs, process-boundary download
    /// tools, dynamic code loading (the realistic bypass of a text scan) and instantiation of
    /// a second egress gateway beside the single sanctioned one.
    /// </summary>
    public static readonly string[] ForbiddenFragments =
    {
        // Direct network clients and primitives of the .NET base class library.
        "Http" + "Client",
        "Web" + "Client",
        "Tcp" + "Client",
        "Udp" + "Client",
        "Sock" + "et",
        "Network" + "Stream",
        "Web" + "Request",
        "Web" + "Socket",
        "Http" + "Listener",
        "Smtp" + "Client",
        "IHttp" + "ClientFactory",

        // The network namespace itself, both as using directive and fully qualified usage:
        // adapter code has no legitimate reason to touch it — the gateway interface suffices.
        "System." + "Net",

        // DNS primitives (reachable even without the namespace import through full qualification).
        "Dns." + "GetHost",
        "Dns." + "Resolve",

        // Process-boundary download tools and shell egress.
        "Process." + "Start",
        "cu" + "rl",
        "wg" + "et",

        // Dynamic loading and reflection: the realistic bypass of a static source scan.
        // Reflection has no legitimate place inside an issuer adapter.
        "System." + "Reflection",
        "Assembly." + "Load",
        "Reflection." + "Emit",
        "Assembly" + "Builder",
        "System.Runtime." + "Loader",
        "Activator." + "CreateInstance",
        "Type." + "GetType",
        "Dynamic" + "Method",

        // Bypass through a second, unsanctioned gateway instance beside the injected one.
        "new Http" + "IssuerEgressGateway",
    };

    /// <summary>Finds every forbidden fragment in one source text, raw or whitespace-obfuscated.</summary>
    public static IReadOnlyList<string> FindViolations(string sourceContent)
    {
        var violations = new SortedSet<string>(StringComparer.Ordinal);
        var whitespaceStripped = StripWhitespace(sourceContent);
        foreach (var fragment in ForbiddenFragments)
        {
            var normalizedFragment = StripWhitespace(fragment);
            if (sourceContent.Contains(fragment, StringComparison.OrdinalIgnoreCase)
                || whitespaceStripped.Contains(normalizedFragment, StringComparison.OrdinalIgnoreCase))
            {
                violations.Add(fragment);
            }
        }

        return violations.ToArray();
    }

    /// <summary>
    /// Enumerates every adapter source file recursively — adapters may live in nested
    /// subdirectories and must all be scanned, not just the top level.
    /// </summary>
    public static IReadOnlyList<string> EnumerateAdapterSources(string adapterDirectory)
        => Directory.GetFiles(adapterDirectory, "*.cs", SearchOption.AllDirectories);

    private static string StripWhitespace(string content)
    {
        var buffer = new char[content.Length];
        var length = 0;
        foreach (var character in content)
        {
            if (!char.IsWhiteSpace(character))
            {
                buffer[length++] = character;
            }
        }

        return new string(buffer, 0, length);
    }
}
