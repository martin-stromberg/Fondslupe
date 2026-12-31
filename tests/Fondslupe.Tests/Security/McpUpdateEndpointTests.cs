using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Fondslupe.Web.Security;
using ModelContextProtocol.Client;
using msTools.Updater;

namespace Fondslupe.Tests.Security;

[Collection("UpdateApiHost")]
public sealed class McpUpdateEndpointTests
{
    [Fact]
    public async Task McpEndpoint_RequiresSameBearerTokenAndUpdateScopeBeforeProtocolDispatch()
    {
        using var host = UpdateApiTestHost.Create();
        var valid = host.Clients.CreateClient("agent", [ClientScopes.UpdateControl]);
        var adminOnly = host.Clients.CreateClient("admin", [ClientScopes.Admin]);
        using var http = host.Factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await http.PostAsync("/mcp", JsonContent.Create(new { jsonrpc = "2.0", id = 1, method = "initialize" }))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.PostAsync("/MCP", JsonContent.Create(new { jsonrpc = "2.0", id = 10, method = "initialize" }))).StatusCode);
        using (var request = new HttpRequestMessage(HttpMethod.Post, "/mcp"))
        {
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", adminOnly.Token);
            request.Content = JsonContent.Create(new { jsonrpc = "2.0", id = 1, method = "initialize" });
            Assert.Equal(HttpStatusCode.Forbidden, (await http.SendAsync(request)).StatusCode);
        }

        var rotated = host.Clients.RotateClient("agent");
        host.Clients.RevokeClient("agent");
        using (var revokedRequest = new HttpRequestMessage(HttpMethod.Post, "/mcp"))
        {
            revokedRequest.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", rotated.Token);
            revokedRequest.Content = JsonContent.Create(new { jsonrpc = "2.0", id = 2, method = "initialize" });
            Assert.Equal(HttpStatusCode.Unauthorized, (await http.SendAsync(revokedRequest)).StatusCode);
        }

        var replacement = host.Clients.CreateClient("replacement-agent", [ClientScopes.UpdateControl]);
        using (var maliciousAuditInput = new HttpRequestMessage(HttpMethod.Post, "/mcp"))
        {
            maliciousAuditInput.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", replacement.Token);
            maliciousAuditInput.Content = JsonContent.Create(new
            {
                jsonrpc = "2.0",
                id = 3,
                method = "tools/call",
                @params = new { name = replacement.Token, arguments = new { } },
            });
            await http.SendAsync(maliciousAuditInput);
        }

        await using var client = await CreateMcpClient(http, replacement.Token);
        Assert.NotNull(client.ServerInfo);

        var audit = host.Clients.GetAuditEvents();
        Assert.Contains(audit, e => e.Surface == "mcp" && e.Outcome == "allowed" && e.ClientName == "replacement-agent");
        Assert.Contains(audit, e => e is { Surface: "mcp", Endpoint: "/mcp/initialize", Outcome: "denied", ClientName: "admin" });
        Assert.Contains(audit, e => e is { Surface: "mcp", Endpoint: "/mcp/initialize", Outcome: "denied", ClientName: "agent", Reason: "CLIENT_REVOKED" });
        Assert.Contains(audit, e => e is { Surface: "mcp", Endpoint: "/mcp/tools/unknown", Outcome: "allowed", ClientName: "replacement-agent" });
        Assert.DoesNotContain(valid.Token, JsonSerializer.Serialize(audit));
        Assert.DoesNotContain(rotated.Token, JsonSerializer.Serialize(audit));
        Assert.DoesNotContain(replacement.Token, JsonSerializer.Serialize(audit));
    }

    [Fact]
    public async Task McpEndpoint_ListsExactlyTheFourUpdateTools_AndNoDataOrOperationsTools()
    {
        using var host = UpdateApiTestHost.Create();
        var provisioned = host.Clients.CreateClient("agent", [ClientScopes.UpdateControl]);
        using var http = host.Factory.CreateClient();
        await using var client = await CreateMcpClient(http, provisioned.Token);

        var tools = await client.ListToolsAsync();
        var names = tools.Select(tool => tool.Name).OrderBy(name => name, StringComparer.Ordinal).ToArray();

        Assert.Equal(["update.apply", "update.check", "update.history", "update.status"], names);
        Assert.DoesNotContain(names, name => name.StartsWith("data", StringComparison.Ordinal) || name.StartsWith("analysis", StringComparison.Ordinal) || name.StartsWith("operations", StringComparison.Ordinal));
    }

    [Fact]
    public async Task McpTools_StatusCheckApplyAndHistory_DelegateToSameOrchestrationAsHttp()
    {
        using var host = UpdateApiTestHost.Create();
        var provisioned = host.Clients.CreateClient("agent", [ClientScopes.UpdateControl]);
        using var http = host.Factory.CreateClient();
        await using var client = await CreateMcpClient(http, provisioned.Token);

        var status = await client.CallToolAsync("update.status", new Dictionary<string, object?>());
        Assert.NotEqual(true, status.IsError);
        var check = await client.CallToolAsync("update.check", new Dictionary<string, object?>());
        Assert.NotEqual(true, check.IsError);
        Assert.True(check.StructuredContent.HasValue);
        var structuredCheck = check.StructuredContent.Value.GetRawText();
        Assert.Contains("\"trigger\":\"Manual\"", structuredCheck);
        Assert.Contains("\"operation\":\"Check\"", structuredCheck);
        var apply = await client.CallToolAsync("update.apply", new Dictionary<string, object?> { ["confirmDowntime"] = true });
        Assert.NotEqual(true, apply.IsError);
        var history = await client.CallToolAsync("update.history", new Dictionary<string, object?> { ["limit"] = 20 });
        Assert.NotEqual(true, history.IsError);

        Assert.Equal(2, host.Updater.CheckCalls);
        Assert.Equal(1, host.Updater.DownloadCalls);
        Assert.Equal(1, host.Updater.InstallCalls);
        Assert.True(host.Clients.GetClient("agent")!.LastUsedAtUtc.HasValue);
        Assert.Contains(host.Clients.GetAuditEvents(), e => e.Endpoint == "/mcp/tools/update.status" && e.Outcome == "allowed");
        Assert.Contains(host.Clients.GetAuditEvents(), e => e.Endpoint == "/mcp/tools/update.apply" && e.Outcome == "allowed");
    }

    [Fact]
    public async Task McpCheck_WhenReleaseSourceAnswerIsCorrupt_ReturnsStableUpdateFailureWithoutSecurityBypass()
    {
        using var host = UpdateApiTestHost.Create(updater =>
        {
            updater.CheckResultFactory = () => new AutoUpdateResult(
                AutoUpdateOutcome.Failed,
                AutoUpdateState.Failed,
                AutoUpdateResultCode.Failed,
                "checksum mismatch",
                new AutoUpdateError(AutoUpdateErrorCode.HashMismatch, "checksum mismatch", null, null));
        });
        var provisioned = host.Clients.CreateClient("agent", [ClientScopes.UpdateControl]);
        using var http = host.Factory.CreateClient();
        await using var client = await CreateMcpClient(http, provisioned.Token);

        var result = await client.CallToolAsync("update.check", new Dictionary<string, object?>());

        Assert.NotEqual(true, result.IsError);
        var serialized = JsonSerializer.Serialize(result);
        Assert.Contains("UPSTREAM_HASHMISMATCH", serialized);
        Assert.DoesNotContain(provisioned.Token, serialized);
        Assert.Contains(host.Clients.GetAuditEvents(), e => e.Endpoint == "/mcp/tools/update.check" && e.Outcome == "allowed");
    }

    [Fact]
    public async Task ParallelHttpAndMcpUpdateTriggers_UseSingleContinuousUpdateExecution()
    {
        var installStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseInstall = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var host = UpdateApiTestHost.Create(updater =>
        {
            updater.InstallHandler = async _ =>
            {
                installStarted.SetResult();
                await releaseInstall.Task;
                return new AutoUpdateResult(AutoUpdateOutcome.Success, AutoUpdateState.Success, AutoUpdateResultCode.Success, "done", null);
            };
        });
        var provisioned = host.Clients.CreateClient("agent", [ClientScopes.UpdateControl]);
        using var http = host.Factory.CreateClient();
        await using var mcp = await CreateMcpClient(http, provisioned.Token);

        var httpTask = PostHttpApply(http, provisioned.Token);
        await installStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var mcpResult = await mcp.CallToolAsync("update.apply", new Dictionary<string, object?> { ["confirmDowntime"] = true });
        releaseInstall.SetResult();
        var httpResponse = await httpTask.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(HttpStatusCode.OK, httpResponse.StatusCode);
        Assert.NotEqual(true, mcpResult.IsError);
        Assert.Equal(1, host.Updater.InstallCalls);
        var audit = host.Clients.GetAuditEvents();
        Assert.Contains(audit, e => e.Surface == "http" && e.Outcome == "allowed");
        Assert.Contains(audit, e => e.Surface == "mcp" && e.Outcome == "allowed");
    }

    [Fact]
    public async Task McpEndpoint_RejectsTokenShapedToolNameWithNewline_WithoutEchoInResponseLogsOrAudit()
    {
        using var host = UpdateApiTestHost.Create();
        var provisioned = host.Clients.CreateClient("agent", [ClientScopes.UpdateControl]);
        using var http = host.Factory.CreateClient();
        var injected = provisioned.Token + "\nFORGED-LOG-LINE";

        var body = JsonSerializer.Serialize(new
        {
            jsonrpc = "2.0",
            id = 1,
            method = "tools/call",
            @params = new { name = injected, arguments = new { } },
        });
        var response = await PostRawMcp(http, provisioned.Token, body);
        var responseBody = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(McpJsonRpcGuard.CanonicalRejectionBody, responseBody);
        Assert.DoesNotContain(provisioned.Token, responseBody);
        Assert.DoesNotContain("FORGED-LOG-LINE", responseBody);

        var audit = host.Clients.GetAuditEvents();
        Assert.Contains(audit, e => e is { Surface: "mcp", Endpoint: "/mcp/tools/unknown", ClientName: "agent" });
        Assert.DoesNotContain(provisioned.Token, JsonSerializer.Serialize(audit));
        Assert.DoesNotContain("FORGED-LOG-LINE", JsonSerializer.Serialize(audit));

        AssertNoLogLeak(host, provisioned.Token);
    }

    [Fact]
    public async Task McpEndpoint_RejectsUnknownTokenShapedMethod_WithoutEchoInResponseLogsOrAudit()
    {
        using var host = UpdateApiTestHost.Create();
        var provisioned = host.Clients.CreateClient("agent", [ClientScopes.UpdateControl]);
        using var http = host.Factory.CreateClient();
        var injected = "rpc." + provisioned.Token + "\nFORGED-LOG-LINE";

        var body = JsonSerializer.Serialize(new { jsonrpc = "2.0", id = 7, method = injected });
        var response = await PostRawMcp(http, provisioned.Token, body);
        var responseBody = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(McpJsonRpcGuard.CanonicalRejectionBody, responseBody);
        Assert.DoesNotContain(provisioned.Token, responseBody);

        var audit = host.Clients.GetAuditEvents();
        Assert.Contains(audit, e => e is { Surface: "mcp", Endpoint: "/mcp/unknown-method", ClientName: "agent" });
        Assert.DoesNotContain(provisioned.Token, JsonSerializer.Serialize(audit));

        AssertNoLogLeak(host, provisioned.Token);
    }

    [Fact]
    public async Task McpEndpoint_RejectsInjectionShapedToolArguments_WithoutEchoInResponseLogsOrAudit()
    {
        using var host = UpdateApiTestHost.Create();
        var provisioned = host.Clients.CreateClient("agent", [ClientScopes.UpdateControl]);
        using var http = host.Factory.CreateClient();

        // Probe A: attacker-controlled argument NAME on a schema-valid tool.
        var bodyA = JsonSerializer.Serialize(new
        {
            jsonrpc = "2.0",
            id = 1,
            method = "tools/call",
            @params = new { name = "update.history", arguments = new Dictionary<string, object?> { [provisioned.Token + "\nFORGED-LOG-LINE"] = 5 } },
        });
        // Probe B: typed parameter violated with a token-shaped string value.
        var bodyB = JsonSerializer.Serialize(new
        {
            jsonrpc = "2.0",
            id = 2,
            method = "tools/call",
            @params = new { name = "update.history", arguments = new Dictionary<string, object?> { ["limit"] = provisioned.Token } },
        });

        foreach (var body in new[] { bodyA, bodyB })
        {
            var response = await PostRawMcp(http, provisioned.Token, body);
            var responseBody = await response.Content.ReadAsStringAsync();
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(McpJsonRpcGuard.CanonicalRejectionBody, responseBody);
            Assert.DoesNotContain(provisioned.Token, responseBody);
        }

        Assert.DoesNotContain(provisioned.Token, JsonSerializer.Serialize(host.Clients.GetAuditEvents()));
        AssertNoLogLeak(host, provisioned.Token);
    }

    [Fact]
    public async Task McpEndpoint_RejectsOversizedEnvelope_WithoutEchoInResponseLogsOrAudit()
    {
        using var host = UpdateApiTestHost.Create();
        var provisioned = host.Clients.CreateClient("agent", [ClientScopes.UpdateControl]);
        using var http = host.Factory.CreateClient();

        var padding = new string('A', 70 * 1024);
        var body = JsonSerializer.Serialize(new
        {
            jsonrpc = "2.0",
            id = 1,
            method = "tools/list",
            @params = new { padding, marker = provisioned.Token },
        });
        Assert.True(body.Length > 64 * 1024);

        var response = await PostRawMcp(http, provisioned.Token, body);
        var responseBody = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(McpJsonRpcGuard.CanonicalRejectionBody, responseBody);
        Assert.DoesNotContain(provisioned.Token, responseBody);

        var audit = host.Clients.GetAuditEvents();
        Assert.Contains(audit, e => e is { Surface: "mcp", Endpoint: "/mcp/oversized-json-rpc", ClientName: "agent" });
        Assert.DoesNotContain(provisioned.Token, JsonSerializer.Serialize(audit));

        AssertNoLogLeak(host, provisioned.Token);
    }

    [Fact]
    public async Task McpEndpoint_InitializeWithTokenInCapabilities_LeavesNoEchoInResponseOrLogs()
    {
        using var host = UpdateApiTestHost.Create();
        var provisioned = host.Clients.CreateClient("agent", [ClientScopes.UpdateControl]);
        using var http = host.Factory.CreateClient();

        var body = JsonSerializer.Serialize(new
        {
            jsonrpc = "2.0",
            id = 1,
            method = "initialize",
            @params = new
            {
                protocolVersion = "2025-03-26",
                capabilities = new { experimental = new { x = provisioned.Token } },
                clientInfo = new { name = "probe-client", version = "1.0" },
            },
        });
        var response = await PostRawMcp(http, provisioned.Token, body);
        var responseBody = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain(provisioned.Token, responseBody);
        AssertNoLogLeak(host, provisioned.Token);
    }

    [Fact]
    public async Task McpEndpoint_InitializeWithTokenInClientInfo_LeavesNoEchoInResponseOrLogs()
    {
        using var host = UpdateApiTestHost.Create();
        var provisioned = host.Clients.CreateClient("agent", [ClientScopes.UpdateControl]);
        using var http = host.Factory.CreateClient();

        var body = JsonSerializer.Serialize(new
        {
            jsonrpc = "2.0",
            id = 1,
            method = "initialize",
            @params = new
            {
                protocolVersion = "2025-03-26",
                capabilities = new { },
                clientInfo = new { name = provisioned.Token, version = "1.0" },
            },
        });
        var response = await PostRawMcp(http, provisioned.Token, body);
        var responseBody = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain(provisioned.Token, responseBody);
        AssertNoLogLeak(host, provisioned.Token);
    }

    [Fact]
    public async Task McpEndpoint_RejectsUnsupportedTokenProtocolVersion_WithoutEchoInResponseLogsOrAudit()
    {
        using var host = UpdateApiTestHost.Create();
        var provisioned = host.Clients.CreateClient("agent", [ClientScopes.UpdateControl]);
        using var http = host.Factory.CreateClient();

        var body = JsonSerializer.Serialize(new
        {
            jsonrpc = "2.0",
            id = 1,
            method = "initialize",
            @params = new
            {
                protocolVersion = provisioned.Token,
                capabilities = new { },
                clientInfo = new { name = "probe-client", version = "1.0" },
            },
        });
        var response = await PostRawMcp(http, provisioned.Token, body);
        var responseBody = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(McpJsonRpcGuard.CanonicalRejectionBody, responseBody);
        Assert.DoesNotContain(provisioned.Token, responseBody);
        Assert.Contains(host.Clients.GetAuditEvents(), e => e is { Surface: "mcp", Endpoint: "/mcp/initialize", ClientName: "agent" });
        Assert.DoesNotContain(provisioned.Token, JsonSerializer.Serialize(host.Clients.GetAuditEvents()));
        AssertNoLogLeak(host, provisioned.Token);
    }

    [Fact]
    public async Task McpEndpoint_AcceptsExactlySdkSupportedInitializeProtocolVersions()
    {
        using var host = UpdateApiTestHost.Create();
        var provisioned = host.Clients.CreateClient("agent", [ClientScopes.UpdateControl]);
        using var http = host.Factory.CreateClient();

        foreach (var version in new[] { "2024-11-05", "2025-03-26", "2025-06-18", "2025-11-25" })
        {
            var body = JsonSerializer.Serialize(new
            {
                jsonrpc = "2.0",
                id = 1,
                method = "initialize",
                @params = new
                {
                    protocolVersion = version,
                    capabilities = new { },
                    clientInfo = new { name = "probe-client", version = "1.0" },
                },
            });
            var response = await PostRawMcp(http, provisioned.Token, body);
            var responseBody = await response.Content.ReadAsStringAsync();
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            // HTTP 200 alone is not sufficient for MCP: the SDK reports unsupported protocol versions as
            // JSON-RPC errors inside a successful transport response. A result object proves negotiation.
            Assert.Contains("\"result\"", responseBody, StringComparison.Ordinal);
            Assert.DoesNotContain("\"error\"", responseBody, StringComparison.Ordinal);
        }

        var unsupported = JsonSerializer.Serialize(new
        {
            jsonrpc = "2.0",
            id = 2,
            method = "initialize",
            @params = new
            {
                protocolVersion = "2026-07-28",
                capabilities = new { },
                clientInfo = new { name = "probe-client", version = "1.0" },
            },
        });
        var rejected = await PostRawMcp(http, provisioned.Token, unsupported);
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        Assert.Equal(McpJsonRpcGuard.CanonicalRejectionBody, await rejected.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task McpEndpoint_RejectsTokenShapedAndNonAsciiStringIds_WithoutEchoInResponseOrLogs()
    {
        using var host = UpdateApiTestHost.Create();
        var provisioned = host.Clients.CreateClient("agent", [ClientScopes.UpdateControl]);
        using var http = host.Factory.CreateClient();

        var tokenId = JsonSerializer.Serialize(new { jsonrpc = "2.0", id = provisioned.Token, method = "ping" });
        var tokenResponse = await PostRawMcp(http, provisioned.Token, tokenId);
        var tokenResponseBody = await tokenResponse.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.BadRequest, tokenResponse.StatusCode);
        Assert.Equal(McpJsonRpcGuard.CanonicalRejectionBody, tokenResponseBody);
        Assert.DoesNotContain(provisioned.Token, tokenResponseBody);

        foreach (var unicodeId in new[] { "\u2028", "\u2029", "\u0085", "\u009F", "\u202E" })
        {
            var body = JsonSerializer.Serialize(new { jsonrpc = "2.0", id = unicodeId, method = "ping" });
            var response = await PostRawMcp(http, provisioned.Token, body);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(McpJsonRpcGuard.CanonicalRejectionBody, await response.Content.ReadAsStringAsync());
        }

        // String ids remain protocol-compatible when they are short, ASCII-printable and non-token-shaped.
        var validId = "corr-abc-123";
        var valid = await PostRawMcp(http, provisioned.Token, JsonSerializer.Serialize(new { jsonrpc = "2.0", id = validId, method = "ping" }));
        var validBody = await valid.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, valid.StatusCode);
        Assert.Contains(validId, validBody);

        Assert.DoesNotContain(provisioned.Token, JsonSerializer.Serialize(host.Clients.GetAuditEvents()));
        AssertNoLogLeak(host, provisioned.Token);
    }

    [Fact]
    public async Task McpEndpoint_EnforcesMcpIdPresenceRules()
    {
        using var host = UpdateApiTestHost.Create();
        var provisioned = host.Clients.CreateClient("agent", [ClientScopes.UpdateControl]);
        using var http = host.Factory.CreateClient();

        foreach (var body in new[]
        {
            "{\"jsonrpc\":\"2.0\",\"method\":\"ping\"}",
            "{\"jsonrpc\":\"2.0\",\"id\":null,\"method\":\"ping\"}",
            "{\"jsonrpc\":\"2.0\",\"id\":null,\"method\":\"notifications/initialized\"}",
        })
        {
            var response = await PostRawMcp(http, provisioned.Token, body);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(McpJsonRpcGuard.CanonicalRejectionBody, await response.Content.ReadAsStringAsync());
        }

        var notification = await PostRawMcp(http, provisioned.Token, "{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}");
        Assert.NotEqual(HttpStatusCode.BadRequest, notification.StatusCode);
        Assert.NotEqual(McpJsonRpcGuard.CanonicalRejectionBody, await notification.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task McpEndpoint_RejectsDuplicateKeysAndCaseVariantInitializeSchema_Without500OrEcho()
    {
        using var host = UpdateApiTestHost.Create();
        var provisioned = host.Clients.CreateClient("agent", [ClientScopes.UpdateControl]);
        using var http = host.Factory.CreateClient();

        var duplicateMethod = """
            {"jsonrpc":"2.0","id":1,"method":"unknown-method","method":"ping"}
            """;
        var duplicateClientInfo = """
            {"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-03-26","capabilities":{},"clientInfo":{"name":"__TOKEN__","version":"1"},"clientInfo":{"name":"probe","version":"1"}}}
            """.Replace("__TOKEN__", provisioned.Token, StringComparison.Ordinal);
        var duplicateCapabilities = """
            {"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-03-26","capabilities":{"experimental":{"x":"__TOKEN__"}},"capabilities":{},"clientInfo":{"name":"probe","version":"1"}}}
            """.Replace("__TOKEN__", provisioned.Token, StringComparison.Ordinal);
        var uppercaseClientInfo = """
            {"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-03-26","capabilities":{},"ClientInfo":{"name":"__TOKEN__","version":"1"}}}
            """.Replace("__TOKEN__", provisioned.Token, StringComparison.Ordinal);

        foreach (var body in new[] { duplicateMethod, duplicateClientInfo, duplicateCapabilities, uppercaseClientInfo })
        {
            var response = await PostRawMcp(http, provisioned.Token, body);
            var responseBody = await response.Content.ReadAsStringAsync();
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(McpJsonRpcGuard.CanonicalRejectionBody, responseBody);
            Assert.DoesNotContain(provisioned.Token, responseBody);
        }

        Assert.DoesNotContain(provisioned.Token, JsonSerializer.Serialize(host.Clients.GetAuditEvents()));
        AssertNoLogLeak(host, provisioned.Token);
    }

    [Fact]
    public async Task McpEndpoint_RejectsFreeformExtensionFieldsAcrossTheWholeSchema_WithoutEcho()
    {
        using var host = UpdateApiTestHost.Create();
        var provisioned = host.Clients.CreateClient("agent", [ClientScopes.UpdateControl]);
        using var http = host.Factory.CreateClient();

        var rootExtension = JsonSerializer.Serialize(new
        {
            jsonrpc = "2.0",
            id = 1,
            method = "ping",
            extension = provisioned.Token,
        });
        var initializeMeta = """
            {"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-03-26","capabilities":{},"clientInfo":{"name":"probe","version":"1"},"_meta":{"token":"__TOKEN__"}}}
            """.Replace("__TOKEN__", provisioned.Token, StringComparison.Ordinal);
        var toolMeta = """
            {"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"update.status","arguments":{},"_meta":{"token":"__TOKEN__"}}}
            """.Replace("__TOKEN__", provisioned.Token, StringComparison.Ordinal);

        foreach (var body in new[] { rootExtension, initializeMeta, toolMeta })
        {
            var response = await PostRawMcp(http, provisioned.Token, body);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(McpJsonRpcGuard.CanonicalRejectionBody, await response.Content.ReadAsStringAsync());
        }

        Assert.DoesNotContain(provisioned.Token, JsonSerializer.Serialize(host.Clients.GetAuditEvents()));
        AssertNoLogLeak(host, provisioned.Token);
    }

    [Fact]
    public async Task McpEndpoint_ValidatesAndCanonicalizesTransportHeaders_WithoutEcho()
    {
        using var host = UpdateApiTestHost.Create();
        var provisioned = host.Clients.CreateClient("agent", [ClientScopes.UpdateControl]);
        using var http = host.Factory.CreateClient();
        var ping = JsonSerializer.Serialize(new { jsonrpc = "2.0", id = 1, method = "ping" });

        foreach (var headerName in new[] { "MCP-Protocol-Version", "Mcp-Session-Id", "Last-Event-ID" })
        {
            var response = await PostRawMcp(http, provisioned.Token, ping, request => request.Headers.TryAddWithoutValidation(headerName, provisioned.Token));
            var responseBody = await response.Content.ReadAsStringAsync();
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(McpJsonRpcGuard.CanonicalRejectionBody, responseBody);
            Assert.DoesNotContain(provisioned.Token, responseBody);
        }

        // 2026 routing headers are meaningless for the deliberately stateless pre-2026 transport. They are
        // stripped before dispatch, so even a token-shaped value cannot become an SDK echo or log channel.
        var stripped = await PostRawMcp(http, provisioned.Token, ping, request =>
        {
            request.Headers.TryAddWithoutValidation("Mcp-Method", provisioned.Token);
            request.Headers.TryAddWithoutValidation("Mcp-Name", provisioned.Token);
            request.Headers.TryAddWithoutValidation("Mcp-Param-x", provisioned.Token);
        });
        Assert.Equal(HttpStatusCode.OK, stripped.StatusCode);
        Assert.DoesNotContain(provisioned.Token, await stripped.Content.ReadAsStringAsync());

        var badContentType = await PostRawMcp(http, provisioned.Token, ping, request =>
            request.Content!.Headers.ContentType = System.Net.Http.Headers.MediaTypeHeaderValue.Parse("application/json; charset=utf-8; x=" + provisioned.Token));
        Assert.Equal(HttpStatusCode.BadRequest, badContentType.StatusCode);
        Assert.Equal(McpJsonRpcGuard.CanonicalRejectionBody, await badContentType.Content.ReadAsStringAsync());

        Assert.DoesNotContain(provisioned.Token, JsonSerializer.Serialize(host.Clients.GetAuditEvents()));
        AssertNoLogLeak(host, provisioned.Token);
    }

    [Fact]
    public async Task McpEndpoint_InitializeProtocolHeaderMustMatchBodyConstant()
    {
        using var host = UpdateApiTestHost.Create();
        var provisioned = host.Clients.CreateClient("agent", [ClientScopes.UpdateControl]);
        using var http = host.Factory.CreateClient();

        string BuildInitialize(string version) => JsonSerializer.Serialize(new
        {
            jsonrpc = "2.0",
            id = 1,
            method = "initialize",
            @params = new
            {
                protocolVersion = version,
                capabilities = new { },
                clientInfo = new { name = "probe-client", version = "1.0" },
            },
        });

        var matching = await PostRawMcp(http, provisioned.Token, BuildInitialize("2025-03-26"), request =>
            request.Headers.TryAddWithoutValidation("MCP-Protocol-Version", "2025-03-26"));
        Assert.Equal(HttpStatusCode.OK, matching.StatusCode);

        var mismatch = await PostRawMcp(http, provisioned.Token, BuildInitialize("2025-03-26"), request =>
            request.Headers.TryAddWithoutValidation("MCP-Protocol-Version", "2025-11-25"));
        Assert.Equal(HttpStatusCode.BadRequest, mismatch.StatusCode);
        Assert.Equal(McpJsonRpcGuard.CanonicalRejectionBody, await mismatch.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task McpEndpoint_ValidSessionAfterRejections_StillWorks()
    {
        using var host = UpdateApiTestHost.Create();
        var provisioned = host.Clients.CreateClient("agent", [ClientScopes.UpdateControl]);
        using var http = host.Factory.CreateClient();

        var rejected = await PostRawMcp(http, provisioned.Token, JsonSerializer.Serialize(new { jsonrpc = "2.0", id = 1, method = "resources/list" }));
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);

        await using var client = await CreateMcpClient(http, provisioned.Token);
        var status = await client.CallToolAsync("update.status", new Dictionary<string, object?>());
        Assert.NotEqual(true, status.IsError);
    }

    [Fact]
    public async Task McpAndHttp_HistoryLimitValidation_ShareTheSameErrorSemantics()
    {
        using var host = UpdateApiTestHost.Create();
        var provisioned = host.Clients.CreateClient("agent", [ClientScopes.UpdateControl]);
        using var http = host.Factory.CreateClient();
        await using var client = await CreateMcpClient(http, provisioned.Token);

        foreach (var limit in new[] { 0, 201, -5 })
        {
            var mcpResult = await client.CallToolAsync("update.history", new Dictionary<string, object?> { ["limit"] = limit });
            Assert.Equal(true, mcpResult.IsError);
            Assert.Contains("INVALID_HISTORY_LIMIT", JsonSerializer.Serialize(mcpResult));

            using var request = new HttpRequestMessage(HttpMethod.Get, "/api/update/history?limit=" + limit);
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", provisioned.Token);
            var httpResponse = await http.SendAsync(request);
            Assert.Equal(HttpStatusCode.BadRequest, httpResponse.StatusCode);
            Assert.Contains("INVALID_HISTORY_LIMIT", await httpResponse.Content.ReadAsStringAsync());
        }

        var validResult = await client.CallToolAsync("update.history", new Dictionary<string, object?> { ["limit"] = 20 });
        Assert.NotEqual(true, validResult.IsError);
    }

    [Fact]
    public async Task McpAndHttp_DowntimeConfirmation_ShareTheSameErrorSemantics()
    {
        using var host = UpdateApiTestHost.Create();
        var provisioned = host.Clients.CreateClient("agent", [ClientScopes.UpdateControl]);
        using var http = host.Factory.CreateClient();
        await using var client = await CreateMcpClient(http, provisioned.Token);

        var mcpResult = await client.CallToolAsync("update.apply", new Dictionary<string, object?> { ["confirmDowntime"] = false });
        Assert.Equal(true, mcpResult.IsError);
        Assert.Contains("DOWNTIME_CONFIRMATION_REQUIRED", JsonSerializer.Serialize(mcpResult));

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/update/apply");
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", provisioned.Token);
        request.Content = JsonContent.Create(new { confirmDowntime = false });
        var httpResponse = await http.SendAsync(request);
        Assert.Equal(HttpStatusCode.BadRequest, httpResponse.StatusCode);
        Assert.Contains("DOWNTIME_CONFIRMATION_REQUIRED", await httpResponse.Content.ReadAsStringAsync());

        Assert.Equal(0, host.Updater.InstallCalls);
    }

    private static void AssertNoLogLeak(UpdateApiTestHost host, string token)
    {
        var logs = host.Logs.Snapshot();
        // Non-vacuous: the pipeline really captured server logs.
        Assert.NotEmpty(logs);
        var tokenLeaks = logs.Where(entry => entry.Contains(token, StringComparison.Ordinal)).ToArray();
        var forgedLeaks = logs.Where(entry => entry.Contains("FORGED-LOG-LINE", StringComparison.Ordinal)).ToArray();
        Assert.True(tokenLeaks.Length == 0, "token log leak: " + string.Join(" || ", tokenLeaks));
        Assert.True(forgedLeaks.Length == 0, "forged log leak: " + string.Join(" || ", forgedLeaks));
    }

    private static async Task<HttpResponseMessage> PostRawMcp(HttpClient http, string token, string jsonBody, Action<HttpRequestMessage>? customize = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp");
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");
        request.Content = new StringContent(jsonBody, System.Text.Encoding.UTF8, "application/json");
        customize?.Invoke(request);
        return await http.SendAsync(request);
    }

    private static async Task<McpClient> CreateMcpClient(HttpClient http, string token)
    {
        var transport = new HttpClientTransport(
            new HttpClientTransportOptions
            {
                Endpoint = new Uri(http.BaseAddress!, "/mcp"),
                AdditionalHeaders = new Dictionary<string, string>
                {
                    ["Authorization"] = $"Bearer {token}",
                },
            },
            http);
        return await McpClient.CreateAsync(transport);
    }

    private static async Task<HttpResponseMessage> PostHttpApply(HttpClient http, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/update/apply");
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        request.Content = JsonContent.Create(new { confirmDowntime = true });
        return await http.SendAsync(request);
    }
}
