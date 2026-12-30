using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Fondslupe.Web.Security;
using Fondslupe.Web.Updating;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using msTools.Updater;

namespace Fondslupe.Tests.Security;

[Collection("UpdateApiHost")]
public sealed class ProtectedUpdateApiTests
{
    [Fact]
    public async Task UpdateApi_EnforcesTokenScopeRevocationAndRotationUniformly()
    {
        using var host = UpdateApiTestHost.Create();
        var provisioned = host.Clients.CreateClient("agent", [ClientScopes.UpdateControl]);
        using var http = host.Factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync("/api/update/status")).StatusCode);
        using (var wrong = new HttpRequestMessage(HttpMethod.Get, "/api/update/status"))
        {
            wrong.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", ClientTokenService.GenerateToken());
            Assert.Equal(HttpStatusCode.Unauthorized, (await http.SendAsync(wrong)).StatusCode);
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/update/status");
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", provisioned.Token);
        var allowed = await http.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);

        var rotated = host.Clients.RotateClient("agent");
        using var oldRequest = new HttpRequestMessage(HttpMethod.Get, "/api/update/status");
        oldRequest.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", provisioned.Token);
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.SendAsync(oldRequest)).StatusCode);

        host.Clients.RevokeClient("agent");
        using var revokedRequest = new HttpRequestMessage(HttpMethod.Get, "/api/update/status");
        revokedRequest.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", rotated.Token);
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.SendAsync(revokedRequest)).StatusCode);

        var audit = host.Clients.GetAuditEvents();
        Assert.Contains(audit, e => e is { Surface: "http", Endpoint: "/api/update/status", Outcome: "allowed" });
        Assert.Contains(audit, e => e is { Surface: "http", Endpoint: "/api/update/status", Outcome: "denied", Reason: "CLIENT_REVOKED" });
        Assert.DoesNotContain(provisioned.Token, JsonSerializer.Serialize(audit));
        Assert.DoesNotContain(rotated.Token, JsonSerializer.Serialize(audit));
    }

    [Fact]
    public async Task UpdateApi_RejectsClientWithoutUpdateScope_AndAdminDoesNotImplyUpdateControl()
    {
        using var host = UpdateApiTestHost.Create();
        var admin = host.Clients.CreateClient("admin", [ClientScopes.Admin]);
        using var http = host.Factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/update/status");
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", admin.Token);

        var response = await http.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("CLIENT_SCOPE_FORBIDDEN", payload.GetProperty("error").GetString());
    }

    [Fact]
    public async Task UpdateApi_EnforcesIpRulesAgainstImmediateRemoteIp_AndRuleChangesWorkWithoutRotation()
    {
        using var host = UpdateApiTestHost.Create();
        var provisioned = host.Clients.CreateClient("agent", [ClientScopes.UpdateControl], ["192.0.2.10"]);
        using var http = host.Factory.CreateClient();

        var denied = await SendGet(http, provisioned.Token, "/api/update/status");
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);

        host.Clients.SetIpRules("agent", [], ["192.0.2.10"]);
        var allowed = await SendGet(http, provisioned.Token, "/api/update/status");
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
    }

    [Fact]
    public async Task UpdateApi_StatusCheckApplyAndHistory_MapToOrchestrationWithoutOwningUpdateLogic()
    {
        using var host = UpdateApiTestHost.Create();
        var provisioned = host.Clients.CreateClient("agent", [ClientScopes.UpdateControl]);
        using var http = host.Factory.CreateClient();

        var status = await SendGet(http, provisioned.Token, "/api/update/status");
        Assert.Equal(HttpStatusCode.OK, status.StatusCode);
        var statusJson = JsonDocument.Parse(await status.Content.ReadAsStringAsync()).RootElement;
        Assert.True(statusJson.TryGetProperty("state", out _));

        var check = await SendPost(http, provisioned.Token, "/api/update/check", null);
        Assert.Equal(HttpStatusCode.OK, check.StatusCode);
        Assert.Equal(1, host.Updater.CheckCalls);

        var unconfirmed = await SendPost(http, provisioned.Token, "/api/update/apply", new { confirmDowntime = false });
        Assert.Equal(HttpStatusCode.BadRequest, unconfirmed.StatusCode);
        Assert.Equal(0, host.Updater.InstallCalls);

        var apply = await SendPost(http, provisioned.Token, "/api/update/apply", new { confirmDowntime = true });
        Assert.Equal(HttpStatusCode.OK, apply.StatusCode);
        Assert.Equal(1, host.Updater.InstallCalls);
        Assert.Equal(1, host.Updater.DownloadCalls);

        var history = await SendGet(http, provisioned.Token, "/api/update/history?limit=20");
        Assert.Equal(HttpStatusCode.OK, history.StatusCode);
        var historyJson = JsonDocument.Parse(await history.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(JsonValueKind.Array, historyJson.ValueKind);
        Assert.Contains(historyJson.EnumerateArray(), entry => entry.GetProperty("operation").GetString() == "Backup");
    }

    [Fact]
    public async Task ParallelHttpUpdateTriggers_UseExistingSingleExecutionLock()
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

        var first = SendPost(http, provisioned.Token, "/api/update/apply", new { confirmDowntime = true });
        await installStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var second = await SendPost(http, provisioned.Token, "/api/update/apply", new { confirmDowntime = true });
        releaseInstall.SetResult();
        var firstResponse = await first.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        var secondJson = JsonDocument.Parse(await second.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("UPDATE_LOCK_ACTIVE", secondJson.GetProperty("applicationErrorCode").GetString());
        Assert.Equal(1, host.Updater.InstallCalls);
    }

    private static async Task<HttpResponseMessage> SendGet(HttpClient http, string token, string path)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        return await http.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> SendPost(HttpClient http, string token, string path, object? body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return await http.SendAsync(request);
    }

}
