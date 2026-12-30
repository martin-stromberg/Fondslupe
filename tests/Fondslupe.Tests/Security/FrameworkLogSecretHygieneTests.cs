using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Fondslupe.Tests.Security;

/// <summary>
/// AK 3.1 regression probes: a machine token placed in the URL path must never appear in any framework
/// log entry, even when an operator forces maximally verbose logging down to the exact framework
/// categories that emit raw request paths (acceptance deviation 1, acceptance-schritt-3.3.md).
/// </summary>
[Collection("UpdateApiHost")]
public sealed class FrameworkLogSecretHygieneTests
{
    [Fact]
    public async Task ForcedTraceLogging_RequestPathToken_NeverAppearsInAnyLogEntry()
    {
        // Worst-case operator configuration: not just broad subtrees but the exact path-logging
        // framework categories are forced to Trace. The production hardening must hold even then.
        var hostileLoggingConfiguration = new Dictionary<string, string?>
        {
            ["Logging:LogLevel:Microsoft.AspNetCore.Routing"] = "Trace",
            ["Logging:LogLevel:Microsoft.AspNetCore.Routing.Matching.DfaMatcher"] = "Trace",
            ["Logging:LogLevel:Microsoft.AspNetCore.Hosting.Diagnostics"] = "Trace",
            ["Logging:LogLevel:Microsoft.AspNetCore.StaticFiles"] = "Trace",
            ["Logging:LogLevel:Microsoft.AspNetCore.StaticAssets"] = "Trace",
            ["Logging:LogLevel:Microsoft.AspNetCore.Hosting.StaticWebAssets"] = "Trace",
            ["Logging:LogLevel:Microsoft.AspNetCore.Server.Kestrel"] = "Trace",
            ["Logging:LogLevel:Microsoft.AspNetCore.Server.IIS"] = "Trace",
            // Provider-scoped rules must not bypass the floor either.
            ["Logging:Console:LogLevel:Microsoft.AspNetCore.Routing"] = "Trace",
            ["Logging:Console:LogLevel:Microsoft.AspNetCore.Routing.Matching.DfaMatcher"] = "Trace",
            // Final-verification bypass reproduction 1: a provider-specific BROAD rule beats every
            // global rule in .NET rule selection regardless of category length, because provider
            // preference is evaluated before category length. "Recording" is the alias of the
            // capturing provider; "Console" is the exact production reproduction shape. The
            // environment-variable form Logging__Console__LogLevel__Microsoft.AspNetCore flattens
            // to the identical key, so it is the same worst case after configuration binding.
            ["Logging:Recording:LogLevel:Microsoft.AspNetCore"] = "Trace",
            ["Logging:Console:LogLevel:Microsoft.AspNetCore"] = "Trace",
            // Provider-specific catch-all: category-less rules match every category for that provider.
            ["Logging:Recording:LogLevel:Default"] = "Trace",
            ["Logging:Console:LogLevel:Default"] = "Trace",
            // Final-verification bypass reproduction 2: .NET category patterns support one '*' wildcard
            // with literal prefix/suffix splitting. This exact pattern matches the DfaMatcher category
            // while never StartsWith-matching the clamped prefix.
            ["Logging:LogLevel:Microsoft.AspNetCore.R*uting.Matching.DfaMatcher"] = "Trace",
            // Provider-specific wildcard combination and further wildcard shapes the .NET matching
            // semantics make possible: trailing wildcard over a clamped subtree, wildcard in the middle
            // of another clamped prefix, wildcard crossing the whole Microsoft.AspNetCore namespace.
            ["Logging:Recording:LogLevel:Microsoft.AspNetCore.R*uting.Matching.DfaMatcher"] = "Trace",
            ["Logging:LogLevel:Microsoft.AspNetCore.Routing*"] = "Trace",
            ["Logging:LogLevel:Microsoft.AspNetCore.Hosting.D*agnostics"] = "Trace",
            ["Logging:LogLevel:Microsoft.AspNetCore*"] = "Trace",
        };
        using var host = UpdateApiTestHost.Create(additionalConfiguration: hostileLoggingConfiguration);
        using var http = host.Factory.CreateClient();

        // Distinct token-shaped probes so each variant is individually traceable in the assertion.
        var plainToken = "flup_PathProbePlainTokenAAAAAAAAAAAAAAAAAAAAA01";
        var encodedNullToken = "flup_PathProbeNullByteAAAAAAAAAAAAAAAAAAAAA02";
        var encodedLfToken = "flup_PathProbeLineFeedAAAAAAAAAAAAAAAAAAAAAA03";
        var encodedSlashToken = "flup_PathProbeSlashAAAAAAAAAAAAAAAAAAAAAAA04";
        var escapeToken = "flup_PathProbeEscapeBytesAAAAAAAAAAAAAAAAAAA05";

        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync("/mcp/" + plainToken)).StatusCode);
        // The %00 probe of the acceptance review is not reproducible through TestServer: the test host
        // itself rejects decoded null characters before any middleware or routing stage runs. Production
        // Kestrel forwards such targets further into the pipeline, which is exactly why the clamp is
        // applied at the framework-category level rather than at any single transport boundary.
        _ = encodedNullToken;
        await http.GetAsync("/mcp/" + encodedLfToken + "%0a%0A");
        await http.GetAsync("/mcp/" + encodedSlashToken + "%2f%2F");
        await http.GetAsync("/mcp/" + escapeToken + "%1b%5b");

        // Non-vacuum control: a Debug entry in an unrelated application category must still flow
        // through the recording pipeline, proving that forced verbose logging is genuinely active
        // and the absence assertions below are not vacuously satisfied by a broken or muted pipeline.
        var loggerFactory = host.Factory.Services.GetRequiredService<Microsoft.Extensions.Logging.ILoggerFactory>();
        var probeMarker = "trace-pipeline-probe-" + Guid.NewGuid().ToString("N");
        loggerFactory.CreateLogger("Fondslupe.Tests.TraceProbe").LogDebug("{ProbeMarker}", probeMarker);

        // Clamped-category control: the exact DfaMatcher category must be filtered even when invoked
        // directly at Debug level, because its diagnostic messages embed raw request paths.
        var clampedMarker = "clamped-category-probe-" + Guid.NewGuid().ToString("N");
        loggerFactory.CreateLogger("Microsoft.AspNetCore.Routing.Matching.DfaMatcher").LogDebug("{ProbeMarker}", clampedMarker);

        var logs = host.Logs.Snapshot();
        Assert.NotEmpty(logs);
        Assert.Contains(logs, entry => entry.Contains(probeMarker, StringComparison.Ordinal));
        Assert.DoesNotContain(logs, entry => entry.Contains(clampedMarker, StringComparison.Ordinal));

        foreach (var token in new[] { plainToken, encodedNullToken, encodedLfToken, encodedSlashToken, escapeToken })
        {
            var leaking = logs.Where(entry => entry.Contains(token, StringComparison.Ordinal)).ToArray();
            Assert.True(leaking.Length == 0, "Token leaked into log entries: " + string.Join(" ## ", leaking.Select(entry => entry.Length > 220 ? entry[..220] : entry)));
        }
    }

    /// <summary>
    /// Binding sharpness proof for both reproduction mechanisms. Absence assertions alone cannot show
    /// that the hostile rules genuinely engaged the real .NET rule-selection pipeline in the test host
    /// (an inert hostile configuration would make the main test vacuous for exactly the reproduced
    /// bypasses). Here the global default is pinned to Warning, so every positive sighting of a Debug
    /// entry must be attributed to the specific hostile mechanism under test.
    /// </summary>
    [Fact]
    public void HostileProviderAndWildcardRules_BindThroughStockRuleSelection_ButClampStillHolds()
    {
        var hostileLoggingConfiguration = new Dictionary<string, string?>
        {
            // Pin the global default DOWN so positive Debug sightings can only come from the hostile rules.
            ["Logging:LogLevel:Default"] = "Warning",
            ["Logging:LogLevel:Microsoft.AspNetCore"] = "Warning",
            // Bypass reproduction 1: provider-specific broad rule on the aliased recording provider.
            ["Logging:Recording:LogLevel:Microsoft.AspNetCore"] = "Trace",
            // Bypass reproduction 2: wildcard rule matching the exact clamped DfaMatcher category.
            ["Logging:LogLevel:Microsoft.AspNetCore.R*uting.Matching.DfaMatcher"] = "Trace",
            // Wildcard liveness control on a NON-clamped category: proves wildcard rules genuinely
            // bind and match through the stock selection in this very host.
            ["Logging:LogLevel:Fondslupe.T*sts.WildcardProbe"] = "Trace",
        };
        using var host = UpdateApiTestHost.Create(additionalConfiguration: hostileLoggingConfiguration);
        var loggerFactory = host.Factory.Services.GetRequiredService<Microsoft.Extensions.Logging.ILoggerFactory>();

        var providerRuleMarker = "provider-broad-rule-probe-" + Guid.NewGuid().ToString("N");
        var wildcardLivenessMarker = "wildcard-rule-probe-" + Guid.NewGuid().ToString("N");
        var pinnedDefaultMarker = "pinned-default-probe-" + Guid.NewGuid().ToString("N");
        var clampedMarker = "clamped-category-probe-" + Guid.NewGuid().ToString("N");
        var clampedHostingMarker = "clamped-hosting-probe-" + Guid.NewGuid().ToString("N");
        var warningPassthroughMarker = "warning-passthrough-probe-" + Guid.NewGuid().ToString("N");

        // Positive control for reproduction 1: the provider-specific broad rule must genuinely match
        // a non-clamped Microsoft.AspNetCore category even though the global default is Warning.
        loggerFactory.CreateLogger("Microsoft.AspNetCore.NonClampedProbe").LogDebug("{ProbeMarker}", providerRuleMarker);
        // Positive control for reproduction 2: a wildcard rule must genuinely match a non-clamped category.
        loggerFactory.CreateLogger("Fondslupe.Tests.WildcardProbe").LogDebug("{ProbeMarker}", wildcardLivenessMarker);
        // Negative control: outside every hostile rule the pinned global Warning default must hold,
        // attributing the two positive sightings above to the exact hostile mechanisms.
        loggerFactory.CreateLogger("Fondslupe.Tests.NonWildcardProbe").LogDebug("{ProbeMarker}", pinnedDefaultMarker);
        // The clamp must defeat the provider-specific broad rule AND the exact-match wildcard rule.
        loggerFactory.CreateLogger("Microsoft.AspNetCore.Routing.Matching.DfaMatcher").LogDebug("{ProbeMarker}", clampedMarker);
        loggerFactory.CreateLogger("Microsoft.AspNetCore.Hosting.Diagnostics").LogDebug("{ProbeMarker}", clampedHostingMarker);
        // The floor is not a ceiling: Warning entries in clamped categories must still flow.
        loggerFactory.CreateLogger("Microsoft.AspNetCore.Routing.Matching.DfaMatcher").LogWarning("{ProbeMarker}", warningPassthroughMarker);

        var logs = host.Logs.Snapshot();
        Assert.NotEmpty(logs);
        Assert.Contains(logs, entry => entry.Contains(providerRuleMarker, StringComparison.Ordinal));
        Assert.Contains(logs, entry => entry.Contains(wildcardLivenessMarker, StringComparison.Ordinal));
        Assert.DoesNotContain(logs, entry => entry.Contains(pinnedDefaultMarker, StringComparison.Ordinal));
        Assert.DoesNotContain(logs, entry => entry.Contains(clampedMarker, StringComparison.Ordinal));
        Assert.DoesNotContain(logs, entry => entry.Contains(clampedHostingMarker, StringComparison.Ordinal));
        Assert.Contains(logs, entry => entry.Contains(warningPassthroughMarker, StringComparison.Ordinal));
    }
}
