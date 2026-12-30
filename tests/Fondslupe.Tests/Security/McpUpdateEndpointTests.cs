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
        Assert.DoesNotContain(logs, entry => entry.Contains(token, StringComparison.Ordinal));
        Assert.DoesNotContain(logs, entry => entry.Contains("FORGED-LOG-LINE", StringComparison.Ordinal));
    }

    private static async Task<HttpResponseMessage> PostRawMcp(HttpClient http, string token, string jsonBody)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp");
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");
        request.Content = new StringContent(jsonBody, System.Text.Encoding.UTF8, "application/json");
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
