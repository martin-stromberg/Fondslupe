using System.Collections.Concurrent;

namespace Fondslupe.Web.Security;

/// <summary>
/// Enforces a hard floor of <see cref="LogLevel.Warning"/> for framework log categories whose
/// Debug/Trace diagnostic messages can embed raw, attacker-controlled request paths or URLs.
/// Machine tokens can be placed in the URL path before any application middleware can canonicalize
/// them; AK 3.1 forbids their persistence in application logs under any operator loglevel. The floor
/// must be Warning rather than Information because the per-request hosting diagnostics emit their
/// path-bearing starting/finished messages at Information level.
/// <para>
/// Architecture: this is deliberately NOT implemented through <see cref="LoggerFilterOptions"/> rule
/// manipulation. The .NET rule selection (<c>LoggerRuleSelector</c>) is too subtle to reproduce
/// defensively: provider-specific matching rules always beat every global rule regardless of category
/// length, category patterns support one <c>*</c> wildcard with literal prefix/suffix splitting, and
/// the longer/last-rule tie-breaking interacts with both. The final-verification live probes proved
/// that rule surgery against this semantics degenerates into whack-a-mole: a provider-specific broad
/// rule (<c>Logging:Console:LogLevel:Microsoft.AspNetCore=Trace</c>) and a wildcard rule
/// (<c>Microsoft.AspNetCore.R*uting.Matching.DfaMatcher</c>) both bypassed global floor rules.
/// Instead the enforcement wraps the <see cref="ILoggerFactory"/> service itself: every logger for a
/// clamped category passes through a purely subtractive clamp that discards entries below the floor
/// and reports them as disabled — after all rule evaluation, independent of providers, aliases,
/// wildcards, configuration reloads and even code-registered filter rules. The clamp can never
/// re-enable anything, so no configuration can undermine it, while the operator rule system keeps
/// its exact stock semantics for every other category (including provider-specific tuning).
/// </para>
/// </summary>
internal static class FrameworkPathLogFilterEnforcement
{
    /// <summary>
    /// Framework category subtrees whose verbose diagnostic messages can contain raw request paths:
    /// <list type="bullet">
    /// <item><c>Microsoft.AspNetCore.Hosting.Diagnostics</c> — per-request starting/finished messages embed the raw URL and attacker-controlled Content-Type.</item>
    /// <item><c>Microsoft.AspNetCore.Routing</c> — DfaMatcher candidate/match debug output embeds the raw request path and static-asset constraint values.</item>
    /// <item><c>Microsoft.AspNetCore.StaticFiles</c> — static-file middleware logs resolved request paths.</item>
    /// <item><c>Microsoft.AspNetCore.StaticAssets</c> — MapStaticAssets serving infrastructure logs request paths.</item>
    /// <item><c>Microsoft.AspNetCore.Hosting.StaticWebAssets</c> — static-web-asset manifest resolution logs path material.</item>
    /// <item><c>Microsoft.AspNetCore.Server.Kestrel</c> — bad-request diagnostics embed escaped raw request-line bytes; transport trace output can contain header values such as the request target.</item>
    /// <item><c>Microsoft.AspNetCore.Server.IIS</c> — the in-process IIS server mirrors Kestrel-style connection and bad-request diagnostics when the application is hosted behind IIS.</item>
    /// </list>
    /// Matching is intentionally the same plain ordinal-ignore-case prefix semantics the framework
    /// itself uses for category matching — but applied at the factory boundary, where no wildcard or
    /// provider indirection exists: the concrete emitting category string is matched directly.
    /// </summary>
    internal static readonly string[] ClampedCategoryPrefixes =
    [
        "Microsoft.AspNetCore.Hosting.Diagnostics",
        "Microsoft.AspNetCore.Routing",
        "Microsoft.AspNetCore.StaticFiles",
        "Microsoft.AspNetCore.StaticAssets",
        "Microsoft.AspNetCore.Hosting.StaticWebAssets",
        "Microsoft.AspNetCore.Server.Kestrel",
        "Microsoft.AspNetCore.Server.IIS",
    ];

    private const LogLevel Floor = LogLevel.Warning;

    /// <summary>
    /// Installs the clamping factory decorator. The concrete <see cref="LoggerFactory"/> is registered
    /// as itself so the container activates it with exactly the same constructor selection the stock
    /// <c>ILoggerFactory</c> mapping would have used; the appended <see cref="ILoggerFactory"/>
    /// registration wins single-service resolution and wraps it. Operator rules, provider aliases and
    /// configuration reloads keep their exact stock behavior inside the real factory — the clamp only
    /// ever subtracts messages beneath the floor in the clamped subtrees.
    /// </summary>
    /// <param name="services">The service collection whose <see cref="ILoggerFactory"/> registration is decorated.</param>
    public static void ApplyTo(IServiceCollection services)
    {
        services.AddSingleton<LoggerFactory>();
        services.AddSingleton<ILoggerFactory>(serviceProvider =>
            new ClampingLoggerFactory(serviceProvider.GetRequiredService<LoggerFactory>()));
    }

    internal static bool IsClampedCategory(string categoryName)
    {
        foreach (var prefix in ClampedCategoryPrefixes)
        {
            if (categoryName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Decorating factory: loggers for clamped categories are wrapped in a subtractive clamp, every
    /// other category is passed through untouched. The inner factory remains fully responsible for
    /// provider dispatch, rule evaluation, scopes and reload handling.
    /// </summary>
    private sealed class ClampingLoggerFactory : ILoggerFactory
    {
        private readonly ILoggerFactory _inner;
        private readonly ConcurrentDictionary<string, ILogger> _clampedLoggers = new(StringComparer.Ordinal);

        /// <summary>
        /// Initializes the decorator over the fully configured stock factory.
        /// </summary>
        /// <param name="inner">The real factory that keeps owning provider dispatch, rules and scopes.</param>
        public ClampingLoggerFactory(ILoggerFactory inner)
        {
            _inner = inner;
        }

        /// <inheritdoc/>
        public ILogger CreateLogger(string categoryName)
        {
            ArgumentNullException.ThrowIfNull(categoryName);
            if (!IsClampedCategory(categoryName))
            {
                return _inner.CreateLogger(categoryName);
            }

            return _clampedLoggers.GetOrAdd(
                categoryName,
                static (name, factory) => new ClampingLogger(factory.CreateLogger(name)),
                _inner);
        }

        /// <inheritdoc/>
        public void AddProvider(ILoggerProvider provider) => _inner.AddProvider(provider);

        public void Dispose()
        {
            // The container owns and disposes the inner factory instance; this decorator must not
            // dispose it a second time.
        }
    }

    /// <summary>
    /// Purely subtractive clamp: entries beneath the floor in a clamped category are discarded before
    /// they reach any provider, no matter which rule, wildcard, provider alias or filter selected
    /// them. Entries at or above the floor pass through with their original level semantics.
    /// </summary>
    private sealed class ClampingLogger : ILogger
    {
        private readonly ILogger _inner;

        /// <summary>
        /// Initializes the clamp over a logger of a clamped category.
        /// </summary>
        /// <param name="inner">The stock logger produced by the real factory.</param>
        public ClampingLogger(ILogger inner)
        {
            _inner = inner;
        }

        /// <inheritdoc/>
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => _inner.BeginScope(state);

        /// <inheritdoc/>
        public bool IsEnabled(LogLevel logLevel) => logLevel >= Floor && _inner.IsEnabled(logLevel);

        /// <inheritdoc/>
        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (logLevel < Floor)
            {
                return;
            }

            _inner.Log(logLevel, eventId, state, exception, formatter);
        }
    }
}
