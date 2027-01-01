using System.Diagnostics;
using Fondslupe.Web.Holdings;
using Microsoft.Data.Sqlite;

namespace Fondslupe.Tests.Holdings;

public sealed class SnapshotCorePersistenceTests : TempDirectoryTest
{
    [Fact]
    public void Migration4_CreatesSnapshotCoreTables()
    {
        var directory = Path.Combine(TempRoot, "migration");
        var initializer = TestDatabase.CreateInitializer(directory);
        initializer.Initialize();

        foreach (var table in new[] { "issuers", "funds", "fund_snapshots", "snapshot_positions", "snapshot_validation_events" })
        {
            var count = SnapshotCoreTestHelpers.ScalarInt64(
                initializer,
                $"SELECT COUNT(1) FROM sqlite_master WHERE type = 'table' AND name = '{table}'");
            Assert.Equal(1L, count);
        }

        Assert.True(initializer.GetAppliedMigrationCount() >= 4);
    }

    [Fact]
    public void ImportSnapshot_ValidFullSnapshot_RoundTripsAllMetadataAndPositionAttributes()
    {
        var (service, clock, _) = SnapshotCoreTestHelpers.CreateHarness(Path.Combine(TempRoot, "roundtrip"));
        var positions = new[]
        {
            SnapshotCoreTestHelpers.Position(60.25m, 0),
            SnapshotCoreTestHelpers.Position(39.75m, 1, sparse: true),
        };
        var import = SnapshotCoreTestHelpers.CreateImport(clock, positions: positions);

        var result = service.ImportSnapshot(import);

        Assert.Equal(SnapshotImportOutcome.Accepted, result.Outcome);
        Assert.NotNull(result.SnapshotId);
        var stored = Assert.IsType<StoredSnapshot>(service.GetSnapshot(result.SnapshotId.Value));
        Assert.Equal(SnapshotCoreTestHelpers.DefaultIsin, stored.FundIsin);
        Assert.Equal(import.IssuerReferenceDate, stored.IssuerReferenceDate);
        Assert.Equal(import.RetrievedAtUtc, stored.RetrievedAtUtc);
        Assert.Equal("fixture-source", stored.SourceKey);
        Assert.Equal(SnapshotCoreTestHelpers.SourceUrl, stored.SourceUrl);
        Assert.Equal("full", stored.Coverage.Kind);
        Assert.Equal("full", stored.Coverage.Profile);
        Assert.Equal(2, stored.PositionCount);
        Assert.Equal(2, stored.Positions.Count);

        var first = stored.Positions[0];
        Assert.Equal("XS0000000000", first.Isin);
        Assert.Equal("Fixture position 0", first.Name);
        Assert.Equal("FIX0", first.Ticker);
        Assert.Equal(60.25m, first.WeightPercent);
        Assert.Equal("DE", first.Country);
        Assert.Equal("Equity", first.Sector);
        Assert.Equal("EUR", first.Currency);
        Assert.Equal("Stock", first.AssetClass);

        var sparse = stored.Positions[1];
        Assert.Null(sparse.Isin);
        Assert.Null(sparse.Name);
        Assert.Null(sparse.Ticker);
        Assert.Null(sparse.Country);
        Assert.Null(sparse.Sector);
        Assert.Null(sparse.Currency);
        Assert.Null(sparse.AssetClass);
        Assert.Equal(39.75m, sparse.WeightPercent);
    }

    [Fact]
    public void ImportSnapshot_ExactRepeat_DoesNotDuplicateOrMutateExistingSnapshot()
    {
        var (service, clock, database) = SnapshotCoreTestHelpers.CreateHarness(Path.Combine(TempRoot, "repeat"));
        var import = SnapshotCoreTestHelpers.CreateImport(clock);
        var first = service.ImportSnapshot(import);
        var before = Assert.IsType<StoredSnapshot>(service.GetSnapshot(first.SnapshotId!.Value));

        clock.Advance(TimeSpan.FromMinutes(20));
        var repeated = service.ImportSnapshot(import with { RetrievedAtUtc = clock.GetUtcNow() });

        Assert.Equal(SnapshotImportOutcome.AcceptedExisting, repeated.Outcome);
        Assert.Equal(first.SnapshotId, repeated.SnapshotId);
        Assert.Equal(1L, SnapshotCoreTestHelpers.ScalarInt64(database, "SELECT COUNT(1) FROM fund_snapshots"));
        var after = Assert.IsType<StoredSnapshot>(service.GetSnapshot(first.SnapshotId.Value));
        Assert.Equal(before.ContentHash, after.ContentHash);
        Assert.Equal(before.RetrievedAtUtc, after.RetrievedAtUtc);
        Assert.Equal(before.ImportedAtUtc, after.ImportedAtUtc);
        Assert.Equal(before.Positions.Select(p => p.WeightPercent), after.Positions.Select(p => p.WeightPercent));
        Assert.Equal(2, service.GetValidationEvents(SnapshotCoreTestHelpers.DefaultIsin).Count);
    }

    [Fact]
    public async Task ConcurrentExactImports_SerializeWithoutDuplicateOrBusyFailure()
    {
        var (service, clock, database) = SnapshotCoreTestHelpers.CreateHarness(Path.Combine(TempRoot, "concurrent-duplicates"));
        var import = SnapshotCoreTestHelpers.CreateImport(clock);

        var results = await Task.WhenAll(Enumerable.Range(0, 8)
            .Select(_ => Task.Run(() => service.ImportSnapshot(import))));

        Assert.All(results, result => Assert.True(result.Accepted, result.Message));
        Assert.Equal(1L, SnapshotCoreTestHelpers.ScalarInt64(database, "SELECT COUNT(1) FROM fund_snapshots"));
        Assert.Equal(8L, SnapshotCoreTestHelpers.ScalarInt64(database, "SELECT COUNT(1) FROM snapshot_validation_events"));
        Assert.Equal(1L, SnapshotCoreTestHelpers.ScalarInt64(database, "SELECT COUNT(1) FROM funds"));
    }

    [Fact]
    public void ImportSnapshot_ChangedSource_AppendsWithoutOverwritingPriorSnapshot()
    {
        var (service, clock, database) = SnapshotCoreTestHelpers.CreateHarness(Path.Combine(TempRoot, "append"));
        var firstImport = SnapshotCoreTestHelpers.CreateImport(clock);
        var first = service.ImportSnapshot(firstImport);

        clock.Advance(TimeSpan.FromHours(1));
        var changedPositions = new[]
        {
            SnapshotCoreTestHelpers.Position(50m, 0) with { Name = "Changed fixture position" },
            SnapshotCoreTestHelpers.Position(50m, 1),
        };
        var second = service.ImportSnapshot(firstImport with
        {
            RetrievedAtUtc = clock.GetUtcNow(),
            Positions = changedPositions,
        });

        Assert.Equal(SnapshotImportOutcome.Accepted, second.Outcome);
        Assert.NotEqual(first.SnapshotId, second.SnapshotId);
        Assert.Equal(2L, SnapshotCoreTestHelpers.ScalarInt64(database, "SELECT COUNT(1) FROM fund_snapshots"));
        var oldSnapshot = Assert.IsType<StoredSnapshot>(service.GetSnapshot(first.SnapshotId!.Value));
        Assert.Equal("Fixture position 0", oldSnapshot.Positions[0].Name);
        var latest = Assert.IsType<StoredSnapshot>(service.GetLatestValidSnapshot(SnapshotCoreTestHelpers.DefaultIsin));
        Assert.Equal(second.SnapshotId, latest.Id);
        Assert.Equal("Changed fixture position", latest.Positions[0].Name);
    }

    [Fact]
    public void RejectedImport_LeavesLastValidSnapshotUnchangedAndViolationVisible()
    {
        var (service, clock, _) = SnapshotCoreTestHelpers.CreateHarness(Path.Combine(TempRoot, "stable"));
        var valid = service.ImportSnapshot(SnapshotCoreTestHelpers.CreateImport(clock));
        var before = Assert.IsType<StoredSnapshot>(service.GetSnapshot(valid.SnapshotId!.Value));

        var rejected = service.ImportSnapshot(SnapshotCoreTestHelpers.CreateImport(clock, positions: Array.Empty<HoldingPosition>()));

        Assert.Equal(SnapshotImportOutcome.Rejected, rejected.Outcome);
        Assert.Equal("empty-positions", rejected.ViolationCode);
        var latest = Assert.IsType<StoredSnapshot>(service.GetLatestValidSnapshot(SnapshotCoreTestHelpers.DefaultIsin));
        Assert.Equal(before.Id, latest.Id);
        Assert.Equal(before.ContentHash, latest.ContentHash);
        Assert.Equal(before.Positions.Select(p => p.Name), latest.Positions.Select(p => p.Name));
        var rejection = service.GetValidationEvents(SnapshotCoreTestHelpers.DefaultIsin).First(e => e.Outcome == "rejected");
        Assert.Equal("empty-positions", rejection.ViolationCode);
        Assert.Contains("positionCount", rejection.MetricsJson, StringComparison.Ordinal);
    }

    [Fact]
    public void RejectedImportInOneFund_LeavesForeignFundBitwiseUnchanged()
    {
        var (service, clock, _) = SnapshotCoreTestHelpers.CreateHarness(Path.Combine(TempRoot, "foreign-stability"));
        var affected = service.ImportSnapshot(SnapshotCoreTestHelpers.CreateImport(clock, isin: "IE00TESTAFFE"));
        var foreign = service.ImportSnapshot(SnapshotCoreTestHelpers.CreateImport(clock, isin: "IE00TESTFOR1"));
        Assert.Equal(SnapshotImportOutcome.Accepted, affected.Outcome);
        Assert.Equal(SnapshotImportOutcome.Accepted, foreign.Outcome);
        var foreignBefore = Assert.IsType<StoredSnapshot>(service.GetSnapshot(foreign.SnapshotId!.Value));

        var rejected = service.ImportSnapshot(SnapshotCoreTestHelpers.CreateImport(
            clock,
            isin: "IE00TESTAFFE",
            positions: Array.Empty<HoldingPosition>()));

        Assert.Equal(SnapshotImportOutcome.Rejected, rejected.Outcome);
        var foreignAfter = Assert.IsType<StoredSnapshot>(service.GetSnapshot(foreign.SnapshotId.Value));
        Assert.Equal(foreignBefore.ContentHash, foreignAfter.ContentHash);
        Assert.Equal(foreignBefore.IssuerReferenceDate, foreignAfter.IssuerReferenceDate);
        Assert.Equal(foreignBefore.RetrievedAtUtc, foreignAfter.RetrievedAtUtc);
        Assert.Equal(foreignBefore.Positions, foreignAfter.Positions);
    }

    [Fact]
    public void PartialCoverage_IsPersistedAsPartialWithoutFullWeightRuleOrInventedPositions()
    {
        var (service, clock, _) = SnapshotCoreTestHelpers.CreateHarness(Path.Combine(TempRoot, "partial"));
        var positions = new[]
        {
            SnapshotCoreTestHelpers.Position(20.5m, 0),
            SnapshotCoreTestHelpers.Position(16.9m, 1, sparse: true),
        };
        var import = SnapshotCoreTestHelpers.CreateImport(
            clock,
            coverage: SnapshotCoverage.Partial("mirror-top-positions"),
            positions: positions);

        var result = service.ImportSnapshot(import);

        Assert.Equal(SnapshotImportOutcome.Accepted, result.Outcome);
        var stored = Assert.IsType<StoredSnapshot>(service.GetSnapshot(result.SnapshotId!.Value));
        Assert.Equal("partial", stored.Coverage.Kind);
        Assert.Equal("mirror-top-positions", stored.Coverage.Profile);
        Assert.Equal(2, stored.Positions.Count);
        Assert.Null(stored.Positions[1].Name);
        Assert.Equal(37.4m, stored.Positions.Sum(p => p.WeightPercent));
        Assert.Throws<ArgumentException>(() => SnapshotCoverage.Partial("full"));
    }

    [Fact]
    public void DatabaseConstraint_RejectsNoncanonicalCoverageIdentity()
    {
        var (service, clock, database) = SnapshotCoreTestHelpers.CreateHarness(Path.Combine(TempRoot, "coverage-constraint"));
        var valid = service.ImportSnapshot(SnapshotCoreTestHelpers.CreateImport(clock));
        Assert.NotNull(valid.SnapshotId);

        using var connection = database.OpenConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO fund_snapshots (
                fund_id, issuer_reference_date, retrieved_utc, imported_utc, source_key, source_url,
                coverage_kind, coverage_profile, content_hash, position_count)
            VALUES (
                1, '2026-12-31', '2026-12-31T12:00:00+00:00', '2026-12-31T12:00:00+00:00', 'bad', 'fixture://bad',
                'full', 'partial-profile', '00', 1);
            """;

        Assert.Throws<SqliteException>(() => command.ExecuteNonQuery());
    }

    [Fact]
    public void AppendOnlyTriggers_RejectUpdateAndDeleteOfSnapshotsPositionsAndValidationEvents()
    {
        var (service, clock, database) = SnapshotCoreTestHelpers.CreateHarness(Path.Combine(TempRoot, "append-only-triggers"));
        var accepted = service.ImportSnapshot(SnapshotCoreTestHelpers.CreateImport(clock));
        Assert.NotNull(accepted.SnapshotId);

        using var connection = database.OpenConnection();
        connection.Open();

        foreach (var sql in new[]
        {
            "UPDATE fund_snapshots SET source_key = 'mutated'",
            "DELETE FROM fund_snapshots",
            "UPDATE snapshot_positions SET name = 'mutated'",
            "DELETE FROM snapshot_positions",
            "UPDATE snapshot_validation_events SET outcome = 'accepted'",
            "DELETE FROM snapshot_validation_events",
        })
        {
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            Assert.Throws<SqliteException>(() => command.ExecuteNonQuery());
        }

        var stored = Assert.IsType<StoredSnapshot>(service.GetSnapshot(accepted.SnapshotId!.Value));
        Assert.Equal("fixture-source", stored.SourceKey);
        Assert.Equal("Fixture position 0", stored.Positions[0].Name);
    }

    [Fact]
    public void DatabaseFailureDuringPositionWrite_RollsBackWholeImportAndPreservesOldSnapshot()
    {
        var (service, clock, database) = SnapshotCoreTestHelpers.CreateHarness(Path.Combine(TempRoot, "rollback"));
        var valid = service.ImportSnapshot(SnapshotCoreTestHelpers.CreateImport(clock));
        var oldSnapshotId = valid.SnapshotId!.Value;
        var oldPositionCount = SnapshotCoreTestHelpers.ScalarInt64(database, "SELECT COUNT(1) FROM snapshot_positions");

        using (var connection = database.OpenConnection())
        {
            connection.Open();
            using var createTrigger = connection.CreateCommand();
            createTrigger.CommandText = """
                CREATE TRIGGER fail_step4_position_write
                BEFORE INSERT ON snapshot_positions
                WHEN NEW.weight_percent = '49.5'
                BEGIN
                    SELECT RAISE(ABORT, 'injected snapshot write failure');
                END;
                """;
            createTrigger.ExecuteNonQuery();
        }

        var failingPositions = new[]
        {
            SnapshotCoreTestHelpers.Position(49.5m, 0),
            SnapshotCoreTestHelpers.Position(50.5m, 1),
        };
        var failingImport = SnapshotCoreTestHelpers.CreateImport(clock, sourceKey: "db-fail", positions: failingPositions);

        Assert.Throws<SqliteException>(() => service.ImportSnapshot(failingImport));

        Assert.Equal(1L, SnapshotCoreTestHelpers.ScalarInt64(database, "SELECT COUNT(1) FROM fund_snapshots"));
        Assert.Equal(0L, SnapshotCoreTestHelpers.ScalarInt64(database, "SELECT COUNT(1) FROM fund_snapshots WHERE source_key = 'db-fail'"));
        Assert.Equal(0L, SnapshotCoreTestHelpers.ScalarInt64(database, "SELECT COUNT(1) FROM snapshot_validation_events WHERE source_key = 'db-fail'"));
        Assert.Equal(oldPositionCount, SnapshotCoreTestHelpers.ScalarInt64(database, "SELECT COUNT(1) FROM snapshot_positions"));
        var latest = Assert.IsType<StoredSnapshot>(service.GetLatestValidSnapshot(SnapshotCoreTestHelpers.DefaultIsin));
        Assert.Equal(oldSnapshotId, latest.Id);
    }

    [Fact]
    public async Task ProcessKillDuringWriteTransaction_LeavesNoHalfWrittenValidSnapshotAndDatabaseRecovers()
    {
        var directory = Path.Combine(TempRoot, "process-crash");
        var (service, clock, database) = SnapshotCoreTestHelpers.CreateHarness(directory);
        using (var connection = database.OpenConnection())
        {
            connection.Open();
            using var createTrigger = connection.CreateCommand();
            createTrigger.CommandText = """
                CREATE TRIGGER slow_step4_process_crash_probe
                BEFORE INSERT ON snapshot_positions
                WHEN NEW.weight_percent = '17.25'
                BEGIN
                    WITH RECURSIVE cnt(x) AS (
                        SELECT 1 UNION ALL SELECT x + 1 FROM cnt LIMIT 100000000
                    )
                    SELECT x FROM cnt WHERE x = -1;
                END;
                """;
            createTrigger.ExecuteNonQuery();
        }

        var probeDll = SnapshotCoreTestHelpers.GetSnapshotCrashProbePath();
        var startInfo = new ProcessStartInfo("dotnet", $"\"{probeDll}\" \"{directory}\" 4")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("The snapshot crash probe could not be started.");
        var startedLine = process.StandardOutput.ReadLineAsync();
        var completed = await Task.WhenAny(startedLine, Task.Delay(TimeSpan.FromSeconds(10)));
        if (!ReferenceEquals(completed, startedLine) || await startedLine != "STARTING_IMPORT")
        {
            var error = process.HasExited ? await process.StandardError.ReadToEndAsync() : "probe did not signal import start";
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }

            throw new InvalidOperationException("The snapshot crash probe did not reach its import start: " + error);
        }

        // In write-ahead logging there is no hot rollback journal and small uncommitted transactions
        // do not even publish frames into the WAL file, so no file artifact observes the open write
        // transaction. What does observe it precisely — in either journal mode — is the write lock
        // itself: a competing BEGIN IMMEDIATE with a minimal busy timeout fails with SQLITE_BUSY exactly
        // while the probe transaction holds the database write lock.
        var journalAppeared = false;
        for (var attempt = 0; attempt < 100; attempt++)
        {
            if (WriteLockIsHeld(database.GetDatabasePath()))
            {
                journalAppeared = true;
                break;
            }

            await Task.Delay(50);
        }

        Assert.True(journalAppeared, "The probe never entered the observed SQLite write transaction.");
        Assert.False(process.HasExited, "The probe unexpectedly completed before the forced process crash.");
        process.Kill(entireProcessTree: true);
        await process.WaitForExitAsync();

        Assert.Equal(0L, SnapshotCoreTestHelpers.ScalarInt64(database, "SELECT COUNT(1) FROM fund_snapshots WHERE source_key = 'crash-source'"));
        Assert.Equal(0L, SnapshotCoreTestHelpers.ScalarInt64(database, "SELECT COUNT(1) FROM snapshot_positions"));
        Assert.Equal(0L, SnapshotCoreTestHelpers.ScalarInt64(database, "SELECT COUNT(1) FROM snapshot_validation_events WHERE source_key = 'crash-source'"));
        Assert.Equal(0L, SnapshotCoreTestHelpers.ScalarInt64(database, "SELECT COUNT(1) FROM funds WHERE isin = 'IE00CRASH001'"));

        using (var connection = database.OpenConnection())
        {
            connection.Open();
            using var dropTrigger = connection.CreateCommand();
            dropTrigger.CommandText = "DROP TRIGGER IF EXISTS slow_step4_process_crash_probe";
            dropTrigger.ExecuteNonQuery();
        }

        var recoveryPositions = SnapshotCoreTestHelpers.Positions(4, 17.25m, sparse: true);
        var recovery = service.ImportSnapshot(SnapshotCoreTestHelpers.CreateImport(
            clock,
            isin: "IE00CRASH001",
            coverage: SnapshotCoverage.Partial("crash-profile"),
            sourceKey: "crash-source",
            positions: recoveryPositions));
        Assert.Equal(SnapshotImportOutcome.Accepted, recovery.Outcome);
        var recovered = Assert.IsType<StoredSnapshot>(service.GetSnapshot(recovery.SnapshotId!.Value));
        Assert.Equal(4, recovered.Positions.Count);
    }

    [Fact]
    public void ProcessLikeRecreation_ReopensSameSnapshotAndValidationHistory()
    {
        var directory = Path.Combine(TempRoot, "restart");
        var (firstService, clock, firstDatabase) = SnapshotCoreTestHelpers.CreateHarness(directory);
        var result = firstService.ImportSnapshot(SnapshotCoreTestHelpers.CreateImport(clock));
        var migrationCount = firstDatabase.GetAppliedMigrationCount();

        var secondInitializer = TestDatabase.CreateInitializer(directory);
        secondInitializer.Initialize();
        var secondService = new HoldingsSnapshotService(secondInitializer, new SnapshotValidationOptions(), clock);

        Assert.Equal(migrationCount, secondInitializer.GetAppliedMigrationCount());
        var stored = Assert.IsType<StoredSnapshot>(secondService.GetSnapshot(result.SnapshotId!.Value));
        Assert.Equal(SnapshotCoreTestHelpers.DefaultIsin, stored.FundIsin);
        Assert.Single(stored.Positions, p => p.PositionIndex == 0);
        Assert.Single(secondService.GetValidationEvents(SnapshotCoreTestHelpers.DefaultIsin));
    }

    private static bool WriteLockIsHeld(string databasePath)
    {
        try
        {
            using var probe = new SqliteConnection($"Data Source={databasePath};Pooling=False;Default Timeout=1");
            probe.Open();
            using var transaction = probe.BeginTransaction(deferred: false);
            transaction.Rollback();
            return false;
        }
        catch (SqliteException exception) when (exception.SqliteErrorCode == 5)
        {
            return true;
        }
    }
}
