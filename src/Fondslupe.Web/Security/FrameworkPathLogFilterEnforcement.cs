using Microsoft.Extensions.Options;

namespace Fondslupe.Web.Security;

/// <summary>
/// Enforces a hard floor of <see cref="LogLevel.Warning"/> for framework log categories whose
/// Debug/Trace diagnostic messages can embed raw, attacker-controlled request paths or URLs.
/// Machine tokens can be placed in the URL path before any application middleware can canonicalize
/// them; AK 3.1 forbids their persistence in application logs under any operator loglevel. The floor
/// must be Warning rather than Information because the per-request hosting diagnostics emit their
/// path-bearing starting/finished messages at Information level.
/// <para>
/// This is deliberately implemented as <see cref="IPostConfigureOptions{TOptions}"/> rather than a
/// plain <c>AddFilter</c> call: filter resolution prefers the longest matching category prefix and,
/// on equal length, the later rule. Post-configuration always runs after every configuration- and
/// code-registered rule (including reloaded <c>appsettings.json</c> changes), so an operator
/// Trace/Debug entry for these exact categories cannot undermine the floor. Rules that reach
/// strictly beneath a clamped subtree are removed unless they are themselves at least as strict as
/// the floor; rules for shorter prefixes (for example <c>Microsoft.AspNetCore</c> or the default
/// level) intentionally remain effective for every other category, so operational Debug/Trace
/// diagnostics stay available outside the path-carrying framework channels.
/// </para>
/// </summary>
internal sealed class FrameworkPathLogFilterEnforcement : IPostConfigureOptions<LoggerFilterOptions>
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

    public void PostConfigure(string? name, LoggerFilterOptions options)
    {
        // Neutralize any rule - configuration- or code-defined, global or provider-specific - that
        // reaches into a clamped subtree and would re-enable verbose logging beneath the floor.
        // Rules that are themselves at least as strict as the floor are harmless and stay untouched.
        for (var index = options.Rules.Count - 1; index >= 0; index--)
        {
            var rule = options.Rules[index];
            if (rule.CategoryName is { Length: > 0 } category
                && ReachesIntoClampedSubtree(category)
                && rule.LogLevel is null or < Floor)
            {
                options.Rules.RemoveAt(index);
            }
        }

        // Append the floor rules last. No configuration can express a longer matching prefix than the
        // exact emitting framework category, and any such exact-prefix rule inside the subtree was
        // removed above, so this floor is final for these categories regardless of operator settings.
        foreach (var prefix in ClampedCategoryPrefixes)
        {
            options.Rules.Add(new LoggerFilterRule(null, prefix, Floor, null));
        }
    }

    private static bool ReachesIntoClampedSubtree(string ruleCategory)
    {
        foreach (var prefix in ClampedCategoryPrefixes)
        {
            if (ruleCategory.Length >= prefix.Length
                && ruleCategory.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
