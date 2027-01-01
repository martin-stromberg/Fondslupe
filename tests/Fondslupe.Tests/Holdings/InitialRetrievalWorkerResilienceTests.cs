using Fondslupe.Tests.Adapters;
using Fondslupe.Web.Adapters;
using Fondslupe.Web.Holdings;
using Fondslupe.Web.Infrastructure;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fondslupe.Tests.Holdings;

public sealed class InitialRetrievalWorkerResilienceTests : TempDirectoryTest
{
    private const string ValidIsin = "IE00B4X9L533";

    [Fact]
    public async Task WorkerSurvivesTransientDatabaseLockSaturationAndResumesAfterRelease()
    {
        // Regression probe of the independent acceptance finding: a database held under a durable
        // write lock beyond the busy timeout produced an unhandled SqliteException in the worker,
        // which the default BackgroundService behavior turns into a host stop. The worker must
        // instead treat SQLITE_BUSY as transient, defer to the next poll cycle and resume once the
        // saturation ends. The busy timeout is shortened to one second so the bounded probe does not
        // wait out the production thirty seconds.
        var directory = Path.Combine(TempRoot, Guid.NewGuid().ToString("N"));
        var database = TestDatabase.CreateInitializer(
            directory,
            new Dictionary<string, string?> { ["Fondslupe:DatabaseBusyTimeoutSeconds"] = "1" });
        database.Initialize();
        var clock = new ControlledTimeProvider(new DateTimeOffset(2026, 12, 31, 8, 0, 0, TimeSpan.Zero));
        var snapshots = new HoldingsSnapshotService(database, new SnapshotValidationOptions(), clock);
        var jobs = new FundInitialRetrievalJobStore(database, snapshots, clock);
        jobs.EnsureJob(ValidIsin);

        var scheduler = new FundInitialRetrievalScheduler(jobs);
        var retrieval = new IssuerAdapterRetrievalService(
            snapshots,
            new IssuerAdapterResolver([]),
            CountingEgressGateway.Throwing("no-network-in-tests", "no network in tests"),
            NullLogger<IssuerAdapterRetrievalService>.Instance);
        var worker = new InitialFundRetrievalHostedService(
            jobs,
            scheduler,
            snapshots,
            retrieval,
            new InitialRetrievalOptions { Enabled = true, DueJobPollInterval = TimeSpan.FromMilliseconds(150) },
            NullLogger<InitialFundRetrievalHostedService>.Instance);

        // Saturate the database with an uncommitted write on a separate connection: every worker
        // write transition collides and exceeds its one-second busy timeout.
        using var locker = database.OpenConnection();
        locker.Open();
        var lockTransaction = locker.BeginTransaction(deferred: false);
        using (var write = locker.CreateCommand())
        {
            write.Transaction = lockTransaction;
            write.CommandText = "INSERT INTO funds (isin, support_state, created_utc) VALUES ('US0378331005', 'pending', '2026-12-31T08:00:00.0000000+00:00');";
            write.ExecuteNonQuery();
        }

        await worker.StartAsync(CancellationToken.None);
        try
        {
            var saturatedDeadline = DateTime.UtcNow.AddSeconds(4);
            var observedTransientFailure = false;
            while (DateTime.UtcNow < saturatedDeadline)
            {
                Assert.False(worker.ExecuteTask?.IsFaulted == true, "the worker task faulted while the database was saturated");
                if (jobs.GetJob(ValidIsin) is { State: InitialRetrievalJobState.Queued })
                {
                    // The write transitions are still blocked; the worker is spinning through
                    // transiently failing iterations without dying.
                    observedTransientFailure = true;
                }

                await Task.Delay(200);
            }

            Assert.True(observedTransientFailure, "the probe never observed the saturated lock phase");

            lockTransaction.Rollback();

            var resumedDeadline = DateTime.UtcNow.AddSeconds(10);
            while (DateTime.UtcNow < resumedDeadline)
            {
                var state = jobs.GetJob(ValidIsin)?.State;
                if (state is InitialRetrievalJobState.Unsupported or InitialRetrievalJobState.Failed or InitialRetrievalJobState.Succeeded)
                {
                    break;
                }

                await Task.Delay(150);
            }

            // No adapter supports the probe ISIN in this harness, therefore the terminal outcome is
            // unsupported without any network use. What matters is that a terminal durable
            // transition was reached at all: the worker survived the saturation and resumed.
            var terminal = jobs.GetJob(ValidIsin);
            Assert.NotNull(terminal);
            Assert.Equal(InitialRetrievalJobState.Unsupported, terminal.State);
            Assert.Equal(1, terminal.Attempts);
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
            worker.Dispose();
            if (lockTransaction.Connection is not null)
            {
                try
                {
                    lockTransaction.Rollback();
                }
                catch (InvalidOperationException)
                {
                    // Already rolled back for the resume phase.
                }
                catch (SqliteException)
                {
                    // Already rolled back for the resume phase.
                }
            }
        }
    }

    [Fact]
    public void DatabaseUsesWriteAheadLoggingAndAttemptCorrelationMigration()
    {
        var directory = Path.Combine(TempRoot, Guid.NewGuid().ToString("N"));
        var database = TestDatabase.CreateInitializer(directory);
        database.Initialize();

        using var connection = database.OpenConnection();
        connection.Open();
        using (var journalMode = connection.CreateCommand())
        {
            journalMode.CommandText = "PRAGMA journal_mode;";
            Assert.Equal("wal", Convert.ToString(journalMode.ExecuteScalar()));
        }

        using var watermarkColumn = connection.CreateCommand();
        watermarkColumn.CommandText = "SELECT COUNT(1) FROM pragma_table_info('fund_initial_retrieval_jobs') WHERE name = 'validation_event_high_watermark';";
        Assert.Equal(1L, watermarkColumn.ExecuteScalar());
        Assert.Equal(7, database.GetAppliedMigrationCount());
    }
}
