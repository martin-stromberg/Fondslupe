using Fondslupe.Web.Holdings;
using Fondslupe.Web.Infrastructure;

namespace Fondslupe.Tests.Holdings;

public sealed class InitialRetrievalJobStoreRetryPolicyTests : TempDirectoryTest
{
    private const string ValidIsin = "IE00B4X9L533";

    [Fact]
    public void CrashRecovery_UsesBackoffAndStopsAtFiveInterruptedAttempts()
    {
        var (jobs, clock, _) = CreateJobHarness(out _);
        jobs.EnsureJob(ValidIsin);

        var first = jobs.ClaimNextQueued();
        Assert.NotNull(first);
        Assert.Equal(1, first.Attempts);
        Assert.Equal(1, jobs.RecoverInterruptedJobs());
        var afterFirstRecovery = jobs.GetJob(ValidIsin);
        Assert.NotNull(afterFirstRecovery);
        Assert.Equal(InitialRetrievalJobState.Queued, afterFirstRecovery.State);
        Assert.Null(afterFirstRecovery.NextRetryAtUtc);
        Assert.Equal(1, afterFirstRecovery.ConsecutiveCrashRecoveries);

        var second = jobs.ClaimNextQueued();
        Assert.NotNull(second);
        Assert.Equal(2, second.Attempts);
        Assert.Equal(1, jobs.RecoverInterruptedJobs());
        var delayed = jobs.GetJob(ValidIsin);
        Assert.NotNull(delayed);
        Assert.Equal(InitialRetrievalJobState.Queued, delayed.State);
        Assert.Equal(clock.GetUtcNow().AddMinutes(5), delayed.NextRetryAtUtc);
        Assert.Null(jobs.ClaimNextQueued());

        clock.Advance(TimeSpan.FromMinutes(5).Add(TimeSpan.FromSeconds(1)));
        Assert.NotNull(jobs.ClaimNextQueued());
        Assert.Equal(1, jobs.RecoverInterruptedJobs());
        clock.Advance(TimeSpan.FromMinutes(15).Add(TimeSpan.FromSeconds(1)));
        Assert.NotNull(jobs.ClaimNextQueued());
        Assert.Equal(1, jobs.RecoverInterruptedJobs());
        clock.Advance(TimeSpan.FromHours(1).Add(TimeSpan.FromSeconds(1)));
        var fifth = jobs.ClaimNextQueued();
        Assert.NotNull(fifth);
        Assert.Equal(5, fifth.Attempts);

        Assert.Equal(1, jobs.RecoverInterruptedJobs());
        var exhausted = jobs.GetJob(ValidIsin);
        Assert.NotNull(exhausted);
        Assert.Equal(InitialRetrievalJobState.Failed, exhausted.State);
        Assert.Equal("crash-recovery-attempts-exhausted", exhausted.LastErrorCode);
        Assert.True(exhausted.RetryExhausted);
        Assert.Null(exhausted.NextRetryAtUtc);
        Assert.Equal(5, exhausted.Attempts);
        Assert.Null(jobs.ClaimNextQueued());

        clock.Advance(TimeSpan.FromDays(30));
        Assert.Equal(0, jobs.RearmDueFailedJobs());
        Assert.Equal(InitialRetrievalJobState.Failed, jobs.GetJob(ValidIsin)?.State);
    }

    [Fact]
    public void ControlledFailureRetryChain_HasBackoffAndFortyAttemptCeiling()
    {
        var (jobs, clock, _) = CreateJobHarness(out var database);
        var scheduled = jobs.EnsureJob(ValidIsin);
        var claimed = jobs.ClaimNextQueued();
        Assert.NotNull(claimed);

        jobs.MarkFailed(claimed.Id, "reference-date-too-old", "stale source", "fixture-adapter");
        var firstFailure = jobs.GetJob(ValidIsin);
        Assert.NotNull(firstFailure);
        Assert.Equal(1, firstFailure.ConsecutiveFailures);
        Assert.False(firstFailure.RetryExhausted);
        Assert.Equal(clock.GetUtcNow().AddHours(1), firstFailure.NextRetryAtUtc);
        Assert.Equal(0, jobs.RearmDueFailedJobs());

        clock.Advance(TimeSpan.FromHours(1).Add(TimeSpan.FromSeconds(1)));
        Assert.Equal(1, jobs.RearmDueFailedJobs());
        var rearmed = jobs.GetJob(ValidIsin);
        Assert.NotNull(rearmed);
        var rearmedDisclosure = FundRetrievalDisclosure.LazyInitialRetrieval(rearmed);
        Assert.True(rearmedDisclosure.IssuerRequestTriggered);
        Assert.Equal(1, rearmedDisclosure.Attempts);
        Assert.Equal("reference-date-too-old", rearmedDisclosure.LastErrorCode);
        Assert.Contains("queued again", rearmedDisclosure.Message, StringComparison.Ordinal);
        var secondClaim = jobs.ClaimNextQueued();
        Assert.NotNull(secondClaim);
        Assert.Equal(2, secondClaim.Attempts);
        jobs.MarkFailed(secondClaim.Id, "reference-date-too-old", "stale source", "fixture-adapter");
        var secondFailure = jobs.GetJob(ValidIsin);
        Assert.NotNull(secondFailure);
        Assert.Equal(2, secondFailure.ConsecutiveFailures);
        Assert.Equal(clock.GetUtcNow().AddHours(2), secondFailure.NextRetryAtUtc);

        clock.Advance(TimeSpan.FromHours(2).Add(TimeSpan.FromSeconds(1)));
        Assert.Equal(1, jobs.RearmDueFailedJobs());
        var finalClaim = jobs.ClaimNextQueued();
        Assert.NotNull(finalClaim);
        ExecuteSql(database, $"UPDATE fund_initial_retrieval_jobs SET consecutive_failures = 39 WHERE id = {finalClaim.Id};");
        jobs.MarkFailed(finalClaim.Id, "reference-date-too-old", "still stale", "fixture-adapter");

        var exhausted = jobs.GetJob(ValidIsin);
        Assert.NotNull(exhausted);
        Assert.Equal(InitialRetrievalJobState.Failed, exhausted.State);
        Assert.Equal(40, exhausted.ConsecutiveFailures);
        Assert.True(exhausted.RetryExhausted);
        Assert.Equal("retry-attempts-exhausted", exhausted.LastErrorCode);
        Assert.Contains("reference-date-too-old", exhausted.LastErrorMessage);
        Assert.Null(exhausted.NextRetryAtUtc);

        clock.Advance(TimeSpan.FromDays(365));
        Assert.Equal(0, jobs.RearmDueFailedJobs());
        Assert.Equal(InitialRetrievalJobState.Failed, jobs.GetJob(ValidIsin)?.State);
    }

    [Fact]
    public void LegacyFailedJobWithoutRetryTimestamp_IsRearmedOnceAtUpgradeBoundary()
    {
        var (jobs, _, _) = CreateJobHarness(out var database);
        jobs.EnsureJob(ValidIsin);
        var claimed = jobs.ClaimNextQueued();
        Assert.NotNull(claimed);
        jobs.MarkFailed(claimed.Id, "reference-date-too-old", "legacy stale source", "fixture-adapter");
        ExecuteSql(database, $"UPDATE fund_initial_retrieval_jobs SET next_retry_at_utc = NULL WHERE id = {claimed.Id};");

        Assert.Equal(1, jobs.RearmDueFailedJobs());

        var rearmed = jobs.GetJob(ValidIsin);
        Assert.NotNull(rearmed);
        Assert.Equal(InitialRetrievalJobState.Queued, rearmed.State);
        Assert.Null(rearmed.NextRetryAtUtc);
        Assert.Equal(0, jobs.RearmDueFailedJobs());
    }

    [Fact]
    public void HistoricalValidationRejectionBeforeAttemptStart_IsNotMisattributedToRecoveredJob()
    {
        var (jobs, clock, snapshots) = CreateJobHarness(out _);
        var staleImport = SnapshotCoreTestHelpers.CreateImport(
            clock,
            ValidIsin,
            referenceDate: DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime).AddDays(-30));
        Assert.Equal(SnapshotImportOutcome.Rejected, snapshots.ImportSnapshot(staleImport).Outcome);

        clock.Advance(TimeSpan.FromHours(1));
        jobs.EnsureJob(ValidIsin);
        var claimed = jobs.ClaimNextQueued();
        Assert.NotNull(claimed);
        Assert.Equal(1, jobs.RecoverInterruptedJobs());

        var recovered = jobs.GetJob(ValidIsin);
        Assert.NotNull(recovered);
        Assert.Equal(InitialRetrievalJobState.Queued, recovered.State);
        Assert.Equal("process-restart-during-retrieval", recovered.LastErrorCode);
        Assert.Equal(1, recovered.ConsecutiveCrashRecoveries);
    }

    private (FundInitialRetrievalJobStore Jobs, ControlledTimeProvider Clock, HoldingsSnapshotService Snapshots) CreateJobHarness(out DatabaseInitializer database)
    {
        var directory = Path.Combine(TempRoot, Guid.NewGuid().ToString("N"));
        database = TestDatabase.CreateInitializer(directory);
        database.Initialize();
        var clock = new ControlledTimeProvider(new DateTimeOffset(2026, 12, 31, 8, 0, 0, TimeSpan.Zero));
        var snapshots = new HoldingsSnapshotService(database, new SnapshotValidationOptions(), clock);
        return (new FundInitialRetrievalJobStore(database, snapshots, clock), clock, snapshots);
    }

    private static void ExecuteSql(DatabaseInitializer database, string sql)
    {
        using var connection = database.OpenConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
