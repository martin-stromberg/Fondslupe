namespace Fondslupe.Web.Security;

/// <summary>Shared request-level enforcement adapter used by the HTTP API and the MCP endpoint.</summary>
public static class ClientAccessEvaluator
{
    /// <summary>
    /// Evaluates bearer token, client lifecycle, scope and immediate remote IP for one request.
    /// Every decision is audited by <see cref="ClientSecurityStore"/>.
    /// </summary>
    /// <param name="context">The current HTTP context.</param>
    /// <param name="store">The shared client-security core.</param>
    /// <param name="requiredScope">The exact scope required for the logical endpoint.</param>
    /// <param name="endpoint">Stable logical endpoint name used in audit records.</param>
    /// <param name="surface">Logical surface, normally <c>http</c> or <c>mcp</c>.</param>
    /// <returns>Null when access is allowed; otherwise the error response to return/write.</returns>
    public static IResult? Evaluate(HttpContext context, ClientSecurityStore store, string requiredScope, string endpoint, string surface)
    {
        var decision = store.Authenticate(
            context.Request.Headers.Authorization.ToString(),
            context.Connection.RemoteIpAddress,
            surface,
            endpoint,
            requiredScope);
        if (decision.Allowed)
        {
            return null;
        }

        return Results.Json(
            new
            {
                error = decision.ErrorCode,
                message = decision.Reason,
            },
            statusCode: decision.HttpStatusCode);
    }
}
