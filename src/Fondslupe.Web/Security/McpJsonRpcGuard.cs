using System.Text;
using System.Text.Json;

namespace Fondslupe.Web.Security;

/// <summary>Result of the pre-dispatch MCP JSON-RPC inspection.</summary>
/// <param name="LogicalEndpoint">Stable non-secret logical endpoint used only for audit attribution.</param>
/// <param name="Rejected">True when the envelope violates the strict allowlist and must never reach the MCP SDK.</param>
public sealed record McpJsonRpcInspection(string LogicalEndpoint, bool Rejected);

/// <summary>
/// Strict pre-dispatch schema validation for MCP JSON-RPC envelopes. The MCP SDK is treated as an
/// untrusted consumer: it echoes invalid method, tool and protocol-version values into JSON-RPC error
/// responses and server logs, derives log endpoint names from clientInfo and can log raw unparsable
/// messages verbatim. Every POSTed envelope is therefore validated completely before the SDK sees it.
/// Only exact protocol constants, the exact four tool names, schema-conforming primitive arguments and
/// tightly bounded correlation ids pass. initialize clientInfo and capabilities are replaced by constant
/// values because this server never uses client-supplied capabilities for a decision. Violations are
/// rejected with a static canonical error that never contains request bytes.
/// </summary>
public static class McpJsonRpcGuard
{
    private const int MaxBodyCharacters = 64 * 1024;
    private const int MaxStringIdLength = 64;

    /// <summary>
    /// Static canonical JSON-RPC error body used for every rejected envelope. It is a constant and
    /// therefore can never echo attacker-controlled method names, tool names, argument content or ids.
    /// </summary>
    public const string CanonicalRejectionBody =
        "{\"jsonrpc\":\"2.0\",\"id\":null,\"error\":{\"code\":-32600,\"message\":\"Invalid or unsupported MCP request.\"}}";

    /// <summary>
    /// Static last-resort body for an unexpected failure after validation. It deliberately carries no
    /// exception message because upstream exception text can contain attacker-controlled protocol values.
    /// </summary>
    public const string CanonicalInternalErrorBody =
        "{\"jsonrpc\":\"2.0\",\"id\":null,\"error\":{\"code\":-32603,\"message\":\"Internal MCP error.\"}}";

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

    // ModelContextProtocol.Core 2.5.0 exposes these exact values in
    // McpProtocolVersions.InitializeHandshakeProtocolVersions. The later per-request metadata version
    // 2026-07-28 is intentionally not valid for the initialize handshake itself.
    private static readonly HashSet<string> InitializeProtocolVersions = new(StringComparer.Ordinal)
    {
        "2024-11-05",
        "2025-03-26",
        "2025-06-18",
        "2025-11-25",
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
        var isPost = HttpMethods.IsPost(context.Request.Method);
        var transportHeadersAllowed = AreTransportHeadersAllowed(context, isPost);
        if (!isPost || context.Request.Body == Stream.Null)
        {
            return new McpJsonRpcInspection(transportHeadersAllowed ? "/mcp" : "/mcp/invalid-headers", Rejected: !transportHeadersAllowed);
        }

        context.Request.EnableBuffering();
        string body;
        var oversized = false;
        try
        {
            using var reader = new StreamReader(context.Request.Body, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true), detectEncodingFromByteOrderMarks: false, leaveOpen: true);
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
        catch (DecoderFallbackException)
        {
            return new McpJsonRpcInspection("/mcp/invalid-json-rpc", Rejected: true);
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
            if (!transportHeadersAllowed)
            {
                // Preserve the more specific schema endpoint for malformed JSON-RPC bodies; transport-only
                // failures use their own canonical endpoint. Either way the request is rejected here.
                return inspection.Rejected ? inspection : new McpJsonRpcInspection("/mcp/invalid-headers", Rejected: true);
            }

            if (!inspection.Rejected
                && HasInitializeProtocolHeaderMismatch(document.RootElement, context.Request.Headers["MCP-Protocol-Version"].ToString()))
            {
                return new McpJsonRpcInspection("/mcp/header-mismatch", Rejected: true);
            }

            if (!inspection.Rejected && !TryCanonicalizeRequest(context, body))
            {
                // Canonicalization is part of the trust boundary. If the already validated body cannot be
                // rewritten for any reason, fail closed instead of letting the original bytes reach the SDK.
                return new McpJsonRpcInspection("/mcp/invalid-json-rpc", Rejected: true);
            }

            return inspection;
        }
        catch (JsonException)
        {
            return new McpJsonRpcInspection("/mcp/invalid-json-rpc", Rejected: true);
        }
        catch (ArgumentException)
        {
            // Defensive duplicate/malformed-object guard: malformed input must produce the same constant
            // rejection rather than an unhandled HTTP 500, regardless of which JSON layer detects it.
            return new McpJsonRpcInspection("/mcp/invalid-json-rpc", Rejected: true);
        }
        catch (InvalidOperationException)
        {
            return new McpJsonRpcInspection("/mcp/invalid-json-rpc", Rejected: true);
        }
    }

    private static bool AreTransportHeadersAllowed(HttpContext context, bool isPost)
    {
        // The MCP transport is part of the same trust boundary as the JSON body. SDK 2.5.0 copies an
        // unsupported MCP-Protocol-Version header verbatim into JSON-RPC error message/data, and the
        // 2026 header-routing revision can copy Mcp-Method/Mcp-Name values into mismatch errors. This
        // installation deliberately operates the explicitly configured stateless pre-2026 transport only:
        // session and resume headers are invalid, while meaningless 2026 routing headers are stripped below
        // before their attacker-controlled values can reach the SDK.
        var protocolVersion = context.Request.Headers["MCP-Protocol-Version"].ToString();
        if (!string.IsNullOrEmpty(protocolVersion) && !InitializeProtocolVersions.Contains(protocolVersion))
        {
            return false;
        }

        if (context.Request.Headers.ContainsKey("Mcp-Session-Id")
            || context.Request.Headers.ContainsKey("Last-Event-ID"))
        {
            return false;
        }

        // The current .NET client emits Mcp-Method even for pre-2026 handshakes, although the pinned
        // server only interprets the routing headers for the 2026 header-routing revision. Since this
        // server deliberately rejects that revision, the headers carry no legitimate semantics here.
        // Strip rather than reject them: clients remain compatible, while their attacker-controlled values
        // never cross the trust boundary into the SDK.
        foreach (var key in context.Request.Headers.Keys.ToArray())
        {
            if (key.Equals("Mcp-Method", StringComparison.OrdinalIgnoreCase)
                || key.Equals("Mcp-Name", StringComparison.OrdinalIgnoreCase)
                || key.StartsWith("Mcp-Param-", StringComparison.OrdinalIgnoreCase))
            {
                context.Request.Headers.Remove(key);
            }
        }

        if (!IsAcceptHeaderAllowed(context, isPost))
        {
            return false;
        }

        if (!isPost)
        {
            return true;
        }

        if (!IsJsonContentTypeAllowed(context.Request.ContentType))
        {
            return false;
        }

        // Parameters other than UTF-8 charset were rejected above. Rewrite the remaining valid values so
        // casing, whitespace and parameter ordering cannot become a downstream reflection channel either.
        context.Request.ContentType = "application/json; charset=utf-8";
        return true;
    }

    private static bool IsAcceptHeaderAllowed(HttpContext context, bool isPost)
    {
        var accept = context.Request.Headers.Accept.ToString();
        if (isPost)
        {
            if (!ContainsMediaType(accept, "application/json") || !ContainsMediaType(accept, "text/event-stream"))
            {
                return false;
            }

            context.Request.Headers.Accept = "application/json, text/event-stream";
            return true;
        }

        if (HttpMethods.IsGet(context.Request.Method))
        {
            if (!ContainsMediaType(accept, "text/event-stream"))
            {
                return false;
            }

            context.Request.Headers.Accept = "text/event-stream";
        }

        return true;
    }

    private static bool ContainsMediaType(string acceptHeader, string mediaType)
    {
        foreach (var entry in acceptHeader.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var type = entry.Split(';', 2)[0].Trim();
            if (string.Equals(type, mediaType, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsJsonContentTypeAllowed(string? contentType)
    {
        if (string.IsNullOrWhiteSpace(contentType))
        {
            return false;
        }

        var parts = contentType.Split(';');
        if (!string.Equals(parts[0].Trim(), "application/json", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        foreach (var parameter in parts.Skip(1))
        {
            if (string.IsNullOrWhiteSpace(parameter))
            {
                continue;
            }

            var separator = parameter.IndexOf('=');
            if (separator <= 0
                || !string.Equals(parameter[..separator].Trim(), "charset", StringComparison.OrdinalIgnoreCase)
                || !string.Equals(parameter[(separator + 1)..].Trim().Trim('"'), "utf-8", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }

    private static bool HasInitializeProtocolHeaderMismatch(JsonElement root, string? protocolVersionHeader)
    {
        if (string.IsNullOrEmpty(protocolVersionHeader))
        {
            return false;
        }

        if (root.ValueKind == JsonValueKind.Array)
        {
            foreach (var message in root.EnumerateArray())
            {
                if (HasInitializeProtocolHeaderMismatch(message, protocolVersionHeader))
                {
                    return true;
                }
            }

            return false;
        }

        return root.ValueKind == JsonValueKind.Object
            && root.TryGetProperty("method", out var method)
            && method.ValueKind == JsonValueKind.String
            && method.GetString() == "initialize"
            && root.TryGetProperty("params", out var parameters)
            && parameters.ValueKind == JsonValueKind.Object
            && parameters.TryGetProperty("protocolVersion", out var protocolVersion)
            && protocolVersion.ValueKind == JsonValueKind.String
            && !string.Equals(protocolVersion.GetString(), protocolVersionHeader, StringComparison.Ordinal);
    }

    /// <summary>
    /// Canonicalizes every accepted envelope before it reaches the SDK. initialize clientInfo name/version
    /// are incorporated into nearly every SDK session log entry, while capabilities are attacker-controlled
    /// extensible JSON. This server never sends client-initiated sampling/root/elicitation requests, so empty
    /// capabilities are protocol-conformant for everything the server actually supports; replacing both
    /// values loses no legitimate server behavior. protocolVersion is not rewritten: unlike free-form
    /// metadata it has negotiation semantics, so only exact SDK-supported handshake versions are accepted
    /// and all other values fail closed. Non-initialize envelopes are still reserialized into compact,
    /// duplicate-free JSON so the SDK never receives attacker-controlled whitespace or byte-level formatting.
    /// </summary>
    /// <param name="context">The current HTTP context whose buffered request body is replaced.</param>
    /// <param name="body">The already size-limited and schema-validated JSON-RPC request text.</param>
    /// <returns>True when the request body was replaced by canonical JSON; otherwise false.</returns>
    private static bool TryCanonicalizeRequest(HttpContext context, string body)
    {
        System.Text.Json.Nodes.JsonNode? root;
        try
        {
            root = System.Text.Json.Nodes.JsonNode.Parse(body);
        }
        catch (JsonException)
        {
            return false;
        }
        catch (ArgumentException)
        {
            return false;
        }

        if (root is null)
        {
            return false;
        }

        try
        {
            if (root is System.Text.Json.Nodes.JsonArray batch)
            {
                foreach (var item in batch)
                {
                    CanonicalizeEnvelope(item);
                }
            }
            else
            {
                CanonicalizeEnvelope(root);
            }
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }

        // Even when no initialize message needed semantic replacement, rewrite every accepted envelope into
        // a duplicate-free, compact JSON representation. The SDK therefore never receives attacker-controlled
        // whitespace, duplicate-key ambiguity or original byte-level formatting either.
        var rewritten = System.Text.Encoding.UTF8.GetBytes(root.ToJsonString());
        context.Request.Body = new MemoryStream(rewritten);
        context.Request.ContentLength = rewritten.Length;
        return true;
    }

    private static void CanonicalizeEnvelope(System.Text.Json.Nodes.JsonNode? envelope)
    {
        if (envelope is not System.Text.Json.Nodes.JsonObject message
            || message["method"] is not System.Text.Json.Nodes.JsonValue methodValue
            || !methodValue.TryGetValue<string>(out var method)
            || method != "initialize"
            || message["params"] is not System.Text.Json.Nodes.JsonObject parameters)
        {
            return;
        }

        parameters["capabilities"] = new System.Text.Json.Nodes.JsonObject();
        parameters["clientInfo"] = new System.Text.Json.Nodes.JsonObject
        {
            ["name"] = "fondslupe-mcp-client",
            ["version"] = "redacted",
        };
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
        if (message.ValueKind != JsonValueKind.Object)
        {
            // JSON-RPC responses or method-less fragments are meaningless for this server: it never
            // issues client-facing requests, so nothing legitimate is lost by rejecting them.
            return new McpJsonRpcInspection("/mcp", Rejected: true);
        }

        if (ContainsDuplicatePropertyNames(message))
        {
            // System.Text.Json objects otherwise use last-key-wins lookup while enumeration preserves all
            // keys. That ambiguity is malformed input and must never reach either JsonNode or the SDK.
            return new McpJsonRpcInspection("/mcp/invalid-json-rpc", Rejected: true);
        }

        if (!message.TryGetProperty("method", out var methodElement)
            || methodElement.ValueKind != JsonValueKind.String)
        {
            return new McpJsonRpcInspection("/mcp", Rejected: true);
        }

        var rejected = !IsControlCharacterFree(message);

        var method = methodElement.GetString();
        if (string.IsNullOrWhiteSpace(method) || method.Any(char.IsWhiteSpace) || !AllowedMethods.Contains(method))
        {
            return new McpJsonRpcInspection("/mcp/unknown-method", Rejected: true);
        }

        var endpoint = "/mcp/" + method;
        if (!IsEnvelopeSchemaConformant(message, method))
        {
            return new McpJsonRpcInspection(endpoint, Rejected: true);
        }

        if (string.Equals(method, "tools/call", StringComparison.Ordinal))
        {
            return InspectToolCall(message, rejected);
        }

        if (string.Equals(method, "initialize", StringComparison.Ordinal) && !IsInitializeSchemaConformant(message))
        {
            return new McpJsonRpcInspection(endpoint, Rejected: true);
        }

        if (method is "ping" or "tools/list" or "notifications/initialized" && !HasEmptyOrAbsentParams(message))
        {
            return new McpJsonRpcInspection(endpoint, Rejected: true);
        }

        return new McpJsonRpcInspection(endpoint, rejected);
    }

    private static bool IsEnvelopeSchemaConformant(JsonElement message, string method)
    {
        if (!message.TryGetProperty("jsonrpc", out var jsonrpc)
            || jsonrpc.ValueKind != JsonValueKind.String
            || jsonrpc.GetString() != "2.0")
        {
            return false;
        }

        foreach (var property in message.EnumerateObject())
        {
            if (property.Name is not ("jsonrpc" or "method" or "params" or "id"))
            {
                return false;
            }
        }

        if (method == "notifications/initialized")
        {
            // MCP notifications are defined without an id. In particular, an explicit null id is malformed
            // for MCP rather than a request correlation value.
            return !message.TryGetProperty("id", out _);
        }

        // MCP requests MUST carry a string or integer id; a missing or null id is not a valid request.
        return message.TryGetProperty("id", out var id) && IsIdShapeAllowed(id);
    }

    private static bool IsInitializeSchemaConformant(JsonElement message)
    {
        if (!message.TryGetProperty("params", out var parameters) || parameters.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var requiredCount = 0;
        foreach (var property in parameters.EnumerateObject())
        {
            switch (property.Name)
            {
                case "protocolVersion":
                case "capabilities":
                case "clientInfo":
                    requiredCount++;
                    break;
                default:
                    // No _meta or extension object is needed by this server. Rejecting it prevents another
                    // free-form object graph from crossing the trust boundary at all.
                    return false;
            }
        }

        if (requiredCount != 3
            || !parameters.TryGetProperty("protocolVersion", out var protocolVersion)
            || protocolVersion.ValueKind != JsonValueKind.String
            || !InitializeProtocolVersions.Contains(protocolVersion.GetString() ?? string.Empty)
            || !parameters.TryGetProperty("capabilities", out var capabilities)
            || capabilities.ValueKind != JsonValueKind.Object
            || !parameters.TryGetProperty("clientInfo", out var clientInfo)
            || clientInfo.ValueKind != JsonValueKind.Object
            || !clientInfo.TryGetProperty("name", out var clientName)
            || clientName.ValueKind != JsonValueKind.String
            || !clientInfo.TryGetProperty("version", out var clientVersion)
            || clientVersion.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        return true;
    }

    private static bool HasEmptyOrAbsentParams(JsonElement message)
    {
        if (!message.TryGetProperty("params", out var parameters))
        {
            return true;
        }

        return parameters.ValueKind == JsonValueKind.Object && !parameters.EnumerateObject().Any();
    }

    private static McpJsonRpcInspection InspectToolCall(JsonElement message, bool rejected)
    {
        if (!message.TryGetProperty("params", out var parameters) || parameters.ValueKind != JsonValueKind.Object)
        {
            return new McpJsonRpcInspection("/mcp/tools/unknown", Rejected: true);
        }

        string? tool = null;
        JsonElement? arguments = null;
        var hasArguments = false;
        foreach (var property in parameters.EnumerateObject())
        {
            switch (property.Name)
            {
                case "name":
                    if (property.Value.ValueKind != JsonValueKind.String)
                    {
                        return new McpJsonRpcInspection("/mcp/tools/unknown", Rejected: true);
                    }

                    tool = property.Value.GetString();
                    break;
                case "arguments":
                    arguments = property.Value;
                    hasArguments = true;
                    break;
                default:
                    // In particular _meta is optional protocol metadata and never required for these four
                    // tools. It is excluded because it is an attacker-controlled extensibility object.
                    return new McpJsonRpcInspection("/mcp/tools/unknown", Rejected: true);
            }
        }

        if (tool is null || !KnownTools.Contains(tool))
        {
            // Only canonical tool names are copied into append-only audit. An attacker-controlled unknown
            // name must never become a storage channel for bearer tokens or other secret-shaped strings,
            // and the request must never reach the SDK, which would echo the name into responses and logs.
            return new McpJsonRpcInspection("/mcp/tools/unknown", Rejected: true);
        }

        if (hasArguments
            && (arguments!.Value.ValueKind != JsonValueKind.Object || !AreArgumentsSchemaConformant(tool, arguments.Value)))
        {
            return new McpJsonRpcInspection("/mcp/tools/" + tool, Rejected: true);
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

    private static bool IsIdShapeAllowed(JsonElement id)
    {
        return id.ValueKind switch
        {
            // Numeric request ids are confined to non-negative integers. Fractional or negative numbers
            // have no legitimate use in the MCP clients supported here and only increase parser ambiguity.
            JsonValueKind.Number => id.TryGetInt64(out var numericId) && numericId >= 0,
            // MCP permits string ids, so rejecting them wholesale would be protocol-incompatible. They are
            // instead confined to short ASCII-printable values and must not contain the exact machine-token
            // shape whose reflection the guard exists to prevent. Unicode separators, bidi controls and C1
            // characters are outside printable ASCII and are rejected even when JSON serialization escapes them.
            JsonValueKind.String => IsStringIdAllowed(id.GetString()),
            _ => false,
        };
    }

    private static bool IsStringIdAllowed(string? id)
    {
        if (id is null || id.Length is 0 or > MaxStringIdLength || MachineTokenShape.Contains(id))
        {
            return false;
        }

        foreach (var character in id)
        {
            if (character is < (char)0x20 or > (char)0x7E)
            {
                return false;
            }
        }

        return true;
    }

    private static bool ContainsDuplicatePropertyNames(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                var names = new HashSet<string>(StringComparer.Ordinal);
                foreach (var property in element.EnumerateObject())
                {
                    if (!names.Add(property.Name) || ContainsDuplicatePropertyNames(property.Value))
                    {
                        return true;
                    }
                }

                return false;
            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                {
                    if (ContainsDuplicatePropertyNames(item))
                    {
                        return true;
                    }
                }

                return false;
            default:
                return false;
        }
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
