using System.Diagnostics;
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Fondslupe.Tests.Security;

/// <summary>
/// AK 3.1 regression probes: a machine-token-shaped string must never leave the dependency-injected
/// <see cref="ILogger"/> pipeline, regardless of whether it enters through the URL path, scopes,
/// exception text or structured state. The recording provider is deliberately scope-sensitive: the old
/// null-scope provider made the tests structurally blind to the HostingLogScope.RequestPath side channel
/// reproduced in final-verification-schritt-3.md.
/// </summary>
[Collection("UpdateApiHost")]
public sealed class FrameworkLogSecretHygieneTests
{
    [Fact]
    public async Task ForcedTraceLoggingWithScopes_RequestPathToken_IsMaskedInEveryLogEntry()
    {
        // Worst-case operator configuration: exact path-logging framework categories, provider-specific
        // broad/catch-all rules and wildcard rules are forced to Trace. Sanitization is positional and
        // must hold independently of every one of these rule-selection mechanisms.
        var hostileLoggingConfiguration = new Dictionary<string, string?>
        {
            ["Logging:Console:IncludeScopes"] = "true",
            ["Logging:LogLevel:Microsoft.AspNetCore.Routing"] = "Trace",
            ["Logging:LogLevel:Microsoft.AspNetCore.Routing.Matching.DfaMatcher"] = "Trace",
            ["Logging:LogLevel:Microsoft.AspNetCore.Hosting.Diagnostics"] = "Trace",
            ["Logging:LogLevel:Microsoft.AspNetCore.StaticFiles"] = "Trace",
            ["Logging:LogLevel:Microsoft.AspNetCore.StaticAssets"] = "Trace",
            ["Logging:LogLevel:Microsoft.AspNetCore.Hosting.StaticWebAssets"] = "Trace",
            ["Logging:LogLevel:Microsoft.AspNetCore.Server.Kestrel"] = "Trace",
            ["Logging:LogLevel:Microsoft.AspNetCore.Server.IIS"] = "Trace",
            ["Logging:Console:LogLevel:Microsoft.AspNetCore.Routing"] = "Trace",
            ["Logging:Console:LogLevel:Microsoft.AspNetCore.Routing.Matching.DfaMatcher"] = "Trace",
            ["Logging:Recording:LogLevel:Microsoft.AspNetCore"] = "Trace",
            ["Logging:Console:LogLevel:Microsoft.AspNetCore"] = "Trace",
            ["Logging:Recording:LogLevel:Default"] = "Trace",
            ["Logging:Console:LogLevel:Default"] = "Trace",
            ["Logging:LogLevel:Microsoft.AspNetCore.R*uting.Matching.DfaMatcher"] = "Trace",
            ["Logging:Recording:LogLevel:Microsoft.AspNetCore.R*uting.Matching.DfaMatcher"] = "Trace",
            ["Logging:LogLevel:Microsoft.AspNetCore.Routing*"] = "Trace",
            ["Logging:LogLevel:Microsoft.AspNetCore.Hosting.D*agnostics"] = "Trace",
            ["Logging:LogLevel:Microsoft.AspNetCore*"] = "Trace",
        };
        using var host = UpdateApiTestHost.Create(additionalConfiguration: hostileLoggingConfiguration);
        using var http = host.Factory.CreateClient();

        var plainToken = Token("PlainPath001");
        var encodedLfToken = Token("EncodedLineFeed002");
        var encodedSlashToken = Token("EncodedSlash003");
        var escapeToken = Token("EscapeBytes004");

        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync("/mcp/" + plainToken)).StatusCode);
        await http.GetAsync("/mcp/" + encodedLfToken + "%0a%0A");
        await http.GetAsync("/mcp/" + encodedSlashToken + "%2f%2F");
        await http.GetAsync("/mcp/" + escapeToken + "%1b%5b");

        // Non-vacuum controls: verbose entries still flow, harmless text is not damaged, framework
        // diagnostics in formerly clamped categories are available again, and scopes really reach the
        // scope-sensitive recording provider. The absence assertions below are therefore not vacuous.
        var loggerFactory = host.Factory.Services.GetRequiredService<ILoggerFactory>();
        var probeMarker = "trace-pipeline-probe-" + Guid.NewGuid().ToString("N");
        loggerFactory.CreateLogger("Fondslupe.Tests.TraceProbe").LogDebug("{ProbeMarker}", probeMarker);
        var frameworkDiagnosticMarker = "framework-diagnostic-probe-" + Guid.NewGuid().ToString("N");
        loggerFactory.CreateLogger("Microsoft.AspNetCore.Routing.Matching.DfaMatcher").LogDebug("{ProbeMarker}", frameworkDiagnosticMarker);

        var logs = host.Logs.Snapshot();
        Assert.NotEmpty(logs);
        Assert.Contains(logs, entry => entry.Contains(probeMarker, StringComparison.Ordinal));
        Assert.Contains(logs, entry => entry.Contains(frameworkDiagnosticMarker, StringComparison.Ordinal));

        foreach (var token in new[] { plainToken, encodedLfToken, encodedSlashToken, escapeToken })
        {
            Assert.Equal(43, token.Length - "flup_".Length);
            var leaking = logs.Where(entry => entry.Contains(token, StringComparison.Ordinal)).ToArray();
            Assert.True(leaking.Length == 0, "Token leaked into log entries: " + string.Join(" ## ", leaking.Select(entry => entry.Length > 220 ? entry[..220] : entry)));
        }

        Assert.Contains(logs, entry => entry.Contains("RequestPath:/mcp/flup_***", StringComparison.Ordinal));
        Assert.Contains(logs, entry => entry.Contains("SpanId:", StringComparison.Ordinal));
    }

    /// <summary>
    /// Binding sharpness proof for both old reproduction mechanisms. With the positional sanitizer there is
    /// intentionally no category clamp anymore: harmless Debug diagnostics remain available even when the
    /// hostile provider and wildcard rules select them. This regains framework diagnosability without letting
    /// a token-shaped payload through.
    /// </summary>
    [Fact]
    public void HostileProviderAndWildcardRules_BindThroughStockRuleSelection_WithoutBreakingSanitization()
    {
        var hostileLoggingConfiguration = new Dictionary<string, string?>
        {
            ["Logging:LogLevel:Default"] = "Warning",
            ["Logging:LogLevel:Microsoft.AspNetCore"] = "Warning",
            ["Logging:Recording:LogLevel:Microsoft.AspNetCore"] = "Trace",
            ["Logging:LogLevel:Microsoft.AspNetCore.R*uting.Matching.DfaMatcher"] = "Trace",
            ["Logging:LogLevel:Fondslupe.T*sts.WildcardProbe"] = "Trace",
        };
        using var host = UpdateApiTestHost.Create(additionalConfiguration: hostileLoggingConfiguration);
        var loggerFactory = host.Factory.Services.GetRequiredService<ILoggerFactory>();

        var providerRuleMarker = "provider-broad-rule-probe-" + Guid.NewGuid().ToString("N");
        var wildcardLivenessMarker = "wildcard-rule-probe-" + Guid.NewGuid().ToString("N");
        var pinnedDefaultMarker = "pinned-default-probe-" + Guid.NewGuid().ToString("N");
        var frameworkDiagnosticMarker = "framework-diagnostic-probe-" + Guid.NewGuid().ToString("N");
        var token = Token("RuleBinding005");

        loggerFactory.CreateLogger("Microsoft.AspNetCore.NonClampedProbe").LogDebug("{ProbeMarker}", providerRuleMarker);
        loggerFactory.CreateLogger("Fondslupe.Tests.WildcardProbe").LogDebug("{ProbeMarker}", wildcardLivenessMarker);
        loggerFactory.CreateLogger("Fondslupe.Tests.NonWildcardProbe").LogDebug("{ProbeMarker}", pinnedDefaultMarker);
        loggerFactory.CreateLogger("Microsoft.AspNetCore.Routing.Matching.DfaMatcher").LogDebug("{ProbeMarker}", frameworkDiagnosticMarker);
        loggerFactory.CreateLogger("Microsoft.AspNetCore.Routing.Matching.DfaMatcher").LogDebug("token probe {Token}", token);

        var logs = host.Logs.Snapshot();
        Assert.Contains(logs, entry => entry.Contains(providerRuleMarker, StringComparison.Ordinal));
        Assert.Contains(logs, entry => entry.Contains(wildcardLivenessMarker, StringComparison.Ordinal));
        Assert.DoesNotContain(logs, entry => entry.Contains(pinnedDefaultMarker, StringComparison.Ordinal));
        Assert.Contains(logs, entry => entry.Contains(frameworkDiagnosticMarker, StringComparison.Ordinal));
        Assert.DoesNotContain(logs, entry => entry.Contains(token, StringComparison.Ordinal));
        Assert.Contains(logs, entry => entry.Contains("token probe flup_***", StringComparison.Ordinal));
    }

    [Fact]
    public void Matrix_MessageStateScopesAndExceptions_AreMasked_AndNonTokenShapesSurvive()
    {
        using var host = UpdateApiTestHost.Create();
        var loggerFactory = host.Factory.Services.GetRequiredService<ILoggerFactory>();
        var logger = loggerFactory.CreateLogger("Fondslupe.Tests.UnclampedInformationProbe");

        var messageToken = Token("Message006");
        var firstToken = Token("First007");
        var secondToken = Token("Second008");
        var exceptionToken = Token("Exception009");
        var stringScopeToken = Token("StringScope010");
        var structuredScopeToken = Token("Structured011");
        var harmlessMarker = "harmless-matrix-probe-" + Guid.NewGuid().ToString("N");
        var tooShort = "flup_" + new string('A', 42);
        var wrongAlphabet = "flup_" + new string('A', 42) + "!";
        var noPrefix = "xfup_" + new string('A', 43);

        logger.LogInformation("harmless {Marker}; token {Token}; too short {TooShort}; wrong alphabet {WrongAlphabet}; no prefix {NoPrefix}", harmlessMarker, messageToken, tooShort, wrongAlphabet, noPrefix);
        logger.LogInformation("two tokens {First} and {Second}", firstToken, secondToken);
        try
        {
            throw new InvalidOperationException("outer exception contains " + exceptionToken, new ApplicationException("inner " + exceptionToken));
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "exception probe");
        }

        using (logger.BeginScope("custom string scope " + stringScopeToken))
        using (logger.BeginScope(new[] { new KeyValuePair<string, object?>("Secret", structuredScopeToken) }))
        {
            logger.LogInformation("scope probe");
        }

        var logs = host.Logs.Snapshot();
        var matrixEntries = logs.Where(entry => entry.Contains("harmless", StringComparison.Ordinal)
            || entry.Contains("two tokens", StringComparison.Ordinal)
            || entry.Contains("exception probe", StringComparison.Ordinal)
            || entry.Contains("scope probe", StringComparison.Ordinal)).ToArray();
        Assert.NotEmpty(matrixEntries);
        Assert.Contains(matrixEntries, entry => entry.Contains(harmlessMarker, StringComparison.Ordinal));
        Assert.Contains(matrixEntries, entry => entry.Contains(tooShort, StringComparison.Ordinal));
        Assert.Contains(matrixEntries, entry => entry.Contains(wrongAlphabet, StringComparison.Ordinal));
        Assert.Contains(matrixEntries, entry => entry.Contains(noPrefix, StringComparison.Ordinal));
        Assert.Contains(matrixEntries, entry => entry.Contains("two tokens flup_*** and flup_***", StringComparison.Ordinal));

        foreach (var token in new[] { messageToken, firstToken, secondToken, exceptionToken, stringScopeToken, structuredScopeToken })
        {
            Assert.DoesNotContain(logs, entry => entry.Contains(token, StringComparison.Ordinal));
        }

        Assert.Contains(logs, entry => entry.Contains("custom string scope flup_***", StringComparison.Ordinal));
        Assert.Contains(logs, entry => entry.Contains("Secret=flup_***", StringComparison.Ordinal));
    }


    [Fact]
    public void UppercasePrefixVariant_IsConservativelyMasked()
    {
        using var host = UpdateApiTestHost.Create();
        var logger = host.Factory.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Fondslupe.Tests.UppercaseTokenProbe");
        var uppercasePrefixVariant = "FLUP_" + new string('A', 43);

        logger.LogInformation("uppercase token-shaped prefix {Token}", uppercasePrefixVariant);

        var logs = host.Logs.Snapshot();
        Assert.DoesNotContain(logs, entry => entry.Contains(uppercasePrefixVariant, StringComparison.Ordinal));
        Assert.Contains(logs, entry => entry.Contains("uppercase token-shaped prefix flup_***", StringComparison.Ordinal));
    }

    [Fact]
    public void ActivityTagsAndBaggage_AreSanitized_WhenActivityTrackingIncludesThem()
    {
        using var host = UpdateApiTestHost.Create(configureAdditionalServices: services =>
            services.Configure<LoggerFactoryOptions>(options =>
                options.ActivityTrackingOptions = ActivityTrackingOptions.SpanId
                    | ActivityTrackingOptions.TraceId
                    | ActivityTrackingOptions.ParentId
                    | ActivityTrackingOptions.Tags
                    | ActivityTrackingOptions.Baggage));
        var logger = host.Factory.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Fondslupe.Tests.ActivityProbe");
        var tagToken = Token("ActivityTag014");
        var baggageToken = Token("ActivityBag015");

        using var activity = new Activity("sanitization-probe");
        activity.AddTag("request.url", tagToken);
        activity.AddBaggage("machine-token", baggageToken);
        activity.Start();
        logger.LogInformation("activity tracking probe");
        activity.Stop();

        var logs = host.Logs.Snapshot();
        Assert.Contains(logs, entry => entry.Contains("activity tracking probe", StringComparison.Ordinal));
        Assert.Contains(logs, entry => entry.Contains("request.url=flup_***", StringComparison.Ordinal));
        Assert.Contains(logs, entry => entry.Contains("machine-token=flup_***", StringComparison.Ordinal) || entry.Contains("machine-token:flup_***", StringComparison.Ordinal));
        Assert.DoesNotContain(logs, entry => entry.Contains(tagToken, StringComparison.Ordinal));
        Assert.DoesNotContain(logs, entry => entry.Contains(baggageToken, StringComparison.Ordinal));
    }

    [Fact]
    public void DependencyInjection_ExposesOnlyTheSanitizingFactory()
    {
        using var host = UpdateApiTestHost.Create();
        var services = host.Factory.Services;

        var single = services.GetRequiredService<ILoggerFactory>();
        var all = services.GetServices<ILoggerFactory>().ToArray();
        var typedLogger = services.GetRequiredService<ILogger<FrameworkLogSecretHygieneTests>>();

        Assert.Single(all);
        Assert.Same(single, all[0]);
        Assert.Null(services.GetService<LoggerFactory>());
        Assert.Equal("SanitizingLoggerFactory", single.GetType().Name);

        var token = Token("TypedLogger012");
        typedLogger.LogInformation("typed logger token {Token}", token);
        Assert.DoesNotContain(host.Logs.Snapshot(), entry => entry.Contains(token, StringComparison.Ordinal));
        Assert.Contains(host.Logs.Snapshot(), entry => entry.Contains("typed logger token flup_***", StringComparison.Ordinal));
    }

    [Fact]
    public void RecordingProviderCounterproof_UnsanitizedStockFactory_CanExposeToken()
    {
        // Non-vacuum counterproof: the capture pipeline itself is able to observe an unsanitized token.
        // This intentionally isolated stock factory is outside the application container; application DI
        // never exposes such a factory, as proven by DependencyInjection_ExposesOnlyTheSanitizingFactory.
        var token = Token("Counterproof013");
        using var host = UpdateApiTestHost.Create();
        host.Logs.CreateLogger("Counterproof").LogInformation("raw {Token}", token);

        Assert.Contains(host.Logs.Snapshot(), entry => entry.Contains(token, StringComparison.Ordinal));
    }

    private static string Token(string marker)
    {
        const int entropyLength = 43;
        var encoded = marker.Length >= entropyLength ? marker[..entropyLength] : marker.PadRight(entropyLength, 'A');
        return "flup_" + encoded;
    }
}
