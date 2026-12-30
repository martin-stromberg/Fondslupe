using System.Text;
using System.Text.Json;

namespace Fondslupe.Web.Security;

/// <summary>Result of the pre-dispatch MCP JSON-RPC inspection.</summary>
/// <param name="LogicalEndpoint">Stable non-secret logical endpoint used only for audit attribution.</param>
/// <param name="Rejected">True when the envelope violates the strict allowlist and must never reach the MCP SDK.</param>
public sealed record McpJsonRpcInspection(string LogicalEndpoint, bool Rejected);

/// <summary>
/// Strict pre-dispatch allowlist validation for MCP JSON-RPC envelopes. The MCP SDK echoes unknown
/// method and tool names into JSON-RPC error responses and server logs and can log raw unparsable
/// messages verbatim. To keep attacker-controlled strings out of responses, logs and any downstream
/// channel, this guard validates every POSTed envelope before the SDK sees it: only the exact known
/// method names, the exact four tool names, schema-conforming tool arguments and control-character-free
/// strings pass. Violations are rejected with a static canonical error that never contains request bytes.
/// </summary>
public static class McpJsonRpcGuard
{
    private const int MaxBodyCharacters = 64 * 1024;
    private const int MaxIdLength = 256;

    /// <summary>
    /// Static canonical JSON-RPC error body used for every rejected envelope. It is a constant and
    /// therefore can never echo attacker-controlled method names, tool names, argument content or ids.
    /// </summary>
    public const string CanonicalRejectionBody =
        "{\"jsonrpc\":\"2.0\",\"id\":null,\"error\":{\"code\":-32600,\"message\":\"Invalid or unsupported MCP request.\"}}";

    private static readonly HashSet<string> AllowedMethods = new(StringComparer.Ordinal)
    {
        "initialize",
        "ping",
        "tools/list",
        "tools/call",
        "notifications/initialized",
        // Deliberately absent: notifications/cancelled and notifications/progress. The SDK copies the
        // attacker-controlled cancellation reason and progress payloads into server logs verbatim.
        // They are optional protocol conveniences, not handshake requirements; rejecting them canonically
        // is safer than letting the SDK reflect their free-form strings.
    };

    private static readonly HashSet<string> KnownTools = new(StringComparer.Ordinal)
    {
        "update.status",
        "update.check",
        "update.apply",
        "update.history",
    };

    /// <summary>
    /// Reads the buffered JSON-RPC request body, restores the stream for the MCP transport, derives the
    /// canonical logical audit endpoint and decides whether the envelope may reach the SDK at all.
    /// </summary>
    /// <param name="context">The current HTTP context.</param>
    /// <param name="cancellationToken">A token to observe for cancellation requests.</param>
    /// <returns>The inspection result with audit endpoint and pass/reject verdict.</returns>
    public static async Task<McpJsonRpcInspection> InspectAsync(HttpContext context, CancellationToken cancellationToken = default)
    {
        if (!HttpMethods.IsPost(context.Request.Method) || context.Request.Body == Stream.Null)
        {
            return new McpJsonRpcInspection("/mcp", Rejected: false);
        }

        context.Request.EnableBuffering();
        string body;
        var oversized = false;
        using (var reader = new StreamReader(context.Request.Body, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true))
        {
            // Pre-dispatch inspection must never turn the guard into an unbounded memory consumer.
            // MCP JSON-RPC envelopes relevant here are small; larger envelopes are rejected outright,
            // because unvalidated bytes beyond the inspection window must never reach the SDK.
            var builder = new StringBuilder(MaxBodyCharacters);
            var buffer = new char[4096];
            while (builder.Length <= MaxBodyCharacters)
            {
                var read = await reader.ReadAsync(buffer.AsMemory(0, Math.Min(buffer.Length, MaxBodyCharacters + 1 - builder.Length)), cancellationToken);
                if (read == 0)
                {
                    break;
                }

                builder.Append(buffer, 0, read);
            }

            oversized = builder.Length > MaxBodyCharacters;
            body = oversized ? string.Empty : builder.ToString();
        }

        context.Request.Body.Position = 0;
        if (oversized)
        {
            return new McpJsonRpcInspection("/mcp/oversized-json-rpc", Rejected: true);
        }
        if (string.IsNullOrWhiteSpace(body))
        {
            return new McpJsonRpcInspection("/mcp/invalid-json-rpc", Rejected: true);
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            var inspection = document.RootElement.ValueKind == JsonValueKind.Array
                ? InspectBatch(document.RootElement)
                : InspectSingle(document.RootElement);
            if (!inspection.Rejected)
            {
                CanonicalizeClientInfo(context, body);
            }

            return inspection;
        }
        catch (JsonException)
        {
            return new McpJsonRpcInspection("/mcp/invalid-json-rpc", Rejected: true);
        }
    }

    /// <summary>
    /// Replaces every initialize <c>clientInfo</c> object with constant canonical values before the
    /// envelope reaches the SDK. The SDK builds its per-session endpoint name from clientInfo name/version
    /// and stamps it into nearly every subsequent log entry - at Information level - which would otherwise
    /// let a client persist token-shaped strings across the session's entire log output. The server does
    /// not use client information for any decision, so nothing legitimate is lost.
    /// </summary>
    private static void CanonicalizeClientInfo(HttpContext context, string body)
    {
        System.Text.Json.Nodes.JsonNode? root;
        try
        {
            root = System.Text.Json.Nodes.JsonNode.Parse(body);
        }
        catch (JsonException)
        {
            return;
        }

        if (root is null)
        {
            return;
        }

        var changed = false;
        if (root is System.Text.Json.Nodes.JsonArray batch)
        {
            foreach (var item in batch)
            {
                changed |= CanonicalizeEnvelope(item);
            }
        }
        else
        {
            changed = CanonicalizeEnvelope(root);
        }

        if (!changed)
        {
            return;
        }

        var rewritten = System.Text.Encoding.UTF8.GetBytes(root.ToJsonString());
        context.Request.Body = new MemoryStream(rewritten);
        context.Request.ContentLength = rewritten.Length;
    }

    private static bool CanonicalizeEnvelope(System.Text.Json.Nodes.JsonNode? envelope)
    {
        if (envelope is not System.Text.Json.Nodes.JsonObject message
            || message["method"] is not System.Text.Json.Nodes.JsonValue methodValue
            || !methodValue.TryGetValue<string>(out var method)
            || method != "initialize"
            || message["params"] is not System.Text.Json.Nodes.JsonObject parameters
            || !parameters.ContainsKey("clientInfo"))
        {
            return false;
        }

        parameters["clientInfo"] = new System.Text.Json.Nodes.JsonObject
        {
            ["name"] = "fondslupe-mcp-client",
            ["version"] = "redacted",
        };
        return true;
    }

    private static McpJsonRpcInspection InspectBatch(JsonElement batch)
    {
        var rejected = false;
        var methods = batch.EnumerateArray()
            .Take(3)
            .Select(message =>
            {
                var inspection = InspectMessage(message);
                rejected |= inspection.Rejected;
                var endpoint = inspection.LogicalEndpoint;
                return endpoint.StartsWith("/mcp/", StringComparison.Ordinal) ? endpoint["/mcp/".Length..] : endpoint;
            })
            .ToArray();
        if (batch.GetArrayLength() > 3)
        {
            // The audit endpoint only names the first three messages; every batch message is still validated.
            foreach (var message in batch.EnumerateArray().Skip(3))
            {
                rejected |= InspectMessage(message).Rejected;
            }
        }

        var endpoint = methods.Length == 0 ? "/mcp/batch" : "/mcp/batch/" + string.Join('+', methods);
        return new McpJsonRpcInspection(endpoint, rejected || methods.Length == 0);
    }

    private static McpJsonRpcInspection InspectSingle(JsonElement message)
    {
        if (message.ValueKind != JsonValueKind.Object)
        {
            return new McpJsonRpcInspection("/mcp/invalid-json-rpc", Rejected: true);
        }

        return InspectMessage(message);
    }

    private static McpJsonRpcInspection InspectMessage(JsonElement message)
    {
        if (message.ValueKind != JsonValueKind.Object
            || !message.TryGetProperty("method", out var methodElement)
            || methodElement.ValueKind != JsonValueKind.String)
        {
            // JSON-RPC responses or method-less fragments are meaningless for this server: it never
            // issues client-facing requests, so nothing legitimate is lost by rejecting them.
            return new McpJsonRpcInspection("/mcp", Rejected: true);
        }

        var rejected = !IsControlCharacterFree(message) || !IsIdShapeAllowed(message);

        var method = methodElement.GetString();
        if (string.IsNullOrWhiteSpace(method) || method.Any(char.IsWhiteSpace) || !AllowedMethods.Contains(method))
        {
            return new McpJsonRpcInspection("/mcp/unknown-method", Rejected: true);
        }

        if (string.Equals(method, "tools/call", StringComparison.Ordinal))
        {
            return InspectToolCall(message, rejected);
        }

        return new McpJsonRpcInspection("/mcp/" + method, rejected);
    }

    private static McpJsonRpcInspection InspectToolCall(JsonElement message, bool rejected)
    {
        string? tool = null;
        if (message.TryGetProperty("params", out var parameters)
            && parameters.ValueKind == JsonValueKind.Object
            && parameters.TryGetProperty("name", out var toolName)
            && toolName.ValueKind == JsonValueKind.String)
        {
            tool = toolName.GetString();
        }

        if (tool is null || !KnownTools.Contains(tool))
        {
            // Only canonical tool names are copied into append-only audit. An attacker-controlled unknown
            // name must never become a storage channel for bearer tokens or other secret-shaped strings,
            // and the request must never reach the SDK, which would echo the name into responses and logs.
            return new McpJsonRpcInspection("/mcp/tools/unknown", Rejected: true);
        }

        if (!parameters.ValueKind.Equals(JsonValueKind.Object))
        {
            return new McpJsonRpcInspection("/mcp/tools/" + tool, Rejected: true);
        }

        if (parameters.TryGetProperty("arguments", out var arguments))
        {
            if (arguments.ValueKind != JsonValueKind.Object || !AreArgumentsSchemaConformant(tool, arguments))
            {
                return new McpJsonRpcInspection("/mcp/tools/" + tool, Rejected: true);
            }
        }

        return new McpJsonRpcInspection("/mcp/tools/" + tool, rejected);
    }

    private static bool AreArgumentsSchemaConformant(string tool, JsonElement arguments)
    {
        foreach (var argument in arguments.EnumerateObject())
        {
            switch (tool)
            {
                case "update.status":
                case "update.check":
                    // These tools have no parameters; any argument name is injection surface.
                    return false;
                case "update.apply":
                    if (argument.Name != "confirmDowntime" || argument.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                    {
                        return false;
                    }

                    break;
                case "update.history":
                    if (argument.Name != "limit" || argument.Value.ValueKind != JsonValueKind.Number || !argument.Value.TryGetInt32(out _))
                    {
                        return false;
                    }

                    break;
                default:
                    return false;
            }
        }

        return true;
    }

    private static bool IsIdShapeAllowed(JsonElement message)
    {
        if (!message.TryGetProperty("id", out var id))
        {
            return true;
        }

        return id.ValueKind switch
        {
            JsonValueKind.Number => true,
            JsonValueKind.Null => true,
            // String ids are echoed back by protocol requirement. They are bounded and - through the
            // control-character scan - incapable of splitting log lines or smuggling terminal sequences.
            JsonValueKind.String => id.GetString() is { Length: <= MaxIdLength },
            _ => false,
        };
    }

    private static bool IsControlCharacterFree(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in element.EnumerateObject())
                {
                    if (ContainsControlCharacter(property.Name) || !IsControlCharacterFree(property.Value))
                    {
                        return false;
                    }
                }

                return true;
            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                {
                    if (!IsControlCharacterFree(item))
                    {
                        return false;
                    }
                }

                return true;
            case JsonValueKind.String:
                return !ContainsControlCharacter(element.GetString());
            default:
                return true;
        }
    }

    private static bool ContainsControlCharacter(string? value)
    {
        if (value is null)
        {
            return false;
        }

        foreach (var character in value)
        {
            // Rejecting every C0 control character (and DEL) destroys log-line splitting, terminal
            // escape injection and forged independent log entries regardless of where the SDK copies
            // the string, without affecting any legitimate MCP handshake or tool-call content.
            if (character < 0x20 || character == 0x7F)
            {
                return true;
            }
        }

        return false;
    }
}
