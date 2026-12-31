using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Fondslupe.Web.Security;
using ModelContextProtocol.Client;

namespace Fondslupe.Tests.Security;

[Collection("UpdateApiHost")]
public sealed class ClientProvisionedUpdateEndToEndTests
{
    [Fact]
    public async Task CliProvisionedClient_DrivesHttpAndMcpUpdateFlow_WithConsistentAuditAndNoPlaintextToken()
    {
        using var host = UpdateApiTestHost.Create(useFixtureReleaseSource: true);
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var exitCode = await ClientCommandLineRunner.RunAsync(
            ["clients", "create", "--name", "agent-e2e", "--scopes", "update:control", "--data-directory", host.DataDirectory],
            stdout,
            stderr,
            contentRoot: Directory.GetCurrentDirectory());
        Assert.Equal(0, exitCode);
        var token = JsonDocument.Parse(stdout.ToString()).RootElement.GetProperty("token").GetString()!;
        using var http = host.Factory.CreateClient();

        using (var statusRequest = new HttpRequestMessage(HttpMethod.Get, "/api/update/status"))
        {
            statusRequest.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
            Assert.Equal(HttpStatusCode.OK, (await http.SendAsync(statusRequest)).StatusCode);
        }

        using (var checkRequest = new HttpRequestMessage(HttpMethod.Post, "/api/update/check"))
        {
            checkRequest.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
            Assert.Equal(HttpStatusCode.OK, (await http.SendAsync(checkRequest)).StatusCode);
        }

        var transport = new HttpClientTransport(
            new HttpClientTransportOptions
            {
                Endpoint = new Uri(http.BaseAddress!, "/mcp"),
                AdditionalHeaders = new Dictionary<string, string> { ["Authorization"] = $"Bearer {token}" },
            },
            http);
        await using var mcp = await McpClient.CreateAsync(transport);
        var tools = await mcp.ListToolsAsync();
        Assert.Equal(
            ["update.apply", "update.check", "update.history", "update.status"],
            tools.Select(tool => tool.Name).OrderBy(name => name, StringComparer.Ordinal).ToArray());
        var mcpStatus = await mcp.CallToolAsync("update.status", new Dictionary<string, object?>());
        Assert.NotEqual(true, mcpStatus.IsError);
        var mcpApply = await mcp.CallToolAsync("update.apply", new Dictionary<string, object?> { ["confirmDowntime"] = true });
        Assert.NotEqual(true, mcpApply.IsError);

        using (var historyRequest = new HttpRequestMessage(HttpMethod.Get, "/api/update/history"))
        {
            historyRequest.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
            var historyResponse = await http.SendAsync(historyRequest);
            Assert.Equal(HttpStatusCode.OK, historyResponse.StatusCode);
            var history = JsonDocument.Parse(await historyResponse.Content.ReadAsStringAsync()).RootElement;
            Assert.Contains(history.EnumerateArray(), entry => entry.GetProperty("trigger").GetString() == "Manual");
            Assert.Contains(history.EnumerateArray(), entry => entry.GetProperty("operation").GetString() == "Check" && entry.GetProperty("state").GetString() == "UpdateAvailable");
            Assert.Contains(history.EnumerateArray(), entry => entry.GetProperty("operation").GetString() == "Download" && entry.GetProperty("state").GetString() == "ReadyToInstall");
            Assert.Contains(history.EnumerateArray(), entry => entry.GetProperty("operation").GetString() == "Backup" && entry.GetProperty("state").GetString() == "BackupCreated");
        }

        var mcpHistory = await mcp.CallToolAsync("update.history", new Dictionary<string, object?> { ["limit"] = 20 });
        Assert.NotEqual(true, mcpHistory.IsError);

        Assert.Contains(Directory.EnumerateFiles(host.WorkspaceDirectory, "*.install-script", SearchOption.AllDirectories), File.Exists);

        var rotateStdout = new StringWriter();
        var rotateStderr = new StringWriter();
        var rotateExit = await ClientCommandLineRunner.RunAsync(
            ["clients", "rotate", "--name", "agent-e2e", "--data-directory", host.DataDirectory],
            rotateStdout,
            rotateStderr,
            contentRoot: Directory.GetCurrentDirectory());
        Assert.Equal(0, rotateExit);
        var rotatedToken = JsonDocument.Parse(rotateStdout.ToString()).RootElement.GetProperty("token").GetString()!;
        using (var oldTokenRequest = new HttpRequestMessage(HttpMethod.Get, "/api/update/status"))
        {
            oldTokenRequest.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
            Assert.Equal(HttpStatusCode.Unauthorized, (await http.SendAsync(oldTokenRequest)).StatusCode);
        }

        using (var rotatedTokenRequest = new HttpRequestMessage(HttpMethod.Get, "/api/update/status"))
        {
            rotatedTokenRequest.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", rotatedToken);
            Assert.Equal(HttpStatusCode.OK, (await http.SendAsync(rotatedTokenRequest)).StatusCode);
        }

        var audit = host.Clients.GetAuditEvents();
        Assert.Contains(audit, e => e.Surface == "cli" && e.Endpoint == "clients.create");
        Assert.Contains(audit, e => e.Surface == "cli" && e.Endpoint == "clients.rotate");
        Assert.Contains(audit, e => e.Surface == "http" && e.Endpoint == "/api/update/status" && e.Outcome == "allowed");
        Assert.Contains(audit, e => e.Surface == "http" && e.Endpoint == "/api/update/check" && e.Outcome == "allowed");
        Assert.Contains(audit, e => e.Surface == "mcp" && e.Endpoint == "/mcp/tools/update.status" && e.Outcome == "allowed");
        Assert.Contains(audit, e => e.Surface == "mcp" && e.Endpoint == "/mcp/tools/update.apply" && e.Outcome == "allowed");
        Assert.Contains(audit, e => e.ClientName == "agent-e2e" && e.ClientId.HasValue && e.RequiredScope == ClientScopes.UpdateControl);
        Assert.DoesNotContain(audit, e => e.Outcome == "pending");

        var serializedEvidence = JsonSerializer.Serialize(audit) + stdout.ToString() + stderr.ToString() + rotateStdout.ToString() + rotateStderr.ToString();
        Assert.Equal(1, CountOccurrences(serializedEvidence, token));
        Assert.Equal(1, CountOccurrences(serializedEvidence, rotatedToken));
    }

    private static int CountOccurrences(string text, string value)
    {
        var count = 0;
        var index = 0;
        while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += value.Length;
        }

        return count;
    }
}
