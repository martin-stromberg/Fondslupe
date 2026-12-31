using System.Net;
using System.Text.Json;
using Fondslupe.Web.Updating;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using msTools.Updater;

namespace Fondslupe.Tests.Host;

public sealed class HealthEndpointTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public HealthEndpointTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Fondslupe:DataDirectory"] = Path.Combine(Path.GetTempPath(), "fondslupe-tests", Guid.NewGuid().ToString("N")),
                });
            });
        });
    }

    [Fact]
    public async Task Health_Responds200_WithoutAuthentication()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Health_ReturnsExpectedJsonContract()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/health");
        var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

        Assert.Equal("ok", payload.GetProperty("status").GetString());
        Assert.Equal("ok", payload.GetProperty("database").GetString());
        Assert.True(payload.TryGetProperty("version", out _));
        Assert.True(payload.TryGetProperty("commitSha", out _));
        Assert.True(payload.TryGetProperty("utcNow", out _));
    }

    [Fact]
    public async Task Health_DoesNotLeakInfrastructureDetails()
    {
        using var client = _factory.CreateClient();

        var body = await (await client.GetAsync("/health")).Content.ReadAsStringAsync();

        Assert.DoesNotContain(":\\", body);
        Assert.DoesNotContain("localhost:", body);
    }
    [Fact]
    public void UpdateInfrastructure_UsesRollbackAwareScriptGeneratorAtMsToolsSeam()
    {
        using var client = _factory.CreateClient();

        var generator = _factory.Services.GetRequiredService<IAutoUpdateScriptGenerator>();

        Assert.IsType<RollbackAwareUpdateScriptGenerator>(generator);
    }

}
