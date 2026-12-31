using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Fondslupe.Tests.Security;
using Fondslupe.Web.Holdings;
using Fondslupe.Web.Security;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Fondslupe.Tests.Holdings;

[Collection("UpdateApiHost")]
public sealed class FundApiContractTests
{
    private const string ValidIsin = "IE00B4X9L533";

    [Fact]
    public async Task UnknownValidIsin_IsRegisteredOnceAndReturnsPendingWithoutInventedData()
    {
        var scheduler = new CountingInitialRetrievalScheduler();
        using var host = CreateHost(scheduler);
        Assert.Same(scheduler, host.Factory.Services.GetRequiredService<IFundInitialRetrievalScheduler>());
        scheduler.ScheduleInitialRetrieval(ValidIsin);
        Assert.Equal(1, scheduler.Calls);
        scheduler.Reset();
        var provisioned = host.Clients.CreateClient("reader", [ClientScopes.DataRead]);
        using var http = host.Factory.CreateClient();

        var holdings = await SendGet(http, provisioned.Token, $"/api/funds/{ValidIsin}/holdings");

        Assert.Equal(HttpStatusCode.OK, holdings.StatusCode);
        Assert.Equal("no-store", holdings.Headers.CacheControl?.ToString());
        var json = JsonDocument.Parse(await holdings.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(ValidIsin, json.GetProperty("isin").GetString());
        Assert.Equal("pending", json.GetProperty("state").GetString());
        Assert.Equal("registered-no-retrieval-pipeline", json.GetProperty("reasonCode").GetString());
        Assert.True(json.GetProperty("registered").GetBoolean());
        Assert.Equal(JsonValueKind.Null, json.GetProperty("snapshot").ValueKind);
        Assert.Equal(JsonValueKind.Null, json.GetProperty("positions").ValueKind);
        Assert.False(json.GetProperty("retrieval").GetProperty("issuerRequestTriggered").GetBoolean());
        Assert.False(json.GetProperty("retrieval").GetProperty("backgroundJobQueued").GetBoolean());
        Assert.Equal("disabled-no-retrieval-pipeline", json.GetProperty("retrieval").GetProperty("mode").GetString());
        Assert.False(json.GetProperty("holdingsAvailable").GetBoolean());
        Assert.DoesNotContain("available", json.GetProperty("state").GetString(), StringComparison.OrdinalIgnoreCase);

        var status = await SendGet(http, provisioned.Token, $"/api/funds/{ValidIsin}/status");
        Assert.Equal(HttpStatusCode.OK, status.StatusCode);
        Assert.Equal("no-store", status.Headers.CacheControl?.ToString());
        var statusJson = JsonDocument.Parse(await status.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("pending", statusJson.GetProperty("state").GetString());
        Assert.False(statusJson.GetProperty("holdingsAvailable").GetBoolean());
        Assert.Equal(JsonValueKind.Null, statusJson.GetProperty("latestSnapshot").ValueKind);

        Assert.Equal(1, CountRows(host, "funds"));
        Assert.Equal("pending", ScalarText(host, "SELECT support_state FROM funds WHERE isin = '" + ValidIsin + "'"));
        Assert.Equal(0, CountRows(host, "fund_snapshots"));
        Assert.Equal(0, CountRows(host, "snapshot_positions"));
        Assert.Equal(0, CountRows(host, "snapshot_validation_events"));
        Assert.Equal(0, scheduler.Calls);
    }

    [Fact]
    public async Task RepeatedAndParallelRequests_RegisterExactlyOnceAndReturnConsistentPendingState()
    {
        var scheduler = new CountingInitialRetrievalScheduler();
        using var host = CreateHost(scheduler);
        var provisioned = host.Clients.CreateClient("reader", [ClientScopes.DataRead]);
        using var http = host.Factory.CreateClient();

        const int parallelCount = 16;
        var responses = await Task.WhenAll(Enumerable.Range(0, parallelCount)
            .Select(_ => SendGet(http, provisioned.Token, $"/api/funds/{ValidIsin}/status")));

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        var states = new HashSet<string>();
        foreach (var response in responses)
        {
            var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
            states.Add(json.GetProperty("state").GetString() ?? string.Empty);
            Assert.Equal(ValidIsin, json.GetProperty("isin").GetString());
        }

        var firstRepeat = await SendGet(http, provisioned.Token, $"/api/funds/{ValidIsin}/holdings");
        var secondRepeat = await SendGet(http, provisioned.Token, $"/api/funds/{ValidIsin.ToLowerInvariant()}/holdings");
        Assert.Equal(HttpStatusCode.OK, firstRepeat.StatusCode);
        Assert.Equal(HttpStatusCode.OK, secondRepeat.StatusCode);
        var repeatJson = JsonDocument.Parse(await secondRepeat.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(ValidIsin, repeatJson.GetProperty("isin").GetString());

        Assert.Equal(["pending"], states);
        Assert.Equal(1, CountRows(host, "funds"));
        Assert.Equal(0, scheduler.Calls);
    }

    [Fact]
    public async Task InvalidIsinForms_ReturnDistinctBadRequestWithoutRegistrationOrRetrieval()
    {
        var scheduler = new CountingInitialRetrievalScheduler();
        using var host = CreateHost(scheduler);
        var provisioned = host.Clients.CreateClient("reader", [ClientScopes.DataRead]);
        using var http = host.Factory.CreateClient();
        var invalidValues = new[]
        {
            "IE00B4X9L53",
            "IE00B4X9L5339",
            "1E00B4X9L533",
            "IE00B4X9L53A",
            "IE00B4X9L53-",
            "IE00B4X9L534",
        };

        foreach (var invalid in invalidValues)
        {
            var response = await SendGet(http, provisioned.Token, "/api/funds/" + Uri.EscapeDataString(invalid) + "/holdings");
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var body = await response.Content.ReadAsStringAsync();
            var json = JsonDocument.Parse(body).RootElement;
            Assert.Equal("INVALID_ISIN", json.GetProperty("error").GetString());
            Assert.DoesNotContain("pending", body, StringComparison.OrdinalIgnoreCase);
        }

        var invalidStatus = await SendGet(http, provisioned.Token, $"/api/funds/{ValidIsin[..11]}4/status");
        Assert.Equal(HttpStatusCode.BadRequest, invalidStatus.StatusCode);
        Assert.Equal("INVALID_ISIN", JsonDocument.Parse(await invalidStatus.Content.ReadAsStringAsync()).RootElement.GetProperty("error").GetString());

        Assert.Equal(0, CountRows(host, "funds"));
        Assert.Equal(0, scheduler.Calls);
    }

    [Fact]
    public async Task DataReadScope_IsRequiredAndRevocationIsAuditedUniformly()
    {
        var scheduler = new CountingInitialRetrievalScheduler();
        using var host = CreateHost(scheduler);
        var withoutScope = host.Clients.CreateClient("updater", [ClientScopes.UpdateControl]);
        var reader = host.Clients.CreateClient("reader", [ClientScopes.DataRead]);
        using var http = host.Factory.CreateClient();

        var unauthenticated = await http.GetAsync($"/api/funds/{ValidIsin}/status");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);

        var forbidden = await SendGet(http, withoutScope.Token, $"/api/funds/{ValidIsin}/status");
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        var ipRestricted = host.Clients.CreateClient("ip-restricted", [ClientScopes.DataRead], ["192.0.2.10"]);
        var ipDenied = await SendGet(http, ipRestricted.Token, $"/api/funds/{ValidIsin}/holdings");
        Assert.Equal(HttpStatusCode.Forbidden, ipDenied.StatusCode);
        Assert.Equal("CLIENT_IP_FORBIDDEN", JsonDocument.Parse(await ipDenied.Content.ReadAsStringAsync()).RootElement.GetProperty("error").GetString());
        Assert.Equal(0, CountRows(host, "funds"));

        var holdings = await SendGet(http, reader.Token, $"/api/funds/{ValidIsin}/holdings");
        var status = await SendGet(http, reader.Token, $"/api/funds/{ValidIsin}/status");
        Assert.Equal(HttpStatusCode.OK, holdings.StatusCode);
        Assert.Equal(HttpStatusCode.OK, status.StatusCode);

        host.Clients.RevokeClient("reader");
        var revoked = await SendGet(http, reader.Token, $"/api/funds/{ValidIsin}/status");
        Assert.Equal(HttpStatusCode.Unauthorized, revoked.StatusCode);

        var audit = host.Clients.GetAuditEvents();
        Assert.Contains(audit, entry => entry is { Surface: "http", Endpoint: "/api/funds/{isin}/holdings", Outcome: "allowed", RequiredScope: "data:read" });
        Assert.Contains(audit, entry => entry is { Surface: "http", Endpoint: "/api/funds/{isin}/status", Outcome: "allowed", RequiredScope: "data:read" });
        Assert.Contains(audit, entry => entry is { Surface: "http", Endpoint: "/api/funds/{isin}/status", Outcome: "denied", Reason: "CLIENT_SCOPE_FORBIDDEN" });
        Assert.Contains(audit, entry => entry is { Surface: "http", Endpoint: "/api/funds/{isin}/holdings", Outcome: "denied", Reason: "CLIENT_IP_FORBIDDEN" });
        Assert.Contains(audit, entry => entry is { Surface: "http", Endpoint: "/api/funds/{isin}/status", Outcome: "denied", Reason: "CLIENT_REVOKED" });
        Assert.Equal(0, scheduler.Calls);
    }

    [Fact]
    public async Task RegistrationAndPendingState_SurviveHostRestartWithoutCreatingBackgroundWork()
    {
        var scheduler = new CountingInitialRetrievalScheduler();
        var sharedDataDirectory = Path.Combine(Path.GetTempPath(), "fondslupe-fund-api-restart", Guid.NewGuid().ToString("N"));
        try
        {
            string token;
            using (var firstHost = CreateHost(scheduler, sharedDataDirectory))
            {
                var provisioned = firstHost.Clients.CreateClient("reader", [ClientScopes.DataRead]);
                token = provisioned.Token;
                using var firstHttp = firstHost.Factory.CreateClient();
                var firstResponse = await SendGet(firstHttp, token, $"/api/funds/{ValidIsin}/status");
                Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);
            }

            using var secondHost = CreateHost(scheduler, sharedDataDirectory);
            using var secondHttp = secondHost.Factory.CreateClient();
            var restarted = await SendGet(secondHttp, token, $"/api/funds/{ValidIsin}/status");

            Assert.Equal(HttpStatusCode.OK, restarted.StatusCode);
            var json = JsonDocument.Parse(await restarted.Content.ReadAsStringAsync()).RootElement;
            Assert.Equal("pending", json.GetProperty("state").GetString());
            Assert.Equal("registered-no-retrieval-pipeline", json.GetProperty("reasonCode").GetString());
            Assert.Equal(1, CountRows(sharedDataDirectory, "funds"));
            Assert.Equal(0, scheduler.Calls);
        }
        finally
        {
            try
            {
                if (Directory.Exists(sharedDataDirectory))
                {
                    Directory.Delete(sharedDataDirectory, recursive: true);
                }
            }
            catch (IOException)
            {
            }
        }
    }

    [Fact]
    public async Task ProcessKillImmediatelyAfterCommittedRegistration_PreservesSinglePendingRegistration()
    {
        var scheduler = new CountingInitialRetrievalScheduler();
        var sharedDataDirectory = Path.Combine(Path.GetTempPath(), "fondslupe-fund-api-crash", Guid.NewGuid().ToString("N"));
        var probeDll = SnapshotCoreTestHelpers.GetSnapshotCrashProbePath();
        var startInfo = new ProcessStartInfo("dotnet", $"\"{probeDll}\" \"{sharedDataDirectory}\" register {ValidIsin}")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("The registration crash probe could not be started.");
        try
        {
            try
            {
                var registeredLine = process.StandardOutput.ReadLineAsync();
                var completed = await Task.WhenAny(registeredLine, Task.Delay(TimeSpan.FromSeconds(10)));
                if (!ReferenceEquals(completed, registeredLine) || await registeredLine != "REGISTERED")
                {
                    var error = process.HasExited ? await process.StandardError.ReadToEndAsync() : "probe did not signal the committed registration";
                    throw new InvalidOperationException("The registration crash probe did not reach its post-commit marker: " + error);
                }

                Assert.False(process.HasExited, "The probe unexpectedly exited before the forced process crash.");
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync();

                using var host = CreateHost(scheduler, sharedDataDirectory);
                var provisioned = host.Clients.CreateClient("reader", [ClientScopes.DataRead]);
                using var http = host.Factory.CreateClient();
                var restarted = await SendGet(http, provisioned.Token, $"/api/funds/{ValidIsin}/status");

                Assert.Equal(HttpStatusCode.OK, restarted.StatusCode);
                var json = JsonDocument.Parse(await restarted.Content.ReadAsStringAsync()).RootElement;
                Assert.Equal("pending", json.GetProperty("state").GetString());
                Assert.Equal("registered-no-retrieval-pipeline", json.GetProperty("reasonCode").GetString());
                Assert.Equal(1, CountRows(sharedDataDirectory, "funds"));
                Assert.Equal(0, CountRows(sharedDataDirectory, "fund_snapshots"));
                Assert.Equal(0, scheduler.Calls);
            }
            finally
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    await process.WaitForExitAsync();
                }
            }
        }
        finally
        {
            try
            {
                if (Directory.Exists(sharedDataDirectory))
                {
                    Directory.Delete(sharedDataDirectory, recursive: true);
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    [Fact]
    public async Task ExistingValidatedSnapshot_IsReportedTruthfullyInsteadOfInventedContractData()
    {
        var scheduler = new CountingInitialRetrievalScheduler();
        using var host = CreateHost(scheduler);
        var provisioned = host.Clients.CreateClient("reader", [ClientScopes.DataRead]);
        var snapshots = host.Factory.Services.GetRequiredService<HoldingsSnapshotService>();
        var now = DateTimeOffset.UtcNow;
        var import = new SnapshotImport(
            ValidIsin,
            "fixture-issuer",
            "Fixture Issuer",
            DateOnly.FromDateTime(now.UtcDateTime),
            now,
            "fixture-source",
            "fixture://issuer/holdings.csv",
            SnapshotCoverage.Full,
            [new HoldingPosition("XS0000000001", "Fixture position", "FIX", 100m, "DE", "Equity", "EUR", "Stock")]);
        Assert.Equal(SnapshotImportOutcome.Accepted, snapshots.ImportSnapshot(import).Outcome);
        using var http = host.Factory.CreateClient();

        var response = await SendGet(http, provisioned.Token, $"/api/funds/{ValidIsin}/holdings");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("available", json.GetProperty("state").GetString());
        Assert.Equal("valid-snapshot-fresh", json.GetProperty("reasonCode").GetString());
        Assert.True(json.GetProperty("holdingsAvailable").GetBoolean());
        Assert.Equal("fixture-source", json.GetProperty("snapshot").GetProperty("sourceKey").GetString());
        Assert.Equal("fixture://issuer/holdings.csv", json.GetProperty("snapshot").GetProperty("sourceUrl").GetString());
        var positions = json.GetProperty("positions");
        Assert.Equal(JsonValueKind.Array, positions.ValueKind);
        var position = Assert.Single(positions.EnumerateArray());
        Assert.Equal("Fixture position", position.GetProperty("name").GetString());
        Assert.Equal(100m, position.GetProperty("weightPercent").GetDecimal());
        Assert.Equal(1, CountRows(host, "funds"));
        Assert.Equal(0, scheduler.Calls);
    }

    [Fact]
    public async Task StaleAndUnsupportedStates_KeepExistingSnapshotFactsHonestWithoutTriggeringRetrieval()
    {
        var scheduler = new CountingInitialRetrievalScheduler();
        var clock = new ControlledTimeProvider(new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero));
        using var host = CreateHost(scheduler, clock: clock);
        var provisioned = host.Clients.CreateClient("reader", [ClientScopes.DataRead]);
        var snapshots = host.Factory.Services.GetRequiredService<HoldingsSnapshotService>();
        var now = clock.GetUtcNow();
        var import = new SnapshotImport(
            ValidIsin,
            "fixture-issuer",
            "Fixture Issuer",
            DateOnly.FromDateTime(now.UtcDateTime),
            now,
            "fixture-source",
            "fixture://issuer/holdings.csv",
            SnapshotCoverage.Full,
            [new HoldingPosition("XS0000000001", "Fixture position", "FIX", 100m, "DE", "Equity", "EUR", "Stock")]);
        Assert.Equal(SnapshotImportOutcome.Accepted, snapshots.ImportSnapshot(import).Outcome);
        clock.Advance(TimeSpan.FromHours(73));
        using var http = host.Factory.CreateClient();

        var stale = await SendGet(http, provisioned.Token, $"/api/funds/{ValidIsin}/holdings");
        Assert.Equal(HttpStatusCode.OK, stale.StatusCode);
        var staleJson = JsonDocument.Parse(await stale.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("stale", staleJson.GetProperty("state").GetString());
        Assert.Equal("valid-snapshot-stale", staleJson.GetProperty("reasonCode").GetString());
        Assert.True(staleJson.GetProperty("holdingsAvailable").GetBoolean());
        Assert.Equal("fixture-source", staleJson.GetProperty("snapshot").GetProperty("sourceKey").GetString());
        Assert.Equal(JsonValueKind.Array, staleJson.GetProperty("positions").ValueKind);

        snapshots.MarkFundUnsupported(ValidIsin, "fixture unsupported");
        var unsupported = await SendGet(http, provisioned.Token, $"/api/funds/{ValidIsin}/status");
        Assert.Equal(HttpStatusCode.OK, unsupported.StatusCode);
        var unsupportedJson = JsonDocument.Parse(await unsupported.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("unsupported", unsupportedJson.GetProperty("state").GetString());
        Assert.Equal("unsupported", unsupportedJson.GetProperty("reasonCode").GetString());
        Assert.Equal("fixture unsupported", unsupportedJson.GetProperty("message").GetString());
        Assert.True(unsupportedJson.GetProperty("holdingsAvailable").GetBoolean());
        Assert.Equal("fixture-source", unsupportedJson.GetProperty("latestSnapshot").GetProperty("sourceKey").GetString());
        Assert.False(unsupportedJson.GetProperty("retrieval").GetProperty("issuerRequestTriggered").GetBoolean());
        Assert.False(unsupportedJson.GetProperty("retrieval").GetProperty("backgroundJobQueued").GetBoolean());
        Assert.Equal(0, scheduler.Calls);
    }

    [Fact]
    public async Task PersistenceFailure_ReturnsControlledUnavailableErrorInsteadOfFakePendingState()
    {
        var scheduler = new CountingInitialRetrievalScheduler();
        using var host = CreateHost(scheduler);
        var provisioned = host.Clients.CreateClient("reader", [ClientScopes.DataRead]);
        using var http = host.Factory.CreateClient();
        ExecuteSql(host, "ALTER TABLE funds RENAME TO funds_unavailable");

        var response = await SendGet(http, provisioned.Token, $"/api/funds/{ValidIsin}/holdings");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("FUND_STORE_UNAVAILABLE", json.GetProperty("error").GetString());
        Assert.False(json.TryGetProperty("state", out _));
        Assert.Equal(0, CountRows(host, "fund_snapshots"));
        Assert.Equal(0, scheduler.Calls);
    }

    private static UpdateApiTestHost CreateHost(
        CountingInitialRetrievalScheduler scheduler,
        string? dataDirectory = null,
        ControlledTimeProvider? clock = null)
    {
        var additionalConfiguration = dataDirectory is null
            ? null
            : new Dictionary<string, string?> { ["Fondslupe:DataDirectory"] = dataDirectory };
        return UpdateApiTestHost.Create(
            additionalConfiguration: additionalConfiguration,
            configureAdditionalServices: services =>
            {
                services.RemoveAll<IFundInitialRetrievalScheduler>();
                services.AddSingleton<IFundInitialRetrievalScheduler>(scheduler);
                if (clock is not null)
                {
                    services.RemoveAll<TimeProvider>();
                    services.AddSingleton<TimeProvider>(clock);
                }
            });
    }

    private static async Task<HttpResponseMessage> SendGet(HttpClient http, string token, string path)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        return await http.SendAsync(request);
    }

    private static long CountRows(UpdateApiTestHost host, string table)
    {
        return CountRows(host.DataDirectory, table);
    }

    private static long CountRows(string dataDirectory, string table)
    {
        using var connection = OpenDatabase(dataDirectory);
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(1) FROM {table}";
        return (long)(command.ExecuteScalar() ?? 0L);
    }

    private static string ScalarText(UpdateApiTestHost host, string sql)
    {
        using var connection = OpenDatabase(host.DataDirectory);
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return (string)(command.ExecuteScalar() ?? string.Empty);
    }

    private static void ExecuteSql(UpdateApiTestHost host, string sql)
    {
        using var connection = OpenDatabase(host.DataDirectory);
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static SqliteConnection OpenDatabase(string dataDirectory)
    {
        var connection = new SqliteConnection($"Data Source={Path.Combine(dataDirectory, "fondslupe.db")};Pooling=False;Foreign Keys=True");
        connection.Open();
        return connection;
    }

    private sealed class CountingInitialRetrievalScheduler : IFundInitialRetrievalScheduler
    {
        private int _calls;

        public int Calls => Volatile.Read(ref _calls);

        public void Reset()
        {
            Interlocked.Exchange(ref _calls, 0);
        }

        public void ScheduleInitialRetrieval(string normalizedIsin)
        {
            Interlocked.Increment(ref _calls);
        }
    }
}
