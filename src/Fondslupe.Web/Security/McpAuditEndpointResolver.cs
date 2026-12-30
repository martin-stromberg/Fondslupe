using System.Text;
using System.Text.Json;

namespace Fondslupe.Web.Security;

/// <summary>Derives a stable non-secret logical MCP endpoint for audit decisions without changing protocol bytes.</summary>
public static class McpAuditEndpointResolver
{
    private const int MaxAuditBodyCharacters = 64 * 1024;

    /// <summary>
    /// Reads a buffered JSON-RPC request body, restores the stream for the MCP transport and derives
    /// a logical endpoint such as <c>/mcp/initialize</c> or <c>/mcp/tools/update.status</c>.
    /// </summary>
    /// <param name="context">The current HTTP context.</param>
    /// <param name="cancellationToken">A token to observe for cancellation requests.</param>
    /// <returns>The stable logical endpoint used only for audit attribution.</returns>
    public static async Task<string> ResolveAsync(HttpContext context, CancellationToken cancellationToken = default)
    {
        if (!HttpMethods.IsPost(context.Request.Method) || context.Request.Body == Stream.Null)
        {
            return "/mcp";
        }

        context.Request.EnableBuffering();
        string body;
        var oversized = false;
        using (var reader = new StreamReader(context.Request.Body, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true))
        {
            // Audit attribution must never turn the pre-dispatch guard into an unbounded memory consumer.
            // MCP JSON-RPC envelopes relevant here are small; larger envelopes are still restored unchanged
            // for the transport but receive only this stable oversized logical endpoint in audit.
            var builder = new StringBuilder(MaxAuditBodyCharacters);
            var buffer = new char[4096];
            while (builder.Length <= MaxAuditBodyCharacters)
            {
                var read = await reader.ReadAsync(buffer.AsMemory(0, Math.Min(buffer.Length, MaxAuditBodyCharacters + 1 - builder.Length)), cancellationToken);
                if (read == 0)
                {
                    break;
                }

                builder.Append(buffer, 0, read);
            }

            oversized = builder.Length > MaxAuditBodyCharacters;
            body = oversized ? string.Empty : builder.ToString();
        }

        context.Request.Body.Position = 0;
        if (oversized)
        {
            return "/mcp/oversized-json-rpc";
        }
        if (string.IsNullOrWhiteSpace(body))
        {
            return "/mcp";
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            return document.RootElement.ValueKind == JsonValueKind.Array
                ? ResolveBatch(document.RootElement)
                : ResolveMessage(document.RootElement);
        }
        catch (JsonException)
        {
            return "/mcp/invalid-json-rpc";
        }
    }

    private static string ResolveBatch(JsonElement batch)
    {
        var methods = batch.EnumerateArray()
            .Take(3)
            .Select(ResolveMessage)
            .Select(endpoint => endpoint.StartsWith("/mcp/", StringComparison.Ordinal) ? endpoint["/mcp/".Length..] : endpoint)
            .ToArray();
        return methods.Length == 0 ? "/mcp/batch" : "/mcp/batch/" + string.Join('+', methods);
    }

    private static string ResolveMessage(JsonElement message)
    {
        if (message.ValueKind != JsonValueKind.Object
            || !message.TryGetProperty("method", out var methodElement)
            || methodElement.ValueKind != JsonValueKind.String)
        {
            return "/mcp";
        }

        var method = methodElement.GetString();
        if (string.IsNullOrWhiteSpace(method) || method.Any(char.IsWhiteSpace))
        {
            return "/mcp";
        }

        if (string.Equals(method, "tools/call", StringComparison.Ordinal)
            && message.TryGetProperty("params", out var parameters)
            && parameters.ValueKind == JsonValueKind.Object
            && parameters.TryGetProperty("name", out var toolName)
            && toolName.ValueKind == JsonValueKind.String)
        {
            // Only canonical tool names are copied into append-only audit. An attacker-controlled unknown
            // name must never become a storage channel for bearer tokens or other secret-shaped strings.
            var tool = toolName.GetString();
            return tool is "update.status" or "update.check" or "update.apply" or "update.history"
                ? "/mcp/tools/" + tool
                : "/mcp/tools/unknown";
        }

        return method switch
        {
            "initialize" or "ping" or "notifications/initialized" or "tools/list" => "/mcp/" + method,
            _ => "/mcp/unknown-method",
        };
    }
}
