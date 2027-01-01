using Fondslupe.Web.Holdings;
using Fondslupe.Web.Infrastructure;

namespace Fondslupe.Tests.Holdings;

internal sealed class ControlledTimeProvider(DateTimeOffset initialUtc) : TimeProvider
{
    private DateTimeOffset _now = initialUtc;

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan duration) => _now = _now.Add(duration);

    public void SetUtcNow(DateTimeOffset value) => _now = value;
}

internal static class SnapshotCoreTestHelpers
{
    public const string DefaultIsin = "IE00TEST0001";
    public const string SourceUrl = "fixture://issuer/holdings.csv";

    public static (HoldingsSnapshotService Service, ControlledTimeProvider Clock, Fondslupe.Web.Infrastructure.DatabaseInitializer Database) CreateHarness(
        string directory,
        SnapshotValidationOptions? options = null,
        DateTimeOffset? initialUtc = null)
    {
        var initializer = TestDatabase.CreateInitializer(directory);
        initializer.Initialize();
        var clock = new ControlledTimeProvider(initialUtc ?? new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero));
        return (new HoldingsSnapshotService(initializer, options ?? new SnapshotValidationOptions(), clock), clock, initializer);
    }

    public static SnapshotImport CreateImport(
        ControlledTimeProvider clock,
        string isin = DefaultIsin,
        SnapshotCoverage? coverage = null,
        string sourceKey = "fixture-source",
        string? sourceUrl = SourceUrl,
        IReadOnlyList<HoldingPosition>? positions = null,
        DateOnly? referenceDate = null,
        string issuerKey = "fixture-issuer",
        int positionCount = 2,
        decimal weightEach = 50m,
        bool sparsePositions = false)
    {
        var now = clock.GetUtcNow();
        return new SnapshotImport(
            isin,
            issuerKey,
            "Fixture Issuer",
            referenceDate ?? DateOnly.FromDateTime(now.UtcDateTime),
            now,
            sourceKey,
            sourceUrl,
            coverage ?? SnapshotCoverage.Full,
            positions ?? Positions(positionCount, weightEach, sparsePositions));
    }

    public static List<HoldingPosition> Positions(int count, decimal weightEach, bool sparse = false)
    {
        var positions = new List<HoldingPosition>();
        for (var index = 0; index < count; index++)
        {
            positions.Add(Position(weightEach, index, sparse));
        }

        return positions;
    }

    public static HoldingPosition Position(decimal weight, int index = 0, bool sparse = false)
    {
        if (sparse)
        {
            return new HoldingPosition(null, null, null, weight, null, null, null, null);
        }

        return new HoldingPosition(
            $"XS{index:D10}",
            $"Fixture position {index}",
            $"FIX{index}",
            weight,
            "DE",
            "Equity",
            "EUR",
            "Stock");
    }

    public static string GetSnapshotCrashProbePath()
    {
        var testOutputDirectory = new DirectoryInfo(AppContext.BaseDirectory);
        var configuration = testOutputDirectory.Parent?.Name ?? "Debug";
        var targetFramework = testOutputDirectory.Name;
        var repositoryRoot = testOutputDirectory.Parent?.Parent?.Parent?.Parent?.Parent?.FullName
            ?? throw new InvalidOperationException("The repository root could not be derived from the test output path.");
        var probeDll = Path.Combine(
            repositoryRoot,
            "tests",
            "Fondslupe.SnapshotCrashProbe",
            "bin",
            configuration,
            targetFramework,
            "Fondslupe.SnapshotCrashProbe.dll");
        Assert.True(File.Exists(probeDll), $"Snapshot crash probe assembly missing at '{probeDll}'. Build the solution before running tests.");
        return probeDll;
    }

    public static long ScalarInt64(Fondslupe.Web.Infrastructure.DatabaseInitializer database, string sql)
    {
        using var connection = database.OpenConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return (long)(command.ExecuteScalar() ?? 0L);
    }
}
