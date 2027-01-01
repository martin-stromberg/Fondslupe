using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Fondslupe.Web.Infrastructure;
using Microsoft.Data.Sqlite;

namespace Fondslupe.Web.Holdings;

/// <summary>
/// Validates and persists holdings snapshots append-only. Each import is one immediate SQLite transaction:
/// either a complete valid snapshot plus its validation event becomes visible, or only the rejection event
/// becomes visible. No path writes a half-valid snapshot.
/// </summary>
public sealed class HoldingsSnapshotService
{
    private static readonly JsonSerializerOptions CanonicalJsonOptions = new(JsonSerializerDefaults.Web);
    private readonly DatabaseInitializer _database;
    private readonly SnapshotValidationOptions _options;
    private readonly TimeProvider _timeProvider;

    /// <summary>Initializes the snapshot service.</summary>
    public HoldingsSnapshotService(DatabaseInitializer database, SnapshotValidationOptions options, TimeProvider timeProvider)
    {
        _database = database;
        _options = options;
        _timeProvider = timeProvider;
        _options.Validate();
    }

    /// <summary>Registers or returns a fund and optionally attaches its issuer idempotently.</summary>
    public long EnsureFund(string isin, string? issuerKey = null, string? issuerDisplayName = null)
    {
        using var connection = _database.OpenConnection();
        connection.Open();

        // Read fast path: API reads call EnsureFund without issuer attachment for an already
        // registered ISIN. Without this pure read, every reading API call would open a write
        // transaction and execute a conflicting INSERT, turning pure readers into real write
        // competitors under parallel load. The write transaction below still owns the creation
        // race through the unique key when two registrations of a genuinely new ISIN collide.
        if (issuerKey is null)
        {
            using var probe = connection.CreateCommand();
            probe.CommandText = "SELECT id FROM funds WHERE isin = $isin COLLATE NOCASE;";
            probe.Parameters.AddWithValue("$isin", NormalizeIsin(isin));
            var existing = probe.ExecuteScalar();
            if (existing is not null and not DBNull)
            {
                return (long)existing;
            }
        }

        using var transaction = connection.BeginTransaction(deferred: false);
        var fundId = EnsureFundInTransaction(connection, transaction, isin, issuerKey, issuerDisplayName, _timeProvider.GetUtcNow());
        transaction.Commit();
        return fundId;
    }

    /// <summary>Marks a fund explicitly unsupported. This state has priority over data freshness.</summary>
    public void MarkFundUnsupported(string isin, string reason)
    {
        using var connection = _database.OpenConnection();
        connection.Open();
        using var transaction = connection.BeginTransaction(deferred: false);
        var now = _timeProvider.GetUtcNow();
        var fundId = EnsureFundInTransaction(connection, transaction, isin, null, null, now);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            UPDATE funds
            SET support_state = 'unsupported', unsupported_utc = $utc, unsupported_reason = $reason
            WHERE id = $id;
            """;
        command.Parameters.AddWithValue("$utc", now.ToString("O"));
        command.Parameters.AddWithValue("$reason", string.IsNullOrWhiteSpace(reason) ? "explicitly unsupported" : reason.Trim());
        command.Parameters.AddWithValue("$id", fundId);
        command.ExecuteNonQuery();
        transaction.Commit();
    }

    /// <summary>Marks an issuer unsupported; all funds attached to it evaluate as unsupported.</summary>
    public void MarkIssuerUnsupported(string issuerKey, string? displayName = null)
    {
        using var connection = _database.OpenConnection();
        connection.Open();
        using var transaction = connection.BeginTransaction(deferred: false);
        var now = _timeProvider.GetUtcNow();
        var issuerId = EnsureIssuerInTransaction(connection, transaction, issuerKey, displayName, now);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "UPDATE issuers SET support_state = 'unsupported', updated_utc = $utc WHERE id = $id;";
        command.Parameters.AddWithValue("$utc", now.ToString("O"));
        command.Parameters.AddWithValue("$id", issuerId);
        command.ExecuteNonQuery();
        transaction.Commit();
    }

    /// <summary>
    /// Validates one imported source snapshot and atomically persists either the complete valid snapshot
    /// or the visible validation rejection. Exact semantic duplicates do not append a second snapshot,
    /// but their accepted validation still records a successful refresh.
    /// </summary>
    public SnapshotImportResult ImportSnapshot(SnapshotImport import)
    {
        ArgumentNullException.ThrowIfNull(import);
        ArgumentNullException.ThrowIfNull(import.Coverage);

        var positions = import.Positions?.ToArray() ?? Array.Empty<HoldingPosition>();
        var sourceKey = import.SourceKey?.Trim() ?? string.Empty;
        var sourceUrl = import.SourceUrl?.Trim() ?? string.Empty;
        var now = _timeProvider.GetUtcNow();

        using var connection = _database.OpenConnection();
        connection.Open();
        using var transaction = connection.BeginTransaction(deferred: false);
        var fundId = EnsureFundInTransaction(connection, transaction, import.FundIsin, import.IssuerKey, import.IssuerDisplayName, now);
        var baseline = FindRowRuleBaseline(connection, transaction, fundId, sourceKey, import.Coverage);
        var decision = Validate(import, positions, sourceKey, sourceUrl, baseline, now, _options);
        var metricsJson = JsonSerializer.Serialize(decision.Metrics, CanonicalJsonOptions);

        long? snapshotId = null;
        var duplicate = false;
        if (decision.IsValid)
        {
            var contentHash = ComputeContentHash(import, positions, sourceKey, sourceUrl);
            snapshotId = FindExistingSnapshot(connection, transaction, fundId, import, sourceKey, contentHash);
            if (snapshotId.HasValue)
            {
                duplicate = true;
            }
            else
            {
                snapshotId = InsertSnapshot(connection, transaction, fundId, import, positions, sourceKey, sourceUrl, contentHash, now);
            }
        }

        InsertValidationEvent(
            connection,
            transaction,
            fundId,
            import,
            sourceKey,
            sourceUrl,
            decision,
            metricsJson,
            snapshotId,
            now);
        transaction.Commit();

        if (!decision.IsValid)
        {
            return new SnapshotImportResult(SnapshotImportOutcome.Rejected, null, decision.ViolationCode, decision.Message, decision.Metrics);
        }

        return new SnapshotImportResult(
            duplicate ? SnapshotImportOutcome.AcceptedExisting : SnapshotImportOutcome.Accepted,
            snapshotId,
            null,
            duplicate ? "validated exact duplicate; existing snapshot retained" : "validated and appended",
            decision.Metrics);
    }

    /// <summary>Returns one immutable valid snapshot by id, including positions in source order.</summary>
    public StoredSnapshot? GetSnapshot(long snapshotId)
    {
        using var connection = _database.OpenConnection();
        connection.Open();
        return ReadSnapshot(connection, snapshotId);
    }

    /// <summary>Returns the newest valid snapshot for a normalized ISIN, if any.</summary>
    public StoredSnapshot? GetLatestValidSnapshot(string isin)
    {
        using var connection = _database.OpenConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT s.id
            FROM fund_snapshots s
            JOIN funds f ON f.id = s.fund_id
            WHERE f.isin = $isin COLLATE NOCASE
            ORDER BY s.id DESC
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("$isin", NormalizeIsin(isin));
        var value = command.ExecuteScalar();
        return value is null or DBNull ? null : ReadSnapshot(connection, (long)value);
    }

    /// <summary>Returns validation events newest first for adapter-health preparation.</summary>
    public IReadOnlyList<SnapshotValidationEventRecord> GetValidationEvents(string isin, int limit = 100)
    {
        using var connection = _database.OpenConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT e.id, e.occurred_utc, f.isin, e.source_key, e.source_url, e.coverage_kind, e.coverage_profile,
                   e.issuer_reference_date, e.outcome, e.violation_code, e.message, e.metrics_json, e.snapshot_id
            FROM snapshot_validation_events e
            JOIN funds f ON f.id = e.fund_id
            WHERE f.isin = $isin COLLATE NOCASE
            ORDER BY e.id DESC
            LIMIT $limit;
            """;
        command.Parameters.AddWithValue("$isin", NormalizeIsin(isin));
        command.Parameters.AddWithValue("$limit", Math.Clamp(limit, 1, 1000));
        using var reader = command.ExecuteReader();
        var events = new List<SnapshotValidationEventRecord>();
        while (reader.Read())
        {
            events.Add(new SnapshotValidationEventRecord(
                reader.GetInt64(0),
                ParseUtc(reader.GetString(1)),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetString(4),
                SnapshotCoverage.FromStorage(reader.GetString(5), reader.GetString(6)),
                reader.IsDBNull(7) ? null : DateOnly.ParseExact(reader.GetString(7), "yyyy-MM-dd", CultureInfo.InvariantCulture),
                reader.GetString(8),
                reader.IsDBNull(9) ? null : reader.GetString(9),
                reader.GetString(10),
                reader.GetString(11),
                reader.IsDBNull(12) ? null : reader.GetInt64(12)));
        }

        return events;
    }

    /// <summary>Returns the newest rejected validation event of an ISIN above the attempt's append-only high watermark.</summary>
    /// <remarks>
    /// The id comparison is the structural attempt correlation: validation events at or below the
    /// watermark captured atomically with the running transition — including pre-lazy-loading
    /// historical rejections — can never belong to the current attempt, because event ids are
    /// strictly monotonic and the table is insert-only. Correlation deliberately never compares
    /// wall-clock timestamps: a backwards jumping system UTC must not be able to hide a durable
    /// terminal outcome and cause a second issuer request for the same attempt.
    /// </remarks>
    public SnapshotValidationEventRecord? GetLatestRejectedValidationEventAfterId(string isin, long afterEventId)
    {
        using var connection = _database.OpenConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT e.id, e.occurred_utc, f.isin, e.source_key, e.source_url, e.coverage_kind, e.coverage_profile,
                   e.issuer_reference_date, e.outcome, e.violation_code, e.message, e.metrics_json, e.snapshot_id
            FROM snapshot_validation_events e
            JOIN funds f ON f.id = e.fund_id
            WHERE f.isin = $isin COLLATE NOCASE
              AND e.outcome = 'rejected'
              AND e.id > $afterEventId
            ORDER BY e.id DESC
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("$isin", NormalizeIsin(isin));
        command.Parameters.AddWithValue("$afterEventId", afterEventId);
        using var reader = command.ExecuteReader();
        if (!reader.Read())
        {
            return null;
        }

        return new SnapshotValidationEventRecord(
            reader.GetInt64(0),
            ParseUtc(reader.GetString(1)),
            reader.GetString(2),
            reader.GetString(3),
            reader.GetString(4),
            SnapshotCoverage.FromStorage(reader.GetString(5), reader.GetString(6)),
            reader.IsDBNull(7) ? null : DateOnly.ParseExact(reader.GetString(7), "yyyy-MM-dd", CultureInfo.InvariantCulture),
            reader.GetString(8),
            reader.IsDBNull(9) ? null : reader.GetString(9),
            reader.GetString(10),
            reader.GetString(11),
            reader.IsDBNull(12) ? null : reader.GetInt64(12));
    }

    /// <summary>Returns the newest accepted validation event belonging to one persisted snapshot.</summary>
    public SnapshotValidationEventRecord? GetAcceptedValidationEventForSnapshot(long snapshotId)
    {
        using var connection = _database.OpenConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT e.id, e.occurred_utc, f.isin, e.source_key, e.source_url, e.coverage_kind, e.coverage_profile,
                   e.issuer_reference_date, e.outcome, e.violation_code, e.message, e.metrics_json, e.snapshot_id
            FROM snapshot_validation_events e
            JOIN funds f ON f.id = e.fund_id
            WHERE e.snapshot_id = $snapshotId AND e.outcome = 'accepted'
            ORDER BY e.id DESC
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("$snapshotId", snapshotId);
        using var reader = command.ExecuteReader();
        if (!reader.Read())
        {
            return null;
        }

        return new SnapshotValidationEventRecord(
            reader.GetInt64(0),
            ParseUtc(reader.GetString(1)),
            reader.GetString(2),
            reader.GetString(3),
            reader.GetString(4),
            SnapshotCoverage.FromStorage(reader.GetString(5), reader.GetString(6)),
            reader.IsDBNull(7) ? null : DateOnly.ParseExact(reader.GetString(7), "yyyy-MM-dd", CultureInfo.InvariantCulture),
            reader.GetString(8),
            reader.IsDBNull(9) ? null : reader.GetString(9),
            reader.GetString(10),
            reader.GetString(11),
            reader.IsDBNull(12) ? null : reader.GetInt64(12));
    }

    /// <summary>Returns persistent issuer facts attached to a fund, or null when recognition has not attached an issuer.</summary>
    public FundIssuerInfo? GetFundIssuer(string isin)
    {
        using var connection = _database.OpenConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT i.issuer_key, i.display_name, i.support_state
            FROM funds f
            JOIN issuers i ON i.id = f.issuer_id
            WHERE f.isin = $isin COLLATE NOCASE;
            """;
        command.Parameters.AddWithValue("$isin", NormalizeIsin(isin));
        using var reader = command.ExecuteReader();
        return reader.Read()
            ? new FundIssuerInfo(reader.GetString(0), reader.GetString(1), reader.GetString(2))
            : null;
    }

    /// <summary>Derives the deterministic machine-readable state of a registered fund.</summary>
    public FundStateSnapshot GetFundState(string isin)
    {
        var normalizedIsin = NormalizeIsin(isin);
        var now = _timeProvider.GetUtcNow();
        using var connection = _database.OpenConnection();
        connection.Open();

        string supportState;
        string issuerSupportState;
        string? unsupportedReason;
        long fundId;
        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT f.id, f.support_state, f.unsupported_reason, COALESCE(i.support_state, 'unknown')
                FROM funds f
                LEFT JOIN issuers i ON i.id = f.issuer_id
                WHERE f.isin = $isin COLLATE NOCASE;
                """;
            command.Parameters.AddWithValue("$isin", normalizedIsin);
            using var reader = command.ExecuteReader();
            if (!reader.Read())
            {
                throw new InvalidOperationException($"Fund '{normalizedIsin}' is not registered.");
            }

            fundId = reader.GetInt64(0);
            supportState = reader.GetString(1);
            unsupportedReason = reader.IsDBNull(2) ? null : reader.GetString(2);
            issuerSupportState = reader.GetString(3);
        }

        if (supportState == "unsupported" || issuerSupportState == "unsupported")
        {
            return new FundStateSnapshot(
                normalizedIsin,
                FundDataState.Unsupported,
                unsupportedReason ?? (issuerSupportState == "unsupported" ? "issuer is unsupported" : "fund is unsupported"),
                now,
                null,
                null,
                null);
        }

        long? latestSnapshotId = null;
        DateOnly? latestReferenceDate = null;
        DateTimeOffset? latestImportedAtUtc = null;
        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT id, issuer_reference_date, imported_utc
                FROM fund_snapshots
                WHERE fund_id = $fundId
                ORDER BY id DESC
                LIMIT 1;
                """;
            command.Parameters.AddWithValue("$fundId", fundId);
            using var reader = command.ExecuteReader();
            if (reader.Read())
            {
                latestSnapshotId = reader.GetInt64(0);
                latestReferenceDate = DateOnly.ParseExact(reader.GetString(1), "yyyy-MM-dd", CultureInfo.InvariantCulture);
                latestImportedAtUtc = ParseUtc(reader.GetString(2));
            }
        }

        if (!latestSnapshotId.HasValue)
        {
            return new FundStateSnapshot(
                normalizedIsin,
                FundDataState.Pending,
                "registered but no valid snapshot exists",
                now,
                null,
                null,
                null);
        }

        DateTimeOffset? lastSuccessfulValidationAtUtc = null;
        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT occurred_utc
                FROM snapshot_validation_events
                WHERE fund_id = $fundId AND outcome = 'accepted'
                ORDER BY id DESC
                LIMIT 1;
                """;
            command.Parameters.AddWithValue("$fundId", fundId);
            var value = command.ExecuteScalar() as string;
            lastSuccessfulValidationAtUtc = value is null ? latestImportedAtUtc : ParseUtc(value);
        }

        var elapsed = now - (lastSuccessfulValidationAtUtc ?? latestImportedAtUtc ?? now);
        var stale = elapsed >= _options.StaleAfter;
        return new FundStateSnapshot(
            normalizedIsin,
            stale ? FundDataState.Stale : FundDataState.Available,
            stale
                ? $"no successful validated refresh for at least {_options.StaleAfterHours} hours"
                : "latest valid snapshot is inside the freshness window",
            now,
            latestSnapshotId,
            latestReferenceDate,
            lastSuccessfulValidationAtUtc);
    }

    private static ValidationDecision Validate(
        SnapshotImport import,
        IReadOnlyCollection<HoldingPosition> positions,
        string sourceKey,
        string sourceUrl,
        RowRuleBaseline? baseline,
        DateTimeOffset now,
        SnapshotValidationOptions options)
    {
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var referenceAgeDays = today.DayNumber - import.IssuerReferenceDate.DayNumber;
        var weightSum = positions.Count == 0 ? 0m : positions.Sum(position => position.WeightPercent);
        decimal? rowDeviationPercent = null;
        if (baseline is not null)
        {
            rowDeviationPercent = decimal.Round(
                Math.Abs(positions.Count - baseline.PositionCount) * 100m / baseline.PositionCount,
                2,
                MidpointRounding.AwayFromZero);
        }

        var metrics = new Dictionary<string, object?>
        {
            ["coverageKind"] = import.Coverage.Kind,
            ["coverageProfile"] = import.Coverage.Profile,
            ["positionCount"] = positions.Count,
            ["weightSumPercent"] = weightSum,
            ["referenceDateAgeDays"] = referenceAgeDays,
            ["baselineSnapshotId"] = baseline?.SnapshotId,
            ["baselinePositionCount"] = baseline?.PositionCount,
            ["rowCountDeviationPercent"] = rowDeviationPercent,
        };

        if (string.IsNullOrWhiteSpace(sourceKey) || string.IsNullOrWhiteSpace(sourceUrl))
        {
            return ValidationDecision.Invalid("missing-source", "snapshot source key and source URL are required", metrics);
        }

        if (positions.Count == 0)
        {
            return ValidationDecision.Invalid("empty-positions", "a snapshot with an empty position list is never valid", metrics);
        }

        if (referenceAgeDays < 0)
        {
            return ValidationDecision.Invalid("future-reference-date", "issuer reference date must not be in the future", metrics);
        }

        if (referenceAgeDays > options.ReferenceDataMaximumAgeDays)
        {
            return ValidationDecision.Invalid(
                "reference-date-too-old",
                $"issuer reference date is older than {options.ReferenceDataMaximumAgeDays} calendar days",
                metrics);
        }

        if (import.Coverage.IsFull
            && (weightSum < options.FullCoverageMinimumWeightPercent || weightSum > options.FullCoverageMaximumWeightPercent))
        {
            return ValidationDecision.Invalid(
                "weight-sum-out-of-range",
                $"full-coverage weight sum must be between {options.FullCoverageMinimumWeightPercent} and {options.FullCoverageMaximumWeightPercent} percent inclusive",
                metrics);
        }

        if (baseline is not null)
        {
            var twiceDifference = 2L * Math.Abs((long)positions.Count - baseline.PositionCount);
            if (twiceDifference > baseline.PositionCount)
            {
                return ValidationDecision.Invalid(
                    "suspicious-row-count-change",
                    $"suspicious row-count change of {(rowDeviationPercent ?? 0m).ToString("0.00", CultureInfo.InvariantCulture)} percent exceeds the strict 50 percent rejection rule",
                    metrics);
            }
        }

        return ValidationDecision.Valid(metrics);
    }

    private static RowRuleBaseline? FindRowRuleBaseline(
        SqliteConnection connection,
        SqliteTransaction transaction,
        long fundId,
        string sourceKey,
        SnapshotCoverage coverage)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = coverage.IsFull
            ? """
                SELECT id, position_count FROM fund_snapshots
                WHERE fund_id = $fundId AND coverage_kind = $kind AND coverage_profile = $profile
                ORDER BY id DESC LIMIT 1;
                """
            : """
                SELECT id, position_count FROM fund_snapshots
                WHERE fund_id = $fundId AND source_key = $sourceKey AND coverage_kind = $kind AND coverage_profile = $profile
                ORDER BY id DESC LIMIT 1;
                """;
        command.Parameters.AddWithValue("$fundId", fundId);
        command.Parameters.AddWithValue("$kind", coverage.Kind);
        command.Parameters.AddWithValue("$profile", coverage.Profile);
        if (!coverage.IsFull)
        {
            command.Parameters.AddWithValue("$sourceKey", sourceKey);
        }

        using var reader = command.ExecuteReader();
        return reader.Read() ? new RowRuleBaseline(reader.GetInt64(0), reader.GetInt32(1)) : null;
    }

    private static long EnsureFundInTransaction(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string isin,
        string? issuerKey,
        string? issuerDisplayName,
        DateTimeOffset now)
    {
        var normalizedIsin = NormalizeIsin(isin);
        long? issuerId = null;
        if (!string.IsNullOrWhiteSpace(issuerKey))
        {
            issuerId = EnsureIssuerInTransaction(connection, transaction, issuerKey, issuerDisplayName, now);
        }

        using (var insert = connection.CreateCommand())
        {
            insert.Transaction = transaction;
            insert.CommandText = """
                INSERT INTO funds (isin, issuer_id, support_state, created_utc)
                VALUES ($isin, $issuerId, 'pending', $utc)
                ON CONFLICT(isin) DO NOTHING;
                """;
            insert.Parameters.AddWithValue("$isin", normalizedIsin);
            insert.Parameters.AddWithValue("$issuerId", issuerId.HasValue ? issuerId.Value : (object)DBNull.Value);
            insert.Parameters.AddWithValue("$utc", now.ToString("O"));
            insert.ExecuteNonQuery();
        }

        long fundId;
        using (var select = connection.CreateCommand())
        {
            select.Transaction = transaction;
            select.CommandText = "SELECT id FROM funds WHERE isin = $isin COLLATE NOCASE;";
            select.Parameters.AddWithValue("$isin", normalizedIsin);
            fundId = (long)(select.ExecuteScalar() ?? throw new InvalidOperationException("Failed to ensure fund row."));
        }

        if (issuerId.HasValue)
        {
            using var attach = connection.CreateCommand();
            attach.Transaction = transaction;
            attach.CommandText = "UPDATE funds SET issuer_id = $issuerId WHERE id = $fundId AND issuer_id IS NULL;";
            attach.Parameters.AddWithValue("$issuerId", issuerId.Value);
            attach.Parameters.AddWithValue("$fundId", fundId);
            attach.ExecuteNonQuery();
        }

        return fundId;
    }

    private static long EnsureIssuerInTransaction(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string issuerKey,
        string? displayName,
        DateTimeOffset now)
    {
        var normalizedKey = issuerKey.Trim();
        if (normalizedKey.Length == 0)
        {
            throw new ArgumentException("Issuer key must not be empty.", nameof(issuerKey));
        }

        using (var insert = connection.CreateCommand())
        {
            insert.Transaction = transaction;
            insert.CommandText = """
                INSERT INTO issuers (issuer_key, display_name, support_state, created_utc, updated_utc)
                VALUES ($key, $name, 'unknown', $utc, $utc)
                ON CONFLICT(issuer_key) DO NOTHING;
                """;
            insert.Parameters.AddWithValue("$key", normalizedKey);
            insert.Parameters.AddWithValue("$name", string.IsNullOrWhiteSpace(displayName) ? normalizedKey : displayName.Trim());
            insert.Parameters.AddWithValue("$utc", now.ToString("O"));
            insert.ExecuteNonQuery();
        }

        using var select = connection.CreateCommand();
        select.Transaction = transaction;
        select.CommandText = "SELECT id FROM issuers WHERE issuer_key = $key COLLATE NOCASE;";
        select.Parameters.AddWithValue("$key", normalizedKey);
        return (long)(select.ExecuteScalar() ?? throw new InvalidOperationException("Failed to ensure issuer row."));
    }

    private static long? FindExistingSnapshot(
        SqliteConnection connection,
        SqliteTransaction transaction,
        long fundId,
        SnapshotImport import,
        string sourceKey,
        string contentHash)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT id FROM fund_snapshots
            WHERE fund_id = $fundId
              AND source_key = $sourceKey
              AND coverage_kind = $coverageKind
              AND coverage_profile = $coverageProfile
              AND issuer_reference_date = $referenceDate
              AND content_hash = $contentHash
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("$fundId", fundId);
        command.Parameters.AddWithValue("$sourceKey", sourceKey);
        command.Parameters.AddWithValue("$coverageKind", import.Coverage.Kind);
        command.Parameters.AddWithValue("$coverageProfile", import.Coverage.Profile);
        command.Parameters.AddWithValue("$referenceDate", FormatDate(import.IssuerReferenceDate));
        command.Parameters.AddWithValue("$contentHash", contentHash);
        var value = command.ExecuteScalar();
        return value is null or DBNull ? null : (long)value;
    }

    private static long InsertSnapshot(
        SqliteConnection connection,
        SqliteTransaction transaction,
        long fundId,
        SnapshotImport import,
        IReadOnlyList<HoldingPosition> positions,
        string sourceKey,
        string sourceUrl,
        string contentHash,
        DateTimeOffset importedAtUtc)
    {
        long snapshotId;
        using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = """
                INSERT INTO fund_snapshots (
                    fund_id, issuer_reference_date, retrieved_utc, imported_utc, source_key, source_url,
                    coverage_kind, coverage_profile, content_hash, position_count)
                VALUES (
                    $fundId, $referenceDate, $retrievedUtc, $importedUtc, $sourceKey, $sourceUrl,
                    $coverageKind, $coverageProfile, $contentHash, $positionCount);
                SELECT last_insert_rowid();
                """;
            command.Parameters.AddWithValue("$fundId", fundId);
            command.Parameters.AddWithValue("$referenceDate", FormatDate(import.IssuerReferenceDate));
            command.Parameters.AddWithValue("$retrievedUtc", import.RetrievedAtUtc.ToString("O"));
            command.Parameters.AddWithValue("$importedUtc", importedAtUtc.ToString("O"));
            command.Parameters.AddWithValue("$sourceKey", sourceKey);
            command.Parameters.AddWithValue("$sourceUrl", sourceUrl);
            command.Parameters.AddWithValue("$coverageKind", import.Coverage.Kind);
            command.Parameters.AddWithValue("$coverageProfile", import.Coverage.Profile);
            command.Parameters.AddWithValue("$contentHash", contentHash);
            command.Parameters.AddWithValue("$positionCount", positions.Count);
            snapshotId = (long)(command.ExecuteScalar() ?? throw new InvalidOperationException("Snapshot insert did not return an id."));
        }

        for (var index = 0; index < positions.Count; index++)
        {
            var position = positions[index];
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                INSERT INTO snapshot_positions (
                    snapshot_id, position_index, position_isin, name, ticker, weight_percent,
                    country, sector, currency, asset_class)
                VALUES (
                    $snapshotId, $index, $isin, $name, $ticker, $weight,
                    $country, $sector, $currency, $assetClass);
                """;
            command.Parameters.AddWithValue("$snapshotId", snapshotId);
            command.Parameters.AddWithValue("$index", index);
            command.Parameters.AddWithValue("$isin", (object?)position.Isin ?? DBNull.Value);
            command.Parameters.AddWithValue("$name", (object?)position.Name ?? DBNull.Value);
            command.Parameters.AddWithValue("$ticker", (object?)position.Ticker ?? DBNull.Value);
            command.Parameters.AddWithValue("$weight", FormatDecimal(position.WeightPercent));
            command.Parameters.AddWithValue("$country", (object?)position.Country ?? DBNull.Value);
            command.Parameters.AddWithValue("$sector", (object?)position.Sector ?? DBNull.Value);
            command.Parameters.AddWithValue("$currency", (object?)position.Currency ?? DBNull.Value);
            command.Parameters.AddWithValue("$assetClass", (object?)position.AssetClass ?? DBNull.Value);
            command.ExecuteNonQuery();
        }

        return snapshotId;
    }

    private static void InsertValidationEvent(
        SqliteConnection connection,
        SqliteTransaction transaction,
        long fundId,
        SnapshotImport import,
        string sourceKey,
        string sourceUrl,
        ValidationDecision decision,
        string metricsJson,
        long? snapshotId,
        DateTimeOffset occurredAtUtc)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO snapshot_validation_events (
                occurred_utc, fund_id, source_key, source_url, coverage_kind, coverage_profile,
                issuer_reference_date, outcome, violation_code, message, metrics_json, snapshot_id)
            VALUES (
                $utc, $fundId, $sourceKey, $sourceUrl, $coverageKind, $coverageProfile,
                $referenceDate, $outcome, $violationCode, $message, $metricsJson, $snapshotId);
            """;
        command.Parameters.AddWithValue("$utc", occurredAtUtc.ToString("O"));
        command.Parameters.AddWithValue("$fundId", fundId);
        command.Parameters.AddWithValue("$sourceKey", sourceKey);
        command.Parameters.AddWithValue("$sourceUrl", sourceUrl);
        command.Parameters.AddWithValue("$coverageKind", import.Coverage.Kind);
        command.Parameters.AddWithValue("$coverageProfile", import.Coverage.Profile);
        command.Parameters.AddWithValue("$referenceDate", FormatDate(import.IssuerReferenceDate));
        command.Parameters.AddWithValue("$outcome", decision.IsValid ? "accepted" : "rejected");
        command.Parameters.AddWithValue("$violationCode", (object?)decision.ViolationCode ?? DBNull.Value);
        command.Parameters.AddWithValue("$message", decision.Message);
        command.Parameters.AddWithValue("$metricsJson", metricsJson);
        command.Parameters.AddWithValue("$snapshotId", snapshotId.HasValue ? snapshotId.Value : (object)DBNull.Value);
        command.ExecuteNonQuery();
    }

    private static StoredSnapshot? ReadSnapshot(SqliteConnection connection, long snapshotId)
    {
        string fundIsin;
        DateOnly referenceDate;
        DateTimeOffset retrievedAtUtc;
        DateTimeOffset importedAtUtc;
        string sourceKey;
        string sourceUrl;
        SnapshotCoverage coverage;
        string contentHash;
        int positionCount;
        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT f.isin, s.issuer_reference_date, s.retrieved_utc, s.imported_utc, s.source_key, s.source_url,
                       s.coverage_kind, s.coverage_profile, s.content_hash, s.position_count
                FROM fund_snapshots s
                JOIN funds f ON f.id = s.fund_id
                WHERE s.id = $id;
                """;
            command.Parameters.AddWithValue("$id", snapshotId);
            using var reader = command.ExecuteReader();
            if (!reader.Read())
            {
                return null;
            }

            fundIsin = reader.GetString(0);
            referenceDate = DateOnly.ParseExact(reader.GetString(1), "yyyy-MM-dd", CultureInfo.InvariantCulture);
            retrievedAtUtc = ParseUtc(reader.GetString(2));
            importedAtUtc = ParseUtc(reader.GetString(3));
            sourceKey = reader.GetString(4);
            sourceUrl = reader.GetString(5);
            coverage = SnapshotCoverage.FromStorage(reader.GetString(6), reader.GetString(7));
            contentHash = reader.GetString(8);
            positionCount = reader.GetInt32(9);
        }

        var positions = new List<StoredPosition>();
        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT position_index, position_isin, name, ticker, weight_percent, country, sector, currency, asset_class
                FROM snapshot_positions
                WHERE snapshot_id = $id
                ORDER BY position_index;
                """;
            command.Parameters.AddWithValue("$id", snapshotId);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                positions.Add(new StoredPosition(
                    reader.GetInt32(0),
                    reader.IsDBNull(1) ? null : reader.GetString(1),
                    reader.IsDBNull(2) ? null : reader.GetString(2),
                    reader.IsDBNull(3) ? null : reader.GetString(3),
                    ParseDecimal(reader.GetString(4)),
                    reader.IsDBNull(5) ? null : reader.GetString(5),
                    reader.IsDBNull(6) ? null : reader.GetString(6),
                    reader.IsDBNull(7) ? null : reader.GetString(7),
                    reader.IsDBNull(8) ? null : reader.GetString(8)));
            }
        }

        return new StoredSnapshot(
            snapshotId,
            fundIsin,
            referenceDate,
            retrievedAtUtc,
            importedAtUtc,
            sourceKey,
            sourceUrl,
            coverage,
            contentHash,
            positionCount,
            positions);
    }

    private static string ComputeContentHash(SnapshotImport import, IReadOnlyList<HoldingPosition> positions, string sourceKey, string sourceUrl)
    {
        var canonical = new
        {
            fundIsin = NormalizeIsin(import.FundIsin),
            issuerReferenceDate = FormatDate(import.IssuerReferenceDate),
            sourceKey,
            sourceUrl,
            coverageKind = import.Coverage.Kind,
            coverageProfile = import.Coverage.Profile,
            positions = positions.Select((position, index) => new
            {
                index,
                isin = position.Isin,
                name = position.Name,
                ticker = position.Ticker,
                weightPercent = FormatDecimal(position.WeightPercent),
                country = position.Country,
                sector = position.Sector,
                currency = position.Currency,
                assetClass = position.AssetClass,
            }).ToArray(),
        };
        var json = JsonSerializer.Serialize(canonical, CanonicalJsonOptions);
        return Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(json))).ToLowerInvariant();
    }

    private static string NormalizeIsin(string isin)
    {
        if (string.IsNullOrWhiteSpace(isin))
        {
            throw new ArgumentException("ISIN must not be empty.", nameof(isin));
        }

        return isin.Trim().ToUpperInvariant();
    }

    private static string FormatDate(DateOnly value) => value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static DateTimeOffset ParseUtc(string value)
        => DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

    private static decimal ParseDecimal(string value)
        => decimal.Parse(value, NumberStyles.Number, CultureInfo.InvariantCulture);

    private static string FormatDecimal(decimal value)
    {
        var text = value.ToString(CultureInfo.InvariantCulture);
        if (text.Contains('.', StringComparison.Ordinal))
        {
            text = text.TrimEnd('0').TrimEnd('.');
        }

        return text is "-0" or "" ? "0" : text;
    }

    private sealed record RowRuleBaseline(long SnapshotId, int PositionCount);

    private sealed record ValidationDecision(bool IsValid, string? ViolationCode, string Message, Dictionary<string, object?> Metrics)
    {
        public static ValidationDecision Valid(Dictionary<string, object?> metrics)
            => new(true, null, "validated", metrics);

        public static ValidationDecision Invalid(string code, string message, Dictionary<string, object?> metrics)
            => new(false, code, message, metrics);
    }
}
