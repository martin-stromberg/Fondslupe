using Fondslupe.Web.Holdings;
using Microsoft.Extensions.Configuration;

namespace Fondslupe.Tests.Holdings;

public sealed class SnapshotValidationTests : TempDirectoryTest
{
    [Theory]
    [InlineData(4900, 4900, "IE00TEST0098")]
    [InlineData(5100, 5100, "IE00TEST0102")]
    public void FullCoverageWeightBoundary_IsInclusive(int firstWeightBasisPoints, int secondWeightBasisPoints, string isin)
    {
        var (service, clock, _) = SnapshotCoreTestHelpers.CreateHarness(Path.Combine(TempRoot, "weight-boundary", isin));
        var positions = new[]
        {
            SnapshotCoreTestHelpers.Position(firstWeightBasisPoints / 100m, 0),
            SnapshotCoreTestHelpers.Position(secondWeightBasisPoints / 100m, 1),
        };

        var result = service.ImportSnapshot(SnapshotCoreTestHelpers.CreateImport(clock, isin: isin, positions: positions));

        Assert.Equal(SnapshotImportOutcome.Accepted, result.Outcome);
    }

    [Theory]
    [InlineData(5000, 4799, "IE00TEST9799")]
    [InlineData(5100, 5101, "IE00TEST1021")]
    [InlineData(0, 0, "IE00TEST0000")]
    public void FullCoverageWeightOutsideToleranceOrZero_IsRejectedWithVisibleViolation(
        int firstWeightBasisPoints,
        int secondWeightBasisPoints,
        string isin)
    {
        var (service, clock, _) = SnapshotCoreTestHelpers.CreateHarness(Path.Combine(TempRoot, "weight-rejection", isin));
        var positions = new[]
        {
            SnapshotCoreTestHelpers.Position(firstWeightBasisPoints / 100m, 0),
            SnapshotCoreTestHelpers.Position(secondWeightBasisPoints / 100m, 1),
        };

        var result = service.ImportSnapshot(SnapshotCoreTestHelpers.CreateImport(clock, isin: isin, positions: positions));

        Assert.Equal(SnapshotImportOutcome.Rejected, result.Outcome);
        Assert.Equal("weight-sum-out-of-range", result.ViolationCode);
        Assert.Null(service.GetLatestValidSnapshot(isin));
        var rejection = Assert.Single(service.GetValidationEvents(isin));
        Assert.Equal("rejected", rejection.Outcome);
        Assert.Equal("weight-sum-out-of-range", rejection.ViolationCode);
    }

    [Fact]
    public void EmptyPositions_AreAlwaysRejectedEvenOnFirstSnapshot()
    {
        var (service, clock, _) = SnapshotCoreTestHelpers.CreateHarness(Path.Combine(TempRoot, "empty"));

        var result = service.ImportSnapshot(SnapshotCoreTestHelpers.CreateImport(clock, positions: Array.Empty<HoldingPosition>()));

        Assert.Equal(SnapshotImportOutcome.Rejected, result.Outcome);
        Assert.Equal("empty-positions", result.ViolationCode);
        Assert.Null(service.GetLatestValidSnapshot(SnapshotCoreTestHelpers.DefaultIsin));
    }

    [Fact]
    public void MissingSourceKey_IsRejectedBeforePersistence()
    {
        var (service, clock, _) = SnapshotCoreTestHelpers.CreateHarness(Path.Combine(TempRoot, "missing-source-key"));

        var result = service.ImportSnapshot(SnapshotCoreTestHelpers.CreateImport(clock, isin: "IE00TEST0002", sourceKey: " "));

        Assert.Equal("missing-source", result.ViolationCode);
        Assert.Null(service.GetLatestValidSnapshot("IE00TEST0002"));
    }

    [Fact]
    public void MissingSourceUrl_IsRejectedBeforePersistence()
    {
        var (service, clock, _) = SnapshotCoreTestHelpers.CreateHarness(Path.Combine(TempRoot, "missing-source-url"));

        var result = service.ImportSnapshot(SnapshotCoreTestHelpers.CreateImport(clock, isin: "IE00TEST0003", sourceUrl: null));

        Assert.Equal("missing-source", result.ViolationCode);
        Assert.Null(service.GetLatestValidSnapshot("IE00TEST0003"));
    }

    [Fact]
    public void FutureReferenceDate_IsRejected()
    {
        var initial = new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);
        var (service, clock, _) = SnapshotCoreTestHelpers.CreateHarness(Path.Combine(TempRoot, "future-date"), initialUtc: initial);
        var today = DateOnly.FromDateTime(initial.UtcDateTime);

        var result = service.ImportSnapshot(SnapshotCoreTestHelpers.CreateImport(clock, referenceDate: today.AddDays(1)));

        Assert.Equal("future-reference-date", result.ViolationCode);
    }

    [Fact]
    public void ExactlyTenCalendarDayOldReferenceDate_IsAccepted()
    {
        var initial = new DateTimeOffset(2026, 12, 31, 1, 0, 0, TimeSpan.Zero);
        var (service, clock, _) = SnapshotCoreTestHelpers.CreateHarness(Path.Combine(TempRoot, "date-boundary"), initialUtc: initial);
        var today = DateOnly.FromDateTime(initial.UtcDateTime);

        var result = service.ImportSnapshot(SnapshotCoreTestHelpers.CreateImport(clock, referenceDate: today.AddDays(-10)));

        Assert.Equal(SnapshotImportOutcome.Accepted, result.Outcome);
    }

    [Fact]
    public void ElevenCalendarDayOldReferenceDate_IsRejected()
    {
        var initial = new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);
        var (service, clock, _) = SnapshotCoreTestHelpers.CreateHarness(Path.Combine(TempRoot, "old-date"), initialUtc: initial);
        var today = DateOnly.FromDateTime(initial.UtcDateTime);

        var result = service.ImportSnapshot(SnapshotCoreTestHelpers.CreateImport(clock, referenceDate: today.AddDays(-11)));

        Assert.Equal("reference-date-too-old", result.ViolationCode);
    }

    [Fact]
    public void RowCountRule_FirstValidSnapshotHasNoBaseline()
    {
        var (service, clock, _) = SnapshotCoreTestHelpers.CreateHarness(Path.Combine(TempRoot, "first-row"));
        var import = SnapshotCoreTestHelpers.CreateImport(
            clock,
            coverage: SnapshotCoverage.Partial("profile"),
            positionCount: 1,
            weightEach: 12.5m);

        var result = service.ImportSnapshot(import);

        Assert.Equal(SnapshotImportOutcome.Accepted, result.Outcome);
        Assert.Null(result.Metrics["baselinePositionCount"]);
    }

    [Fact]
    public void RowCountRule_ExactlyFiftyPercentChange_IsAccepted()
    {
        var (service, clock, _) = SnapshotCoreTestHelpers.CreateHarness(Path.Combine(TempRoot, "row-exact"));
        var coverage = SnapshotCoverage.Partial("profile");
        var first = service.ImportSnapshot(SnapshotCoreTestHelpers.CreateImport(clock, coverage: coverage, positionCount: 2, weightEach: 10m));
        Assert.Equal(SnapshotImportOutcome.Accepted, first.Outcome);

        var second = service.ImportSnapshot(SnapshotCoreTestHelpers.CreateImport(clock, coverage: coverage, positionCount: 1, weightEach: 10m));

        Assert.Equal(SnapshotImportOutcome.Accepted, second.Outcome);
        Assert.Equal(50.00m, second.Metrics["rowCountDeviationPercent"]);
    }

    [Fact]
    public void RowCountRule_StrictlyMoreThanFiftyPercent_IsSuspiciousAndRejected()
    {
        var (service, clock, _) = SnapshotCoreTestHelpers.CreateHarness(Path.Combine(TempRoot, "row-reject"));
        var coverage = SnapshotCoverage.Partial("profile");
        var first = service.ImportSnapshot(SnapshotCoreTestHelpers.CreateImport(clock, coverage: coverage, positionCount: 4, weightEach: 10m));
        Assert.Equal(SnapshotImportOutcome.Accepted, first.Outcome);

        var second = service.ImportSnapshot(SnapshotCoreTestHelpers.CreateImport(clock, coverage: coverage, positionCount: 1, weightEach: 10m));

        Assert.Equal(SnapshotImportOutcome.Rejected, second.Outcome);
        Assert.Equal("suspicious-row-count-change", second.ViolationCode);
        Assert.Contains("suspicious", second.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(75.00m, second.Metrics["rowCountDeviationPercent"]);
        var events = service.GetValidationEvents(SnapshotCoreTestHelpers.DefaultIsin);
        Assert.Equal(2, events.Count);
        Assert.Equal("suspicious-row-count-change", events[0].ViolationCode);
    }

    [Fact]
    public void RowCountRule_PartialCoverageComparesOnlySameSourceAndSameProfile()
    {
        var (service, clock, _) = SnapshotCoreTestHelpers.CreateHarness(Path.Combine(TempRoot, "row-partial-scope"));
        var coverage = SnapshotCoverage.Partial("mirror-profile");
        var initial = service.ImportSnapshot(SnapshotCoreTestHelpers.CreateImport(
            clock,
            coverage: coverage,
            sourceKey: "source-a",
            positionCount: 4,
            weightEach: 10m));
        Assert.Equal(SnapshotImportOutcome.Accepted, initial.Outcome);

        var otherSource = service.ImportSnapshot(SnapshotCoreTestHelpers.CreateImport(
            clock,
            coverage: coverage,
            sourceKey: "source-b",
            sourceUrl: "fixture://issuer/other-source.csv",
            positionCount: 1,
            weightEach: 10m));
        var otherProfile = service.ImportSnapshot(SnapshotCoreTestHelpers.CreateImport(
            clock,
            coverage: SnapshotCoverage.Partial("other-profile"),
            sourceKey: "source-a",
            positionCount: 1,
            weightEach: 10m));

        Assert.Equal(SnapshotImportOutcome.Accepted, otherSource.Outcome);
        Assert.Equal(SnapshotImportOutcome.Accepted, otherProfile.Outcome);

        var sameSourceAndProfile = service.ImportSnapshot(SnapshotCoreTestHelpers.CreateImport(
            clock,
            coverage: coverage,
            sourceKey: "source-a",
            positionCount: 1,
            weightEach: 10m));

        Assert.Equal(SnapshotImportOutcome.Rejected, sameSourceAndProfile.Outcome);
        Assert.Equal("suspicious-row-count-change", sameSourceAndProfile.ViolationCode);
    }

    [Fact]
    public void RowCountRule_FullCoverageUsesTheCanonicalProfileAcrossSources()
    {
        var (service, clock, _) = SnapshotCoreTestHelpers.CreateHarness(Path.Combine(TempRoot, "row-full-scope"));
        var initial = service.ImportSnapshot(SnapshotCoreTestHelpers.CreateImport(
            clock,
            sourceKey: "full-source-a",
            positionCount: 4,
            weightEach: 25m));
        Assert.Equal(SnapshotImportOutcome.Accepted, initial.Outcome);

        var otherFullSource = service.ImportSnapshot(SnapshotCoreTestHelpers.CreateImport(
            clock,
            sourceKey: "full-source-b",
            sourceUrl: "fixture://issuer/other-full-source.csv",
            positionCount: 1,
            weightEach: 100m));

        Assert.Equal(SnapshotImportOutcome.Rejected, otherFullSource.Outcome);
        Assert.Equal("suspicious-row-count-change", otherFullSource.ViolationCode);
    }

    [Fact]
    public void ValidationOptions_Defaults_AreBindingProjectAcceptanceValues()
    {
        var defaults = SnapshotValidationOptions.Load(configuration: null);

        Assert.Equal(98m, defaults.FullCoverageMinimumWeightPercent);
        Assert.Equal(102m, defaults.FullCoverageMaximumWeightPercent);
        Assert.Equal(10, defaults.ReferenceDataMaximumAgeDays);
        Assert.Equal(72, defaults.StaleAfterHours);
    }

    [Fact]
    public void ValidationOptions_CustomConfiguration_IsLoaded()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Fondslupe:SnapshotValidation:FullCoverageMinimumWeightPercent"] = "90",
            ["Fondslupe:SnapshotValidation:FullCoverageMaximumWeightPercent"] = "110",
            ["Fondslupe:SnapshotValidation:ReferenceDataMaximumAgeDays"] = "1",
            ["Fondslupe:SnapshotValidation:StaleAfterHours"] = "3",
        }).Build();

        var custom = SnapshotValidationOptions.Load(configuration);

        Assert.Equal(90m, custom.FullCoverageMinimumWeightPercent);
        Assert.Equal(110m, custom.FullCoverageMaximumWeightPercent);
        Assert.Equal(1, custom.ReferenceDataMaximumAgeDays);
        Assert.Equal(3, custom.StaleAfterHours);
    }

    [Fact]
    public void ValidationOptions_MinimumAboveMaximum_IsRejected()
    {
        var options = new SnapshotValidationOptions
        {
            FullCoverageMinimumWeightPercent = 103m,
            FullCoverageMaximumWeightPercent = 102m,
        };

        Assert.Throws<InvalidOperationException>(() => options.Validate());
    }

    [Fact]
    public void CustomValidationOptions_AreAppliedByService()
    {
        var options = new SnapshotValidationOptions
        {
            FullCoverageMinimumWeightPercent = 90m,
            FullCoverageMaximumWeightPercent = 110m,
            ReferenceDataMaximumAgeDays = 1,
            StaleAfterHours = 3,
        };
        var initial = new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);
        var (service, clock, _) = SnapshotCoreTestHelpers.CreateHarness(Path.Combine(TempRoot, "custom-options"), options, initial);
        var today = DateOnly.FromDateTime(initial.UtcDateTime);

        var wideWeight = service.ImportSnapshot(SnapshotCoreTestHelpers.CreateImport(
            clock,
            positions: new[] { SnapshotCoreTestHelpers.Position(47.5m, 0), SnapshotCoreTestHelpers.Position(47.5m, 1) }));
        var tooOldForCustomRule = service.ImportSnapshot(SnapshotCoreTestHelpers.CreateImport(
            clock,
            isin: "IE00TESTAGE1",
            referenceDate: today.AddDays(-2)));

        Assert.Equal(SnapshotImportOutcome.Accepted, wideWeight.Outcome);
        Assert.Equal("reference-date-too-old", tooOldForCustomRule.ViolationCode);
    }
}
