using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Fondslupe.Tests.Adapters;
using Fondslupe.Tests.Security;
using Fondslupe.Web.Adapters;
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
    private const string UnsupportedButValidIsin = "US0378331005";
    private static readonly DateTimeOffset FreshTime = new(2026, 12, 12, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset CaptureDate = new(2026, 12, 31, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task UnknownSupportedIsin_ReturnsNonBlockingPendingThenInProgressAndAvailableAfterFixtureRetrieval()
    {
        var clock = new ControlledTimeProvider(FreshTime);
        var enteredGateway = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseGateway = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var fixtureBytes = AdapterFixture.Load(AdapterFixture.GoldenFile);
        var gateway = new CountingEgressGateway(async _ =>
        {
            enteredGateway.TrySetResult();
            await releaseGateway.Task;
            return new IssuerEgressResponse(200, fixtureBytes, "application/xls");
        });
        using var host = CreateHost(enableRetrieval: true, gateway: gateway, clock: clock);
        var provisioned = host.Clients.CreateClient("reader", [ClientScopes.DataRead]);
        using var http = host.Factory.CreateClient();

        var firstResponse = await SendGet(http, provisioned.Token, $"/api/funds/{ValidIsin}/holdings").WaitAsync(TimeSpan.FromSeconds(2));

        Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);
        Assert.Equal("no-store", firstResponse.Headers.CacheControl?.ToString());
        var firstJson = JsonDocument.Parse(await firstResponse.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("pending", firstJson.GetProperty("state").GetString());
        Assert.Equal("initial-retrieval-queued", firstJson.GetProperty("reasonCode").GetString());
        Assert.Equal(JsonValueKind.Null, firstJson.GetProperty("positions").ValueKind);
        Assert.False(firstJson.GetProperty("holdingsAvailable").GetBoolean());
        Assert.False(firstJson.GetProperty("retrieval").GetProperty("issuerRequestTriggered").GetBoolean());
        Assert.True(firstJson.GetProperty("retrieval").GetProperty("backgroundJobQueued").GetBoolean());
        Assert.Equal("lazy-initial-retrieval", firstJson.GetProperty("retrieval").GetProperty("mode").GetString());

        await enteredGateway.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var duringResponse = await SendGet(http, provisioned.Token, $"/api/funds/{ValidIsin}/status");
        var duringJson = JsonDocument.Parse(await duringResponse.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("in-progress", duringJson.GetProperty("state").GetString());
        Assert.Equal("initial-retrieval-in-progress", duringJson.GetProperty("reasonCode").GetString());
        Assert.True(duringJson.GetProperty("retrieval").GetProperty("issuerRequestTriggered").GetBoolean());
        Assert.True(duringJson.GetProperty("retrieval").GetProperty("backgroundJobQueued").GetBoolean());

        releaseGateway.TrySetResult();
        await WaitUntilAsync(
            () => ScalarText(host.DataDirectory, "SELECT state FROM fund_initial_retrieval_jobs") == "succeeded",
            "the controlled fixture retrieval did not reach terminal success");

        var availableResponse = await SendGet(http, provisioned.Token, $"/api/funds/{ValidIsin}/holdings");
        Assert.Equal(HttpStatusCode.OK, availableResponse.StatusCode);
        Assert.Equal("no-store", availableResponse.Headers.CacheControl?.ToString());
        var json = JsonDocument.Parse(await availableResponse.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("available", json.GetProperty("state").GetString());
        Assert.Equal("valid-snapshot-fresh", json.GetProperty("reasonCode").GetString());
        Assert.True(json.GetProperty("holdingsAvailable").GetBoolean());
        Assert.Equal("hsbc", json.GetProperty("issuerKey").GetString());
        Assert.Equal("HSBC Asset Management", json.GetProperty("issuerDisplayName").GetString());
        Assert.NotEqual(JsonValueKind.Null, json.GetProperty("lastSuccessfulRetrievalAtUtc").ValueKind);
        var snapshot = json.GetProperty("snapshot");
        Assert.Equal("2026-12-09", snapshot.GetProperty("issuerReferenceDate").GetString());
        Assert.Equal(AdapterFixture.DocumentedSourceUrl(), snapshot.GetProperty("sourceUrl").GetString());
        Assert.Equal("hsbc", snapshot.GetProperty("sourceKey").GetString());
        Assert.Equal(1290, snapshot.GetProperty("positionCount").GetInt32());
        var metrics = snapshot.GetProperty("validationMetrics");
        Assert.Equal("full", metrics.GetProperty("coverageKind").GetString());
        Assert.Equal(1290, metrics.GetProperty("positionCount").GetInt32());
        Assert.True(metrics.GetProperty("weightSumPercent").GetDecimal() is >= 98m and <= 102m);
        var positions = json.GetProperty("positions");
        Assert.Equal(JsonValueKind.Array, positions.ValueKind);
        Assert.Equal(1290, positions.GetArrayLength());
        Assert.Equal("Apple Inc", positions[0].GetProperty("name").GetString());
        Assert.Equal(5.95402m, positions[0].GetProperty("weightPercent").GetDecimal());
        Assert.Equal(JsonValueKind.Null, positions[0].GetProperty("ticker").ValueKind);

        var status = await SendGet(http, provisioned.Token, $"/api/funds/{ValidIsin}/status");
        var statusJson = JsonDocument.Parse(await status.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("available", statusJson.GetProperty("state").GetString());
        Assert.Equal("hsbc", statusJson.GetProperty("issuerKey").GetString());
        Assert.Equal(1290, statusJson.GetProperty("validationMetrics").GetProperty("positionCount").GetInt32());
        Assert.Equal(1, CountRows(host.DataDirectory, "funds"));
        Assert.Equal(1, CountRows(host.DataDirectory, "fund_initial_retrieval_jobs"));
        Assert.Equal(1, CountRows(host.DataDirectory, "fund_snapshots"));
        Assert.Equal(1, gateway.CallCount);
    }

    [Fact]
    public async Task ParallelRequestsOfSameUnknownIsin_CreateOneRegistrationAndOneDurableJob()
    {
        using var host = CreateHost();
        var provisioned = host.Clients.CreateClient("reader", [ClientScopes.DataRead]);
        using var http = host.Factory.CreateClient();

        var responses = await Task.WhenAll(Enumerable.Range(0, 24)
            .Select(_ => SendGet(http, provisioned.Token, $"/api/funds/{ValidIsin}/status")));

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        foreach (var response in responses)
        {
            var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
            Assert.Equal("pending", json.GetProperty("state").GetString());
            Assert.Equal(ValidIsin, json.GetProperty("isin").GetString());
        }

        await SendGet(http, provisioned.Token, $"/api/funds/{ValidIsin.ToLowerInvariant()}/holdings");
        Assert.Equal(1, CountRows(host.DataDirectory, "funds"));
        Assert.Equal(1, CountRows(host.DataDirectory, "fund_initial_retrieval_jobs"));

        using var connection = OpenDatabase(host.DataDirectory);
        using var duplicate = connection.CreateCommand();
        duplicate.CommandText = """
            INSERT INTO fund_initial_retrieval_jobs (fund_id, state, created_utc, updated_utc)
            SELECT fund_id, 'queued', created_utc, updated_utc FROM fund_initial_retrieval_jobs;
            """;
        Assert.Throws<SqliteException>(() => duplicate.ExecuteNonQuery());
    }

    [Fact]
    public async Task UnsupportedIssuer_ConvergesToStableUnsupportedWithoutGatewayUseOrFollowupFragility()
    {
        var gateway = CountingEgressGateway.ReturningFixture(AdapterFixture.GoldenFile);
        var clock = new ControlledTimeProvider(FreshTime);
        using var host = CreateHost(enableRetrieval: true, gateway: gateway, clock: clock);
        var provisioned = host.Clients.CreateClient("reader", [ClientScopes.DataRead]);
        using var http = host.Factory.CreateClient();

        var first = await SendGet(http, provisioned.Token, $"/api/funds/{UnsupportedButValidIsin}/status");
        Assert.Equal("pending", JsonDocument.Parse(await first.Content.ReadAsStringAsync()).RootElement.GetProperty("state").GetString());
        await WaitUntilAsync(
            () => ScalarText(host.DataDirectory, "SELECT state FROM fund_initial_retrieval_jobs") == "unsupported",
            "the unsupported issuer job did not reach its terminal state");

        var response = await SendGet(http, provisioned.Token, $"/api/funds/{UnsupportedButValidIsin}/status");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("unsupported", json.GetProperty("state").GetString());
        Assert.Equal("unsupported:no-adapter-for-issuer", json.GetProperty("reasonCode").GetString());
        Assert.False(json.GetProperty("holdingsAvailable").GetBoolean());
        Assert.Equal(JsonValueKind.Null, json.GetProperty("latestSnapshot").ValueKind);
        Assert.False(json.GetProperty("retrieval").GetProperty("issuerRequestTriggered").GetBoolean());
        Assert.False(json.GetProperty("retrieval").GetProperty("backgroundJobQueued").GetBoolean());

        var repeat = await SendGet(http, provisioned.Token, $"/api/funds/{UnsupportedButValidIsin}/holdings");
        Assert.Equal(HttpStatusCode.OK, repeat.StatusCode);
        Assert.Equal("unsupported", JsonDocument.Parse(await repeat.Content.ReadAsStringAsync()).RootElement.GetProperty("state").GetString());
        Assert.Equal(0, gateway.CallCount);
        Assert.Equal(1, CountRows(host.DataDirectory, "fund_initial_retrieval_jobs"));
    }

    [Fact]
    public async Task AdapterTimeout_ProducesHonestFailedStateWithoutPartialSnapshotOrImplicitRetry()
    {
        var gateway = CountingEgressGateway.Throwing("egress-timeout", "controlled timeout");
        var clock = new ControlledTimeProvider(FreshTime);
        using var host = CreateHost(enableRetrieval: true, gateway: gateway, clock: clock);
        var provisioned = host.Clients.CreateClient("reader", [ClientScopes.DataRead]);
        using var http = host.Factory.CreateClient();

        await SendGet(http, provisioned.Token, $"/api/funds/{ValidIsin}/status");
        await WaitUntilAsync(
            () => ScalarText(host.DataDirectory, "SELECT state FROM fund_initial_retrieval_jobs") == "failed",
            "the timeout-injected retrieval did not reach terminal failure");

        var response = await SendGet(http, provisioned.Token, $"/api/funds/{ValidIsin}/holdings");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("failed", json.GetProperty("state").GetString());
        Assert.Equal("initial-retrieval-failed:egress-timeout", json.GetProperty("reasonCode").GetString());
        Assert.Equal(JsonValueKind.Null, json.GetProperty("positions").ValueKind);
        Assert.False(json.GetProperty("holdingsAvailable").GetBoolean());
        Assert.Equal(0, CountRows(host.DataDirectory, "fund_snapshots"));
        Assert.Equal(0, CountRows(host.DataDirectory, "snapshot_positions"));
        Assert.Equal(1, CountRows(host.DataDirectory, "fund_initial_retrieval_jobs"));

        await SendGet(http, provisioned.Token, $"/api/funds/{ValidIsin}/status");
        await SendGet(http, provisioned.Token, $"/api/funds/{ValidIsin}/holdings");
        Assert.Equal(1, gateway.CallCount);
    }

    [Fact]
    public async Task ValidationRejection_ProducesHonestFailedStateAndKeepsStoreFreeOfPartialData()
    {
        var gateway = CountingEgressGateway.ReturningFixture(AdapterFixture.GoldenFile);
        var clock = new ControlledTimeProvider(CaptureDate);
        using var host = CreateHost(enableRetrieval: true, gateway: gateway, clock: clock);
        var provisioned = host.Clients.CreateClient("reader", [ClientScopes.DataRead]);
        using var http = host.Factory.CreateClient();

        await SendGet(http, provisioned.Token, $"/api/funds/{ValidIsin}/status");
        await WaitUntilAsync(
            () => ScalarText(host.DataDirectory, "SELECT state FROM fund_initial_retrieval_jobs") == "failed",
            "the stale-fixture validation rejection did not reach terminal failure");

        var response = await SendGet(http, provisioned.Token, $"/api/funds/{ValidIsin}/status");
        var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("failed", json.GetProperty("state").GetString());
        Assert.Equal("initial-retrieval-failed:reference-date-too-old", json.GetProperty("reasonCode").GetString());
        Assert.Equal(JsonValueKind.Null, json.GetProperty("latestSnapshot").ValueKind);
        Assert.Equal(0, CountRows(host.DataDirectory, "fund_snapshots"));
        Assert.Equal(1, CountRows(host.DataDirectory, "snapshot_validation_events"));
    }

    [Fact]
    public async Task ValidationRejectionCrashWindow_RecoveryAdoptsDurableRejectionWithoutSecondIssuerRequest()
    {
        var sharedDataDirectory = NewSharedDataDirectory();
        try
        {
            var clock = new ControlledTimeProvider(CaptureDate);
            string token;
            using (var firstHost = CreateHost(enableRetrieval: false, gateway: CountingEgressGateway.ReturningFixture(AdapterFixture.GoldenFile), clock: clock, dataDirectory: sharedDataDirectory))
            {
                token = firstHost.Clients.CreateClient("reader", [ClientScopes.DataRead]).Token;
                var jobs = firstHost.Factory.Services.GetRequiredService<FundInitialRetrievalJobStore>();
                jobs.EnsureJob(ValidIsin);
                var claimed = jobs.ClaimNextQueued();
                Assert.NotNull(claimed);
                Assert.Equal(InitialRetrievalJobState.Running, claimed.State);
                Assert.Equal(1, claimed.Attempts);

                // Execute the real adapter/validation path exactly up to the crash boundary: the
                // rejection event is committed, but the worker dies before MarkFailed can close the job.
                var retrieval = firstHost.Factory.Services.GetRequiredService<IssuerAdapterRetrievalService>();
                var result = await retrieval.RetrieveOnceAsync(ValidIsin);
                Assert.Equal(AdapterRetrievalOutcome.ValidationRejected, result.Outcome);
                Assert.Equal("reference-date-too-old", result.ErrorCode);
                Assert.Equal("running", ScalarText(sharedDataDirectory, "SELECT state FROM fund_initial_retrieval_jobs"));
                Assert.Equal(1, CountRows(sharedDataDirectory, "snapshot_validation_events"));
            }

            var restartedGateway = CountingEgressGateway.ReturningFixture(AdapterFixture.GoldenFile);
            using var secondHost = CreateHost(enableRetrieval: true, gateway: restartedGateway, clock: clock, dataDirectory: sharedDataDirectory);
            await WaitUntilAsync(
                () => ScalarText(sharedDataDirectory, "SELECT state FROM fund_initial_retrieval_jobs") == "failed",
                "recovery did not adopt the already persisted terminal validation rejection");

            Assert.Equal(0, restartedGateway.CallCount);
            Assert.Equal("1", ScalarText(sharedDataDirectory, "SELECT attempts FROM fund_initial_retrieval_jobs"));
            Assert.Equal(1, CountRows(sharedDataDirectory, "snapshot_validation_events"));
            Assert.Equal(0, CountRows(sharedDataDirectory, "fund_snapshots"));

            using var http = secondHost.Factory.CreateClient();
            var response = await SendGet(http, token, $"/api/funds/{ValidIsin}/status");
            var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
            Assert.Equal("failed", json.GetProperty("state").GetString());
            Assert.Equal("initial-retrieval-failed:reference-date-too-old", json.GetProperty("reasonCode").GetString());
            Assert.NotEqual(JsonValueKind.Null, json.GetProperty("retrieval").GetProperty("nextRetryAtUtc").ValueKind);
        }
        finally
        {
            DeleteDirectory(sharedDataDirectory);
        }
    }

    [Fact]
    public async Task ControlledFailure_RearmsAutomaticallyOnlyAfterBackoffAndCanBecomeAvailableWithoutGetLoop()
    {
        var clock = new ControlledTimeProvider(FreshTime);
        var fixtureBytes = AdapterFixture.Load(AdapterFixture.GoldenFile);
        var behaviorCalls = 0;
        var gateway = new CountingEgressGateway(_ =>
        {
            behaviorCalls++;
            if (behaviorCalls == 1)
            {
                throw new IssuerEgressException("egress-timeout", "controlled timeout");
            }

            return Task.FromResult(new IssuerEgressResponse(200, fixtureBytes, "application/xls"));
        });
        using var host = CreateHost(enableRetrieval: true, gateway: gateway, clock: clock);
        var provisioned = host.Clients.CreateClient("reader", [ClientScopes.DataRead]);
        using var http = host.Factory.CreateClient();

        await SendGet(http, provisioned.Token, $"/api/funds/{ValidIsin}/status");
        await WaitUntilAsync(
            () => ScalarText(host.DataDirectory, "SELECT state FROM fund_initial_retrieval_jobs") == "failed",
            "the first controlled adapter failure did not reach the failed state");

        var failedResponse = await SendGet(http, provisioned.Token, $"/api/funds/{ValidIsin}/status");
        var failedJson = JsonDocument.Parse(await failedResponse.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("failed", failedJson.GetProperty("state").GetString());
        Assert.NotEqual(JsonValueKind.Null, failedJson.GetProperty("retrieval").GetProperty("nextRetryAtUtc").ValueKind);
        Assert.Equal(1, failedJson.GetProperty("retrieval").GetProperty("attempts").GetInt32());
        Assert.Equal("egress-timeout", failedJson.GetProperty("retrieval").GetProperty("lastErrorCode").GetString());

        for (var index = 0; index < 10; index++)
        {
            await SendGet(http, provisioned.Token, $"/api/funds/{ValidIsin}/status");
            await SendGet(http, provisioned.Token, $"/api/funds/{ValidIsin}/holdings");
        }

        Assert.Equal(1, gateway.CallCount);
        Assert.Equal("failed", ScalarText(host.DataDirectory, "SELECT state FROM fund_initial_retrieval_jobs"));

        clock.Advance(TimeSpan.FromHours(1).Add(TimeSpan.FromSeconds(1)));
        await WaitUntilAsync(
            () => ScalarText(host.DataDirectory, "SELECT state FROM fund_initial_retrieval_jobs") == "succeeded",
            "the durable backoff retry did not run automatically after source recovery");

        var available = await SendGet(http, provisioned.Token, $"/api/funds/{ValidIsin}/holdings");
        Assert.Equal("available", JsonDocument.Parse(await available.Content.ReadAsStringAsync()).RootElement.GetProperty("state").GetString());
        Assert.Equal(2, gateway.CallCount);
        Assert.Equal("2", ScalarText(host.DataDirectory, "SELECT attempts FROM fund_initial_retrieval_jobs"));
        Assert.Equal(1, CountRows(host.DataDirectory, "fund_initial_retrieval_jobs"));
    }

    [Fact]
    public async Task ValidationRejection_RearmsAfterBackoffWithoutGetAcceleration()
    {
        var gateway = CountingEgressGateway.ReturningFixture(AdapterFixture.GoldenFile);
        var clock = new ControlledTimeProvider(CaptureDate);
        using var host = CreateHost(enableRetrieval: true, gateway: gateway, clock: clock);
        var provisioned = host.Clients.CreateClient("reader", [ClientScopes.DataRead]);
        using var http = host.Factory.CreateClient();

        await SendGet(http, provisioned.Token, $"/api/funds/{ValidIsin}/status");
        await WaitUntilAsync(
            () => ScalarText(host.DataDirectory, "SELECT state FROM fund_initial_retrieval_jobs") == "failed",
            "the stale-fixture validation rejection did not reach terminal failure");

        for (var index = 0; index < 10; index++)
        {
            await SendGet(http, provisioned.Token, $"/api/funds/{ValidIsin}/status");
        }

        Assert.Equal(1, gateway.CallCount);
        clock.Advance(TimeSpan.FromHours(1).Add(TimeSpan.FromSeconds(1)));
        await WaitUntilAsync(
            () => gateway.CallCount == 2,
            "the validation-failure retry was not re-armed after its durable backoff");
        await WaitUntilAsync(
            () => ScalarText(host.DataDirectory, "SELECT state FROM fund_initial_retrieval_jobs") == "failed" &&
                  ScalarText(host.DataDirectory, "SELECT attempts FROM fund_initial_retrieval_jobs") == "2",
            "the second validation rejection did not close as a controlled failure");

        Assert.Equal(2, CountRows(host.DataDirectory, "snapshot_validation_events"));
        Assert.Equal(0, CountRows(host.DataDirectory, "fund_snapshots"));
        Assert.Equal("2", ScalarText(host.DataDirectory, "SELECT consecutive_failures FROM fund_initial_retrieval_jobs"));
    }

    [Fact]
    public async Task RestartWithQueuedInitialJob_ReexecutesSameDurableJobAndReachesAvailable()
    {
        var sharedDataDirectory = NewSharedDataDirectory();
        try
        {
            string token;
            using (var firstHost = CreateHost(dataDirectory: sharedDataDirectory))
            {
                token = firstHost.Clients.CreateClient("reader", [ClientScopes.DataRead]).Token;
                using var firstHttp = firstHost.Factory.CreateClient();
                var first = await SendGet(firstHttp, token, $"/api/funds/{ValidIsin}/status");
                Assert.Equal(HttpStatusCode.OK, first.StatusCode);
                Assert.Equal(1, CountRows(sharedDataDirectory, "fund_initial_retrieval_jobs"));
                Assert.Equal("queued", ScalarText(sharedDataDirectory, "SELECT state FROM fund_initial_retrieval_jobs"));
            }

            var gateway = CountingEgressGateway.ReturningFixture(AdapterFixture.GoldenFile);
            var clock = new ControlledTimeProvider(FreshTime);
            using var secondHost = CreateHost(enableRetrieval: true, gateway: gateway, clock: clock, dataDirectory: sharedDataDirectory);
            await WaitUntilAsync(
                () => ScalarText(sharedDataDirectory, "SELECT state FROM fund_initial_retrieval_jobs") == "succeeded",
                "the persisted queued job was not reexecuted after restart");

            using var http = secondHost.Factory.CreateClient();
            var response = await SendGet(http, token, $"/api/funds/{ValidIsin}/status");
            var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
            Assert.Equal("available", json.GetProperty("state").GetString());
            Assert.Equal(1, CountRows(sharedDataDirectory, "funds"));
            Assert.Equal(1, CountRows(sharedDataDirectory, "fund_initial_retrieval_jobs"));
            Assert.Equal(1, gateway.CallCount);
        }
        finally
        {
            DeleteDirectory(sharedDataDirectory);
        }
    }

    [Fact]
    public async Task ExistingSnapshotAtRestart_ClosesQueuedJobWithoutSecondIssuerRequest()
    {
        var sharedDataDirectory = NewSharedDataDirectory();
        try
        {
            var clock = new ControlledTimeProvider(FreshTime);
            string token;
            using (var firstHost = CreateHost(clock: clock, dataDirectory: sharedDataDirectory))
            {
                token = firstHost.Clients.CreateClient("reader", [ClientScopes.DataRead]).Token;
                using var firstHttp = firstHost.Factory.CreateClient();
                await SendGet(firstHttp, token, $"/api/funds/{ValidIsin}/status");
                Assert.Equal(1, CountRows(sharedDataDirectory, "fund_initial_retrieval_jobs"));

                // Simulate the crash/import race boundary as persistent facts: the initial goal
                // already exists before the worker of the next process can execute the queued job.
                var snapshots = firstHost.Factory.Services.GetRequiredService<HoldingsSnapshotService>();
                var import = SnapshotCoreTestHelpers.CreateImport(clock, ValidIsin, positionCount: 2, weightEach: 50m);
                Assert.Equal(SnapshotImportOutcome.Accepted, snapshots.ImportSnapshot(import).Outcome);
            }

            var gateway = CountingEgressGateway.ReturningFixture(AdapterFixture.GoldenFile);
            using var secondHost = CreateHost(enableRetrieval: true, gateway: gateway, clock: clock, dataDirectory: sharedDataDirectory);
            await WaitUntilAsync(
                () => ScalarText(sharedDataDirectory, "SELECT state FROM fund_initial_retrieval_jobs") == "succeeded",
                "the queued job was not closed against the already existing valid snapshot");

            using var http = secondHost.Factory.CreateClient();
            var response = await SendGet(http, token, $"/api/funds/{ValidIsin}/status");
            Assert.Equal("available", JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("state").GetString());
            Assert.Equal(0, gateway.CallCount);
            Assert.Equal(1, CountRows(sharedDataDirectory, "fund_initial_retrieval_jobs"));
            Assert.Equal(1, CountRows(sharedDataDirectory, "fund_snapshots"));
        }
        finally
        {
            DeleteDirectory(sharedDataDirectory);
        }
    }

    [Fact]
    public async Task RestartBacklog_DoesNotBlockHostStartupBehindSynchronousIssuerGateway()
    {
        var sharedDataDirectory = NewSharedDataDirectory();
        try
        {
            using (var firstHost = CreateHost(dataDirectory: sharedDataDirectory))
            {
                var token = firstHost.Clients.CreateClient("reader", [ClientScopes.DataRead]).Token;
                using var firstHttp = firstHost.Factory.CreateClient();
                await SendGet(firstHttp, token, $"/api/funds/{ValidIsin}/status");
                Assert.Equal("queued", ScalarText(sharedDataDirectory, "SELECT state FROM fund_initial_retrieval_jobs"));
            }

            var enteredGateway = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var releaseGateway = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var fixtureBytes = AdapterFixture.Load(AdapterFixture.GoldenFile);
            var gateway = new CountingEgressGateway(_ =>
            {
                enteredGateway.TrySetResult();
                // Deliberately synchronous blocking inside the gateway testdouble. This models the
                // bounded synchronous production gateway shape; startup must already have yielded.
                releaseGateway.Task.GetAwaiter().GetResult();
                return Task.FromResult(new IssuerEgressResponse(200, fixtureBytes, "application/xls"));
            });
            var clock = new ControlledTimeProvider(FreshTime);

            var createHostTask = Task.Run(() => CreateHost(enableRetrieval: true, gateway: gateway, clock: clock, dataDirectory: sharedDataDirectory));
            var completedCreation = await Task.WhenAny(createHostTask, Task.Delay(TimeSpan.FromSeconds(2)));
            if (!ReferenceEquals(completedCreation, createHostTask))
            {
                releaseGateway.TrySetResult();
                var lateHost = await createHostTask.WaitAsync(TimeSpan.FromSeconds(5));
                lateHost.Dispose();
                Assert.Fail("host startup remained blocked behind synchronous issuer retrieval");
            }

            var host = await createHostTask;
            try
            {
                await enteredGateway.Task.WaitAsync(TimeSpan.FromSeconds(5));
                Assert.Equal("running", ScalarText(sharedDataDirectory, "SELECT state FROM fund_initial_retrieval_jobs"));
                releaseGateway.TrySetResult();
                await WaitUntilAsync(
                    () => ScalarText(sharedDataDirectory, "SELECT state FROM fund_initial_retrieval_jobs") == "succeeded",
                    "the startup-backlog job did not complete after the synchronous gateway was released");
                Assert.Equal(1, gateway.CallCount);
            }
            finally
            {
                host.Dispose();
            }
        }
        finally
        {
            DeleteDirectory(sharedDataDirectory);
        }
    }

    [Fact]
    public async Task ProcessKillDuringIssuerRetrieval_RecoversSameDurableJobWithoutDuplicateOrMassRetrieval()
    {
        var sharedDataDirectory = NewSharedDataDirectory();
        var probeDll = SnapshotCoreTestHelpers.GetSnapshotCrashProbePath();
        var startInfo = new ProcessStartInfo("dotnet", $"\"{probeDll}\" \"{sharedDataDirectory}\" run-blocking-retrieval {ValidIsin}")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("The retrieval crash probe could not be started.");
        try
        {
            var runningLine = process.StandardOutput.ReadLineAsync();
            var completed = await Task.WhenAny(runningLine, Task.Delay(TimeSpan.FromSeconds(10)));
            if (!ReferenceEquals(completed, runningLine) || await runningLine != "RETRIEVAL_RUNNING")
            {
                throw new InvalidOperationException("The retrieval crash probe did not reach the blocked issuer-retrieval boundary.");
            }

            Assert.Equal("running", ScalarText(sharedDataDirectory, "SELECT state FROM fund_initial_retrieval_jobs"));
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            Assert.Equal("running", ScalarText(sharedDataDirectory, "SELECT state FROM fund_initial_retrieval_jobs"));

            using (var pausedHost = CreateHost(dataDirectory: sharedDataDirectory))
            {
                // The recovery transition itself is synchronous inside host startup, but the kill of
                // an external probe process is an operating-system teardown boundary: file-lock and
                // write-ahead-log cleanup after process death is not synchronous with WaitForExit on
                // every platform. The honest observation is therefore the bounded wait for the durable
                // recovered state, not a single instantaneous read. If recovery truly failed, the wait
                // still expires and the test still fails.
                await WaitUntilAsync(
                    () => ScalarText(sharedDataDirectory, "SELECT state FROM fund_initial_retrieval_jobs") == "queued",
                    "the paused host did not recover the killed running job into the durable queued state");
                Assert.Equal(1, CountRows(sharedDataDirectory, "fund_initial_retrieval_jobs"));
            }

            var gateway = CountingEgressGateway.ReturningFixture(AdapterFixture.GoldenFile);
            var clock = new ControlledTimeProvider(FreshTime);
            using var restartedHost = CreateHost(enableRetrieval: true, gateway: gateway, clock: clock, dataDirectory: sharedDataDirectory);
            await WaitUntilAsync(
                () => ScalarText(sharedDataDirectory, "SELECT state FROM fund_initial_retrieval_jobs") == "succeeded",
                "the killed retrieval job was not recovered and completed after restart");

            var provisioned = restartedHost.Clients.CreateClient("reader", [ClientScopes.DataRead]);
            using var http = restartedHost.Factory.CreateClient();
            var response = await SendGet(http, provisioned.Token, $"/api/funds/{ValidIsin}/status");
            Assert.Equal("available", JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("state").GetString());
            Assert.Equal(1, CountRows(sharedDataDirectory, "fund_initial_retrieval_jobs"));
            Assert.Equal("2", ScalarText(sharedDataDirectory, "SELECT attempts FROM fund_initial_retrieval_jobs"));
            Assert.Equal(1, gateway.CallCount);
            Assert.Equal(1, CountRows(sharedDataDirectory, "fund_snapshots"));
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync();
            }

            DeleteDirectory(sharedDataDirectory);
        }
    }

    [Fact]
    public async Task UpgradeBackfill_PreregisteredIsinGetsExactlyOneJobAndLazyQueryDuringBackfillDoesNotDuplicateIt()
    {
        var sharedDataDirectory = NewSharedDataDirectory();
        try
        {
            string token;
            using (var legacyHost = CreateHost(dataDirectory: sharedDataDirectory))
            {
                token = legacyHost.Clients.CreateClient("reader", [ClientScopes.DataRead]).Token;
                var snapshots = legacyHost.Factory.Services.GetRequiredService<HoldingsSnapshotService>();
                snapshots.EnsureFund(ValidIsin);
                snapshots.EnsureFund(UnsupportedButValidIsin);
                snapshots.MarkFundUnsupported(UnsupportedButValidIsin, "pre-existing unsupported registration");
                Assert.Equal(2, CountRows(sharedDataDirectory, "funds"));
                Assert.Equal(0, CountRows(sharedDataDirectory, "fund_initial_retrieval_jobs"));
            }

            var enteredGateway = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var releaseGateway = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var fixtureBytes = AdapterFixture.Load(AdapterFixture.GoldenFile);
            var gateway = new CountingEgressGateway(async _ =>
            {
                enteredGateway.TrySetResult();
                await releaseGateway.Task;
                return new IssuerEgressResponse(200, fixtureBytes, "application/xls");
            });
            var clock = new ControlledTimeProvider(FreshTime);
            using var upgradedHost = CreateHost(enableRetrieval: true, gateway: gateway, clock: clock, dataDirectory: sharedDataDirectory);
            await enteredGateway.Task.WaitAsync(TimeSpan.FromSeconds(5));

            using var http = upgradedHost.Factory.CreateClient();
            var during = await SendGet(http, token, $"/api/funds/{ValidIsin}/status");
            var duringJson = JsonDocument.Parse(await during.Content.ReadAsStringAsync()).RootElement;
            Assert.Equal("in-progress", duringJson.GetProperty("state").GetString());
            Assert.Equal(1, CountRows(sharedDataDirectory, "fund_initial_retrieval_jobs"));

            releaseGateway.TrySetResult();
            await WaitUntilAsync(
                () => ScalarText(sharedDataDirectory, "SELECT state FROM fund_initial_retrieval_jobs") == "succeeded",
                "the upgrade-backfilled job did not complete");
            var after = await SendGet(http, token, $"/api/funds/{ValidIsin}/holdings");
            Assert.Equal("available", JsonDocument.Parse(await after.Content.ReadAsStringAsync()).RootElement.GetProperty("state").GetString());
            Assert.Equal(2, CountRows(sharedDataDirectory, "funds"));
            Assert.Equal(1, CountRows(sharedDataDirectory, "fund_initial_retrieval_jobs"));
            Assert.Equal(
                0,
                CountRows(
                    sharedDataDirectory,
                    "fund_initial_retrieval_jobs",
                    "fund_id IN (SELECT id FROM funds WHERE isin = '" + UnsupportedButValidIsin + "')"));
            Assert.Equal(1, gateway.CallCount);
        }
        finally
        {
            DeleteDirectory(sharedDataDirectory);
        }
    }

    [Fact]
    public async Task DataReadScope_IsRequiredAndRevocationIsAuditedUniformly()
    {
        using var host = CreateHost();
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
        Assert.Equal(0, CountRows(host.DataDirectory, "funds"));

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
        Assert.Contains(audit, entry => entry is { Surface: "http", Endpoint: "/api/funds/{isin}/status", Outcome: "denied", Reason: "CLIENT_REVOKED" });
        Assert.Equal(1, CountRows(host.DataDirectory, "fund_initial_retrieval_jobs"));
    }

    [Fact]
    public async Task InvalidIsinForms_ReturnDistinctBadRequestWithoutRegistrationOrRetrievalJob()
    {
        using var host = CreateHost();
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
            Assert.Equal("INVALID_ISIN", JsonDocument.Parse(body).RootElement.GetProperty("error").GetString());
            Assert.DoesNotContain("pending", body, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Equal(0, CountRows(host.DataDirectory, "funds"));
        Assert.Equal(0, CountRows(host.DataDirectory, "fund_initial_retrieval_jobs"));
    }

    [Fact]
    public async Task ExistingValidatedSnapshot_IsReportedWithMetricsAndDoesNotCreateLazyJob()
    {
        var clock = new ControlledTimeProvider(FreshTime);
        using var host = CreateHost(clock: clock);
        var provisioned = host.Clients.CreateClient("reader", [ClientScopes.DataRead]);
        var snapshots = host.Factory.Services.GetRequiredService<HoldingsSnapshotService>();
        var import = SnapshotCoreTestHelpers.CreateImport(clock, ValidIsin, positionCount: 2, weightEach: 50m);
        Assert.Equal(SnapshotImportOutcome.Accepted, snapshots.ImportSnapshot(import).Outcome);
        using var http = host.Factory.CreateClient();

        var response = await SendGet(http, provisioned.Token, $"/api/funds/{ValidIsin}/holdings");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("available", json.GetProperty("state").GetString());
        Assert.Equal("valid-snapshot-fresh", json.GetProperty("reasonCode").GetString());
        Assert.Equal("fixture-issuer", json.GetProperty("issuerKey").GetString());
        Assert.Equal(2, json.GetProperty("validationMetrics").GetProperty("positionCount").GetInt32());
        Assert.Equal(100m, json.GetProperty("validationMetrics").GetProperty("weightSumPercent").GetDecimal());
        Assert.Equal(2, json.GetProperty("positions").GetArrayLength());
        Assert.False(json.GetProperty("retrieval").GetProperty("backgroundJobQueued").GetBoolean());
        Assert.Equal(0, CountRows(host.DataDirectory, "fund_initial_retrieval_jobs"));
    }

    [Fact]
    public async Task StaleAndUnsupportedStates_KeepExistingSnapshotFactsHonestWithoutLazyRetrieval()
    {
        var clock = new ControlledTimeProvider(FreshTime);
        using var host = CreateHost(clock: clock);
        var provisioned = host.Clients.CreateClient("reader", [ClientScopes.DataRead]);
        var snapshots = host.Factory.Services.GetRequiredService<HoldingsSnapshotService>();
        Assert.Equal(SnapshotImportOutcome.Accepted, snapshots.ImportSnapshot(SnapshotCoreTestHelpers.CreateImport(clock, ValidIsin)).Outcome);
        clock.Advance(TimeSpan.FromHours(73));
        using var http = host.Factory.CreateClient();

        var stale = await SendGet(http, provisioned.Token, $"/api/funds/{ValidIsin}/holdings");
        var staleJson = JsonDocument.Parse(await stale.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("stale", staleJson.GetProperty("state").GetString());
        Assert.True(staleJson.GetProperty("holdingsAvailable").GetBoolean());
        Assert.Equal(JsonValueKind.Array, staleJson.GetProperty("positions").ValueKind);

        snapshots.MarkFundUnsupported(ValidIsin, "fixture unsupported");
        var unsupported = await SendGet(http, provisioned.Token, $"/api/funds/{ValidIsin}/status");
        var unsupportedJson = JsonDocument.Parse(await unsupported.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("unsupported", unsupportedJson.GetProperty("state").GetString());
        Assert.Equal("fixture unsupported", unsupportedJson.GetProperty("message").GetString());
        Assert.True(unsupportedJson.GetProperty("holdingsAvailable").GetBoolean());
        Assert.Equal(0, CountRows(host.DataDirectory, "fund_initial_retrieval_jobs"));
    }

    [Fact]
    public async Task ProcessKillImmediatelyAfterCommittedLegacyRegistration_PreservesRegistrationAndNextLazyRequestCreatesOneJob()
    {
        var sharedDataDirectory = NewSharedDataDirectory();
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
            var registeredLine = process.StandardOutput.ReadLineAsync();
            var completed = await Task.WhenAny(registeredLine, Task.Delay(TimeSpan.FromSeconds(10)));
            if (!ReferenceEquals(completed, registeredLine) || await registeredLine != "REGISTERED")
            {
                throw new InvalidOperationException("The registration crash probe did not reach its post-commit marker.");
            }

            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();

            using var host = CreateHost(dataDirectory: sharedDataDirectory);
            var provisioned = host.Clients.CreateClient("reader", [ClientScopes.DataRead]);
            using var http = host.Factory.CreateClient();
            var restarted = await SendGet(http, provisioned.Token, $"/api/funds/{ValidIsin}/status");
            Assert.Equal(HttpStatusCode.OK, restarted.StatusCode);
            var json = JsonDocument.Parse(await restarted.Content.ReadAsStringAsync()).RootElement;
            Assert.Equal("pending", json.GetProperty("state").GetString());
            Assert.Equal("initial-retrieval-queued", json.GetProperty("reasonCode").GetString());
            Assert.Equal(1, CountRows(sharedDataDirectory, "funds"));
            Assert.Equal(1, CountRows(sharedDataDirectory, "fund_initial_retrieval_jobs"));
            Assert.Equal(0, CountRows(sharedDataDirectory, "fund_snapshots"));
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync();
            }

            DeleteDirectory(sharedDataDirectory);
        }
    }

    [Fact]
    public async Task PersistenceFailure_ReturnsControlledUnavailableErrorInsteadOfFakePendingState()
    {
        using var host = CreateHost();
        var provisioned = host.Clients.CreateClient("reader", [ClientScopes.DataRead]);
        using var http = host.Factory.CreateClient();
        ExecuteSql(host.DataDirectory, "ALTER TABLE funds RENAME TO funds_unavailable");

        var response = await SendGet(http, provisioned.Token, $"/api/funds/{ValidIsin}/holdings");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("FUND_STORE_UNAVAILABLE", json.GetProperty("error").GetString());
        Assert.False(json.TryGetProperty("state", out _));
    }

    private static UpdateApiTestHost CreateHost(
        bool enableRetrieval = false,
        CountingEgressGateway? gateway = null,
        ControlledTimeProvider? clock = null,
        string? dataDirectory = null)
    {
        var additionalConfiguration = new Dictionary<string, string?>
        {
            ["Fondslupe:InitialRetrieval:Enabled"] = enableRetrieval ? "true" : "false",
            ["Fondslupe:InitialRetrieval:DueJobPollIntervalMilliseconds"] = "100",
        };
        if (dataDirectory is not null)
        {
            additionalConfiguration["Fondslupe:DataDirectory"] = dataDirectory;
        }

        return UpdateApiTestHost.Create(
            additionalConfiguration: additionalConfiguration,
            configureAdditionalServices: services =>
            {
                if (gateway is not null)
                {
                    services.RemoveAll<IIssuerEgressGateway>();
                    services.AddSingleton<IIssuerEgressGateway>(gateway);
                }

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

    private static async Task WaitUntilAsync(Func<bool> condition, string failureMessage)
    {
        var started = Stopwatch.StartNew();
        while (started.Elapsed < TimeSpan.FromSeconds(10))
        {
            if (condition())
            {
                return;
            }

            await Task.Delay(20);
        }

        Assert.True(condition(), failureMessage);
    }

    private static string NewSharedDataDirectory()
        => Path.Combine(Path.GetTempPath(), "fondslupe-step7-shared", Guid.NewGuid().ToString("N"));

    private static void DeleteDirectory(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static long CountRows(string dataDirectory, string table, string? whereClause = null)
    {
        using var connection = OpenDatabase(dataDirectory);
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(1) FROM {table}" + (whereClause is null ? string.Empty : $" WHERE {whereClause}");
        return (long)(command.ExecuteScalar() ?? 0L);
    }

    private static string ScalarText(string dataDirectory, string sql)
    {
        using var connection = OpenDatabase(dataDirectory);
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToString(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
    }

    private static void ExecuteSql(string dataDirectory, string sql)
    {
        using var connection = OpenDatabase(dataDirectory);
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
}
