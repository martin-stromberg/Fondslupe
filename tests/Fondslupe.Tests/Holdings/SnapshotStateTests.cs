using Fondslupe.Web.Holdings;

namespace Fondslupe.Tests.Holdings;

public sealed class SnapshotStateTests : TempDirectoryTest
{
    [Fact]
    public void FundState_PendingAvailableStaleAndRefreshRecovery_AreDeterministic()
    {
        var (service, clock, _) = SnapshotCoreTestHelpers.CreateHarness(Path.Combine(TempRoot, "state-lifecycle"));
        service.EnsureFund(SnapshotCoreTestHelpers.DefaultIsin, "fixture-issuer", "Fixture Issuer");

        var pending = service.GetFundState(SnapshotCoreTestHelpers.DefaultIsin);
        Assert.Equal(FundDataState.Pending, pending.State);
        Assert.Equal("pending", pending.StateName);
        Assert.Null(pending.LatestValidSnapshotId);

        var import = SnapshotCoreTestHelpers.CreateImport(clock);
        var accepted = service.ImportSnapshot(import);
        Assert.Equal(SnapshotImportOutcome.Accepted, accepted.Outcome);
        var available = service.GetFundState(SnapshotCoreTestHelpers.DefaultIsin);
        Assert.Equal(FundDataState.Available, available.State);
        Assert.Equal("available", available.StateName);
        Assert.Equal(accepted.SnapshotId, available.LatestValidSnapshotId);

        clock.Advance(TimeSpan.FromHours(71).Add(TimeSpan.FromMinutes(59)));
        var rejectedShortlyBeforeBoundary = service.ImportSnapshot(SnapshotCoreTestHelpers.CreateImport(clock, positions: Array.Empty<HoldingPosition>()));
        Assert.Equal(SnapshotImportOutcome.Rejected, rejectedShortlyBeforeBoundary.Outcome);
        var beforeBoundary = service.GetFundState(SnapshotCoreTestHelpers.DefaultIsin);
        Assert.Equal(FundDataState.Available, beforeBoundary.State);

        clock.Advance(TimeSpan.FromMinutes(1));
        var atBoundary = service.GetFundState(SnapshotCoreTestHelpers.DefaultIsin);
        Assert.Equal(FundDataState.Stale, atBoundary.State);
        Assert.Equal("stale", atBoundary.StateName);
        Assert.Equal(accepted.SnapshotId, atBoundary.LatestValidSnapshotId);

        var refresh = service.ImportSnapshot(import);
        Assert.Equal(SnapshotImportOutcome.AcceptedExisting, refresh.Outcome);
        var refreshed = service.GetFundState(SnapshotCoreTestHelpers.DefaultIsin);
        Assert.Equal(FundDataState.Available, refreshed.State);
        Assert.NotNull(refreshed.LastSuccessfulValidationAtUtc);
    }

    [Fact]
    public void UnsupportedFundOrIssuer_HasPriorityAndDoesNotEraseSnapshotReadability()
    {
        var (service, clock, _) = SnapshotCoreTestHelpers.CreateHarness(Path.Combine(TempRoot, "unsupported"));
        var fundImport = SnapshotCoreTestHelpers.CreateImport(clock, isin: "IE00TESTU01");
        var accepted = service.ImportSnapshot(fundImport);
        service.MarkFundUnsupported("IE00TESTU01", "issuer fixture is outside adapter support");

        var unsupported = service.GetFundState("IE00TESTU01");

        Assert.Equal(FundDataState.Unsupported, unsupported.State);
        Assert.Equal("unsupported", unsupported.StateName);
        Assert.Contains("outside adapter support", unsupported.Reason, StringComparison.Ordinal);
        Assert.NotNull(service.GetSnapshot(accepted.SnapshotId!.Value));

        service.ImportSnapshot(SnapshotCoreTestHelpers.CreateImport(clock, isin: "IE00TESTU02", issuerKey: "issuer-to-block"));
        service.MarkIssuerUnsupported("issuer-to-block", "Issuer To Block");
        var issuerUnsupported = service.GetFundState("IE00TESTU02");
        Assert.Equal(FundDataState.Unsupported, issuerUnsupported.State);
    }

    [Fact]
    public void CustomStaleThreshold_IsAppliedAtBoundary()
    {
        var options = new SnapshotValidationOptions { StaleAfterHours = 2 };
        var (service, clock, _) = SnapshotCoreTestHelpers.CreateHarness(Path.Combine(TempRoot, "custom-stale"), options);
        service.ImportSnapshot(SnapshotCoreTestHelpers.CreateImport(clock));

        clock.Advance(TimeSpan.FromHours(1).Add(TimeSpan.FromMinutes(59)));
        Assert.Equal(FundDataState.Available, service.GetFundState(SnapshotCoreTestHelpers.DefaultIsin).State);
        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(FundDataState.Stale, service.GetFundState(SnapshotCoreTestHelpers.DefaultIsin).State);
    }

    [Fact]
    public void RejectedValidationAlone_NeverProducesStaleBeforeSuccessfulRefreshDeadline()
    {
        var (service, clock, _) = SnapshotCoreTestHelpers.CreateHarness(Path.Combine(TempRoot, "failure-not-stale"));
        service.ImportSnapshot(SnapshotCoreTestHelpers.CreateImport(clock));

        clock.Advance(TimeSpan.FromHours(24));
        var firstFailure = service.ImportSnapshot(SnapshotCoreTestHelpers.CreateImport(clock, positions: Array.Empty<HoldingPosition>()));
        clock.Advance(TimeSpan.FromHours(24));
        var secondFailure = service.ImportSnapshot(SnapshotCoreTestHelpers.CreateImport(clock, positions: Array.Empty<HoldingPosition>()));

        Assert.Equal(SnapshotImportOutcome.Rejected, firstFailure.Outcome);
        Assert.Equal(SnapshotImportOutcome.Rejected, secondFailure.Outcome);
        Assert.Equal(FundDataState.Available, service.GetFundState(SnapshotCoreTestHelpers.DefaultIsin).State);

        clock.Advance(TimeSpan.FromHours(24));
        Assert.Equal(FundDataState.Stale, service.GetFundState(SnapshotCoreTestHelpers.DefaultIsin).State);
    }

    [Fact]
    public void LazyApiStateAndJobEnums_HaveExplicitWireCoverage()
    {
        var now = new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);
        Assert.Equal("in-progress", new FundStateSnapshot("IE00TEST0001", FundDataState.InProgress, "running", now, null, null, null).StateName);
        Assert.Equal("failed", new FundStateSnapshot("IE00TEST0001", FundDataState.Failed, "failed", now, null, null, null).StateName);
        Assert.Equal(
            [
                InitialRetrievalJobState.Queued,
                InitialRetrievalJobState.Running,
                InitialRetrievalJobState.Succeeded,
                InitialRetrievalJobState.Failed,
                InitialRetrievalJobState.Unsupported,
            ],
            Enum.GetValues<InitialRetrievalJobState>());
    }
}
