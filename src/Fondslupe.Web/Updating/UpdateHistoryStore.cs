using Fondslupe.Web.Infrastructure;
using Microsoft.Data.Sqlite;

namespace Fondslupe.Web.Updating;

/// <summary>Persists update settings snapshots and append-only update history in SQLite.</summary>
public sealed class UpdateHistoryStore
{
    private readonly DatabaseInitializer _database;

    /// <summary>Initializes the store.</summary>
    public UpdateHistoryStore(DatabaseInitializer database)
    {
        _database = database;
    }

    /// <summary>Persists the effective non-secret update settings snapshot for restart-safe inspection.</summary>
    public void SaveSettingsSnapshot(UpdateSettingsSnapshot settings, DateTimeOffset updatedAtUtc)
    {
        using var connection = _database.OpenConnection();
        connection.Open();
        using var transaction = connection.BeginTransaction();
        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["selfUpdateEnabled"] = settings.SelfUpdateEnabled ? "true" : "false",
            ["checkIntervalMinutes"] = settings.CheckIntervalMinutes.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["scheduledTimeUtc"] = settings.ScheduledTimeUtc,
            ["channel"] = settings.Channel,
            ["allowPrereleaseUpdates"] = settings.AllowPrereleaseUpdates ? "true" : "false",
            ["repositoryOwner"] = settings.RepositoryOwner,
            ["repositoryName"] = settings.RepositoryName,
            ["workspaceDirectory"] = settings.WorkspaceDirectory,
        };

        foreach (var (key, value) in values)
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                INSERT INTO update_settings (key, value, updated_utc) VALUES ($key, $value, $utc)
                ON CONFLICT(key) DO UPDATE SET value = excluded.value, updated_utc = excluded.updated_utc;
                """;
            command.Parameters.AddWithValue("$key", key);
            command.Parameters.AddWithValue("$value", value);
            command.Parameters.AddWithValue("$utc", updatedAtUtc.ToString("O"));
            command.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    /// <summary>Returns the persisted effective settings as key/value pairs.</summary>
    public IReadOnlyDictionary<string, string> GetSettingsSnapshot()
    {
        using var connection = _database.OpenConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT key, value FROM update_settings ORDER BY key";
        using var reader = command.ExecuteReader();
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        while (reader.Read())
        {
            result[reader.GetString(0)] = reader.GetString(1);
        }

        return result;
    }

    /// <summary>Appends one update operation result to the restart-safe history.</summary>
    public void Record(UpdateOperationResult result)
    {
        using var connection = _database.OpenConnection();
        connection.Open();
        Insert(connection, result);
    }

    /// <summary>
    /// Appends an audit event only when its deterministic cross-process event identifier is not already present.
    /// Existence check and insert are one atomic SQLite INSERT ... SELECT statement, so concurrent startup
    /// reconciliation in two application processes cannot pass the same check before either insert commits.
    /// </summary>
    public bool RecordIfAuditEventAbsent(UpdateOperationResult result, string auditEventId)
    {
        using var connection = _database.OpenConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO update_history (
                occurred_utc, trigger_kind, operation, outcome, state, library_result_code,
                application_error_code, message, available_version, details_json)
            SELECT $utc, $trigger, $operation, $outcome, $state, $code, $error, $message, $version, $details
            WHERE NOT EXISTS (
                SELECT 1 FROM update_history WHERE instr(details_json, $needle) > 0
            );
            """;
        command.Parameters.AddWithValue("$utc", result.OccurredAtUtc.ToString("O"));
        command.Parameters.AddWithValue("$trigger", result.Trigger.ToString());
        command.Parameters.AddWithValue("$operation", result.Operation.ToString());
        command.Parameters.AddWithValue("$outcome", result.Outcome);
        command.Parameters.AddWithValue("$state", result.State);
        command.Parameters.AddWithValue("$code", result.LibraryResultCode);
        command.Parameters.AddWithValue("$error", (object?)result.ApplicationErrorCode ?? DBNull.Value);
        command.Parameters.AddWithValue("$message", result.Message);
        command.Parameters.AddWithValue("$version", (object?)result.AvailableVersion ?? DBNull.Value);
        command.Parameters.AddWithValue("$details", (object?)result.DetailsJson ?? DBNull.Value);
        command.Parameters.AddWithValue("$needle", "\"auditEventId\":\"" + auditEventId + "\"");
        return command.ExecuteNonQuery() == 1;
    }

    private static void Insert(SqliteConnection connection, UpdateOperationResult result)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO update_history (
                occurred_utc, trigger_kind, operation, outcome, state, library_result_code,
                application_error_code, message, available_version, details_json)
            VALUES ($utc, $trigger, $operation, $outcome, $state, $code, $error, $message, $version, $details);
            """;
        command.Parameters.AddWithValue("$utc", result.OccurredAtUtc.ToString("O"));
        command.Parameters.AddWithValue("$trigger", result.Trigger.ToString());
        command.Parameters.AddWithValue("$operation", result.Operation.ToString());
        command.Parameters.AddWithValue("$outcome", result.Outcome);
        command.Parameters.AddWithValue("$state", result.State);
        command.Parameters.AddWithValue("$code", result.LibraryResultCode);
        command.Parameters.AddWithValue("$error", (object?)result.ApplicationErrorCode ?? DBNull.Value);
        command.Parameters.AddWithValue("$message", result.Message);
        command.Parameters.AddWithValue("$version", (object?)result.AvailableVersion ?? DBNull.Value);
        command.Parameters.AddWithValue("$details", (object?)result.DetailsJson ?? DBNull.Value);
        command.ExecuteNonQuery();
    }

    /// <summary>Returns newest first update history entries.</summary>
    public IReadOnlyList<UpdateHistoryEntry> GetHistory(int limit = 100)
    {
        using var connection = _database.OpenConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, occurred_utc, trigger_kind, operation, outcome, state, library_result_code,
                   application_error_code, message, available_version, details_json
            FROM update_history
            ORDER BY id DESC
            LIMIT $limit;
            """;
        command.Parameters.AddWithValue("$limit", Math.Clamp(limit, 1, 1000));
        using var reader = command.ExecuteReader();
        var entries = new List<UpdateHistoryEntry>();
        while (reader.Read())
        {
            entries.Add(new UpdateHistoryEntry(
                reader.GetInt64(0),
                DateTimeOffset.Parse(reader.GetString(1), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind),
                Enum.Parse<UpdateTriggerKind>(reader.GetString(2)),
                Enum.Parse<UpdateOperationKind>(reader.GetString(3)),
                reader.GetString(4),
                reader.GetString(5),
                reader.GetString(6),
                reader.IsDBNull(7) ? null : reader.GetString(7),
                reader.GetString(8),
                reader.IsDBNull(9) ? null : reader.GetString(9),
                reader.IsDBNull(10) ? null : reader.GetString(10)));
        }

        return entries;
    }

    /// <summary>Returns the newest recorded automatic full-run attempt, if any.</summary>
    public DateTimeOffset? GetLastAutomaticRunAttemptUtc()
    {
        using var connection = _database.OpenConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT occurred_utc FROM update_history
            WHERE trigger_kind = 'Automatic'
            ORDER BY id DESC LIMIT 1;
            """;
        var value = command.ExecuteScalar() as string;
        return value is null
            ? null
            : DateTimeOffset.Parse(value, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind);
    }
}
