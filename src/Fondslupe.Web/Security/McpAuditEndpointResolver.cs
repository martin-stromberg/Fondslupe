namespace Fondslupe.Web.Security;

/// <summary>Derives a stable non-secret logical MCP endpoint for audit decisions without changing protocol bytes.</summary>
public static class McpAuditEndpointResolver
{
    /// <summary>
    /// Reads a buffered JSON-RPC request body, restores the stream for the MCP transport and derives
    /// a logical endpoint such as <c>/mcp/initialize</c> or <c>/mcp/tools/update.status</c>.
    /// The derivation shares the strict pre-dispatch inspection of <see cref="McpJsonRpcGuard"/> so
    /// audit attribution and allowlist enforcement can never diverge.
    /// </summary>
    /// <param name="context">The current HTTP context.</param>
    /// <param name="cancellationToken">A token to observe for cancellation requests.</param>
    /// <returns>The stable logical endpoint used only for audit attribution.</returns>
    public static async Task<string> ResolveAsync(HttpContext context, CancellationToken cancellationToken = default)
    {
        var inspection = await McpJsonRpcGuard.InspectAsync(context, cancellationToken);
        return inspection.LogicalEndpoint;
    }
}
