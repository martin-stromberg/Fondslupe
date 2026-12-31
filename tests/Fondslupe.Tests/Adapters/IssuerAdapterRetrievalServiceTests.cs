using Fondslupe.Tests.Holdings;
using Fondslupe.Web.Adapters;
using Fondslupe.Web.Holdings;

namespace Fondslupe.Tests.Adapters;

/// <summary>
/// Headless execution path verification against the real validation/persistence core with
/// isolated SQLite databases, controlled time and gateway testdoubles (AK 6.6, fault injections).
/// </summary>
public sealed class IssuerAdapterRetrievalServiceTests
{
    private static readonly DateTimeOffset FreshTime = new(2026, 12, 12, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset CaptureDate = new(2026, 12, 31, 8, 0, 0, TimeSpan.Zero);

    private sealed record Harness(
        IssuerAdapterRetrievalService Service,
        HoldingsSnapshotService Snapshots,
        ControlledTimeProvider Clock,
        CountingEgressGateway Gateway,
        ListLogger<IssuerAdapterRetrievalService> Logger);

    private static Harness CreateHarness(string directory, CountingEgressGateway gateway, DateTimeOffset? initialUtc = null)
    {
        var (snapshots, clock, _) = SnapshotCoreTestHelpers.CreateHarness(directory, initialUtc: initialUtc ?? FreshTime);
        var adapter = new HsbcHoldingsAdapter(clock);
        var resolver = new IssuerAdapterResolver(new IIssuerHoldingsAdapter[] { adapter });
        var logger = new ListLogger<IssuerAdapterRetrievalService>();
        var service = new IssuerAdapterRetrievalService(snapshots, resolver, gateway, logger);
        return new Harness(service, snapshots, clock, gateway, logger);
    }

    private static string NewDirectory()
 => Path.Combine(Path.GetTempPath(), "fondslupe-adapter-tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task SuccessfulRetrieval_ImportsValidatedSnapshotWithProvenanceAndProtocol()
    {
        var harness = CreateHarness(NewDirectory(), CountingEgressGateway.ReturningFixture(AdapterFixture.GoldenFile));

        var result = await harness.Service.RetrieveOnceAsync(HsbcHoldingsAdapter.VerificationIsin);

        Assert.Equal(AdapterRetrievalOutcome.Imported, result.Outcome);
        Assert.NotNull(result.SnapshotId);
        Assert.Equal("hsbc-xls-holdings", result.AdapterName);
        Assert.Equal(1, harness.Gateway.CallCount);

        var stored = harness.Snapshots.GetLatestValidSnapshot(HsbcHoldingsAdapter.VerificationIsin);
        Assert.NotNull(stored);
        Assert.Equal(new DateOnly(2026, 12, 9), stored!.IssuerReferenceDate);
        Assert.Equal(AdapterFixture.DocumentedSourceUrl(), stored.SourceUrl);
        Assert.Equal("hsbc", stored.SourceKey);
        Assert.True(stored.Coverage.IsFull);
        Assert.Equal(1290, stored.Positions.Count);
        var first = stored.Positions[0];
        Assert.Equal("Apple Inc", first.Name);
        Assert.Equal(5.95402m, first.WeightPercent);
        Assert.Null(first.Ticker);
        Assert.Null(first.Sector);
        Assert.Null(first.AssetClass);

        // Headless execution protocol: start and completion are logged.
        Assert.Contains(harness.Logger.Entries, entry => entry.Message.Contains("Adapter retrieval started", StringComparison.Ordinal));
        Assert.Contains(harness.Logger.Entries, entry => entry.Message.Contains("completed", StringComparison.Ordinal));
    }

    [Fact]
    public async Task StaleFixtureAtCaptureDate_IsRejectedByMandatoryValidation()
    {
        // The recorded fixture carries reference date 2026-12-09. At the capture date 2026-12-31 the
        // 10-calendar-day freshness window is exceeded: validation must reject instead of accepting staleness.
        var harness = CreateHarness(NewDirectory(), CountingEgressGateway.ReturningFixture(AdapterFixture.GoldenFile), initialUtc: CaptureDate);

        var result = await harness.Service.RetrieveOnceAsync(HsbcHoldingsAdapter.VerificationIsin);

        Assert.Equal(AdapterRetrievalOutcome.ValidationRejected, result.Outcome);
        Assert.Equal("reference-date-too-old", result.ErrorCode);
        Assert.Null(harness.Snapshots.GetLatestValidSnapshot(HsbcHoldingsAdapter.VerificationIsin));
        Assert.Equal(1, harness.Gateway.CallCount);
    }

    [Fact]
    public async Task RejectedReimport_LeavesExistingValidSnapshotUnchanged()
    {
        var directory = NewDirectory();
        var gateway = CountingEgressGateway.ReturningFixture(AdapterFixture.GoldenFile);
        var harness = CreateHarness(directory, gateway, initialUtc: FreshTime);

        var first = await harness.Service.RetrieveOnceAsync(HsbcHoldingsAdapter.VerificationIsin);
        Assert.Equal(AdapterRetrievalOutcome.Imported, first.Outcome);
        var snapshotId = first.SnapshotId;

        // Same source content, but now outside the freshness window: rejected without touching history.
        harness.Clock.SetUtcNow(CaptureDate);
        var second = await harness.Service.RetrieveOnceAsync(HsbcHoldingsAdapter.VerificationIsin);

        Assert.Equal(AdapterRetrievalOutcome.ValidationRejected, second.Outcome);
        var stored = harness.Snapshots.GetLatestValidSnapshot(HsbcHoldingsAdapter.VerificationIsin);
        Assert.NotNull(stored);
        Assert.Equal(snapshotId, stored!.Id);
        Assert.Equal(1290, stored.Positions.Count);
    }

    [Fact]
    public async Task UnknownIssuer_IsMarkedUnsupportedWithoutAnyGatewayCall()
    {
        var harness = CreateHarness(NewDirectory(), CountingEgressGateway.ReturningFixture(AdapterFixture.GoldenFile));

        var result = await harness.Service.RetrieveOnceAsync("US0378331005");

        Assert.Equal(AdapterRetrievalOutcome.Unsupported, result.Outcome);
        Assert.Equal(0, harness.Gateway.CallCount);
        var state = harness.Snapshots.GetFundState("US0378331005");
        Assert.Equal(FundDataState.Unsupported, state.State);
    }

    [Fact]
    public async Task InvalidIsin_IsRejectedBeforeResolutionOrNetwork()
    {
        var harness = CreateHarness(NewDirectory(), CountingEgressGateway.ReturningFixture(AdapterFixture.GoldenFile));

        var result = await harness.Service.RetrieveOnceAsync("XX0000000000");

        Assert.Equal(AdapterRetrievalOutcome.InvalidIsin, result.Outcome);
        Assert.Equal(0, harness.Gateway.CallCount);
    }

    [Fact]
    public async Task AdapterTimeoutFailure_PersistsNothingAndDoesNotRetry()
    {
        var harness = CreateHarness(NewDirectory(), CountingEgressGateway.Throwing("egress-timeout", "timeout"));

        var result = await harness.Service.RetrieveOnceAsync(HsbcHoldingsAdapter.VerificationIsin);

        Assert.Equal(AdapterRetrievalOutcome.AdapterFailed, result.Outcome);
        Assert.Equal("egress-timeout", result.ErrorCode);
        Assert.Equal(1, harness.Gateway.CallCount);
        Assert.Null(harness.Snapshots.GetLatestValidSnapshot(HsbcHoldingsAdapter.VerificationIsin));
    }

    [Fact]
    public async Task StructurallyChangedFixture_ResultsInControlledAdapterFailure()
    {
        var harness = CreateHarness(NewDirectory(), CountingEgressGateway.ReturningFixture(AdapterFixture.ChangedColumnsFile));

        var result = await harness.Service.RetrieveOnceAsync(HsbcHoldingsAdapter.VerificationIsin);

        Assert.Equal(AdapterRetrievalOutcome.AdapterFailed, result.Outcome);
        Assert.Equal("changed-columns", result.ErrorCode);
        Assert.Null(harness.Snapshots.GetLatestValidSnapshot(HsbcHoldingsAdapter.VerificationIsin));
    }

    [Fact]
    public async Task EmptyTableFixture_ResultsInControlledAdapterFailure()
    {
        var harness = CreateHarness(NewDirectory(), CountingEgressGateway.ReturningFixture(AdapterFixture.EmptyTableFile));

        var result = await harness.Service.RetrieveOnceAsync(HsbcHoldingsAdapter.VerificationIsin);

        Assert.Equal(AdapterRetrievalOutcome.AdapterFailed, result.Outcome);
        Assert.Equal("empty-table", result.ErrorCode);
    }

    [Fact]
    public async Task ExactDuplicateReimport_DoesNotAppendSecondSnapshot()
    {
        var directory = NewDirectory();
        var gateway = CountingEgressGateway.ReturningFixture(AdapterFixture.GoldenFile);
        var harness = CreateHarness(directory, gateway, initialUtc: FreshTime);

        var first = await harness.Service.RetrieveOnceAsync(HsbcHoldingsAdapter.VerificationIsin);
        harness.Clock.Advance(TimeSpan.FromHours(1));
        var second = await harness.Service.RetrieveOnceAsync(HsbcHoldingsAdapter.VerificationIsin);

        Assert.Equal(AdapterRetrievalOutcome.Imported, first.Outcome);
        Assert.Equal(AdapterRetrievalOutcome.Imported, second.Outcome);
        Assert.Equal(first.SnapshotId, second.SnapshotId);
        Assert.Equal(2, harness.Gateway.CallCount);
    }
}
