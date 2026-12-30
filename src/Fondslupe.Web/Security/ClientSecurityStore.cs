using System.Data;
using System.Globalization;
using System.Net;
using Fondslupe.Web.Infrastructure;
using Microsoft.Data.Sqlite;

namespace Fondslupe.Web.Security;

/// <summary>
/// SQLite-backed machine-client administration, authentication and audit store. It is the single
/// security core shared by CLI, HTTP and MCP; no network-facing administration is exposed by this class.
/// </summary>
public sealed class ClientSecurityStore
{
    private readonly DatabaseInitializer _database;
    private readonly object _gate = new();
    private readonly object _initializationGate = new();
    private volatile bool _initialized;

    /// <summary>Initializes a new instance of the <see cref="ClientSecurityStore"/> class.</summary>
    /// <param name="database">The operational database initializer/connection factory.</param>
    public ClientSecurityStore(DatabaseInitializer database)
    {
        _database = database;
    }

    /// <summary>Creates a client with explicit scopes and optional IP rules.</summary>
    /// <param name="name">Unique operator-assigned client name.</param>
    /// <param name="scopes">Explicit scopes; an empty set creates a fully locked client.</param>
    /// <param name="ipRules">Optional exact-IP or CIDR rules.</param>
    /// <returns>The public client representation plus the one-time plaintext token.</returns>
    public ProvisionedMachineClient CreateClient(string name, IEnumerable<string> scopes, IEnumerable<string>? ipRules = null)
    {
        var normalizedName = ValidateName(name);
        var normalizedScopes = ValidateScopes(scopes);
        var normalizedRules = ValidateIpRules(ipRules);
        var token = ClientTokenService.GenerateToken();
        var tokenHash = ClientTokenService.HashToken(token);
        var utcNow = DateTimeOffset.UtcNow;

        lock (_gate)
        {
            using var connection = OpenInitializedConnection();
            using var transaction = connection.BeginTransaction();
            long clientId;
            try
            {
                using (var insert = connection.CreateCommand())
                {
                    insert.Transaction = transaction;
                    insert.CommandText = """
                        INSERT INTO clients (name, token_hash, status, created_utc)
                        VALUES ($name, $hash, $status, $utc);
                        SELECT last_insert_rowid();
                        """;
                    insert.Parameters.AddWithValue("$name", normalizedName);
                    insert.Parameters.AddWithValue("$hash", tokenHash);
                    insert.Parameters.AddWithValue("$status", MachineClientStatuses.Active);
                    insert.Parameters.AddWithValue("$utc", FormatUtc(utcNow));
                    clientId = (long)(insert.ExecuteScalar() ?? 0L);
                }

                InsertScopes(connection, transaction, clientId, normalizedScopes, utcNow);
                InsertIpRules(connection, transaction, clientId, normalizedRules, utcNow);
                WriteAudit(connection, transaction, "cli", "clients.create", clientId, normalizedName, null, "allowed", "created", null, utcNow);
                transaction.Commit();
            }
            catch (SqliteException ex) when (ex.SqliteErrorCode == 19)
            {
                transaction.Rollback();
                throw new InvalidOperationException($"A client named '{normalizedName}' already exists.", ex);
            }
            catch
            {
                transaction.Rollback();
                throw;
            }

            var client = new MachineClient(clientId, normalizedName, MachineClientStatuses.Active, normalizedScopes, normalizedRules, utcNow, null, null, null, null);
            return new ProvisionedMachineClient(client, token);
        }
    }

    /// <summary>Lists all clients without token hashes or token material.</summary>
    /// <returns>All clients ordered by case-insensitive name.</returns>
    public IReadOnlyList<MachineClient> ListClients()
    {
        lock (_gate)
        {
            using var connection = OpenInitializedConnection();
            return ListClients(connection);
        }
    }

    /// <summary>Gets a client by case-insensitive name.</summary>
    /// <param name="name">The client name.</param>
    /// <returns>The client when found; otherwise null.</returns>
    public MachineClient? GetClient(string name)
    {
        lock (_gate)
        {
            using var connection = OpenInitializedConnection();
            return GetClient(connection, name);
        }
    }

    /// <summary>Adds and/or removes individual scopes without token rotation or unrelated scope mutation.</summary>
    /// <param name="name">The client name.</param>
    /// <param name="addScopes">Scopes to grant.</param>
    /// <param name="removeScopes">Scopes to withdraw.</param>
    /// <returns>The updated client.</returns>
    public MachineClient SetScopes(string name, IEnumerable<string> addScopes, IEnumerable<string> removeScopes)
    {
        var normalizedName = ValidateName(name);
        var adds = ValidateScopes(addScopes, allowEmpty: true);
        var removes = ValidateScopes(removeScopes, allowEmpty: true);
        var utcNow = DateTimeOffset.UtcNow;

        lock (_gate)
        {
            using var connection = OpenInitializedConnection();
            using var transaction = connection.BeginTransaction();
            var client = GetClient(connection, normalizedName, transaction)
                ?? throw new InvalidOperationException($"Client '{normalizedName}' does not exist.");
            if (client.Status == MachineClientStatuses.Deleted)
            {
                throw new InvalidOperationException($"Client '{normalizedName}' is deleted and cannot be modified.");
            }

            foreach (var scope in adds)
            {
                using var insert = connection.CreateCommand();
                insert.Transaction = transaction;
                insert.CommandText = "INSERT OR IGNORE INTO client_scopes (client_id, scope, granted_utc) VALUES ($id, $scope, $utc)";
                insert.Parameters.AddWithValue("$id", client.Id);
                insert.Parameters.AddWithValue("$scope", scope);
                insert.Parameters.AddWithValue("$utc", FormatUtc(utcNow));
                insert.ExecuteNonQuery();
            }

            foreach (var scope in removes)
            {
                using var delete = connection.CreateCommand();
                delete.Transaction = transaction;
                delete.CommandText = "DELETE FROM client_scopes WHERE client_id = $id AND scope = $scope";
                delete.Parameters.AddWithValue("$id", client.Id);
                delete.Parameters.AddWithValue("$scope", scope);
                delete.ExecuteNonQuery();
            }

            var reason = $"added={string.Join(',', adds)};removed={string.Join(',', removes)}";
            WriteAudit(connection, transaction, "cli", "clients.set-scopes", client.Id, client.Name, null, "allowed", reason, null, utcNow);
            transaction.Commit();
            return GetClient(connection, normalizedName)!;
        }
    }

    /// <summary>Adds and/or removes individual exact-IP/CIDR rules without token rotation.</summary>
    /// <param name="name">The client name.</param>
    /// <param name="addRules">Rules to add.</param>
    /// <param name="removeRules">Rules to remove.</param>
    /// <returns>The updated client.</returns>
    public MachineClient SetIpRules(string name, IEnumerable<string> addRules, IEnumerable<string> removeRules)
    {
        var normalizedName = ValidateName(name);
        var adds = ValidateIpRules(addRules);
        var removes = ValidateIpRules(removeRules);
        var utcNow = DateTimeOffset.UtcNow;

        lock (_gate)
        {
            using var connection = OpenInitializedConnection();
            using var transaction = connection.BeginTransaction();
            var client = GetClient(connection, normalizedName, transaction)
                ?? throw new InvalidOperationException($"Client '{normalizedName}' does not exist.");
            if (client.Status == MachineClientStatuses.Deleted)
            {
                throw new InvalidOperationException($"Client '{normalizedName}' is deleted and cannot be modified.");
            }

            foreach (var rule in adds)
            {
                using var insert = connection.CreateCommand();
                insert.Transaction = transaction;
                insert.CommandText = "INSERT OR IGNORE INTO client_ip_rules (client_id, rule, created_utc) VALUES ($id, $rule, $utc)";
                insert.Parameters.AddWithValue("$id", client.Id);
                insert.Parameters.AddWithValue("$rule", rule);
                insert.Parameters.AddWithValue("$utc", FormatUtc(utcNow));
                insert.ExecuteNonQuery();
            }

            foreach (var rule in removes)
            {
                using var delete = connection.CreateCommand();
                delete.Transaction = transaction;
                delete.CommandText = "DELETE FROM client_ip_rules WHERE client_id = $id AND rule = $rule";
                delete.Parameters.AddWithValue("$id", client.Id);
                delete.Parameters.AddWithValue("$rule", rule);
                delete.ExecuteNonQuery();
            }

            var reason = $"added={string.Join(',', adds)};removed={string.Join(',', removes)}";
            WriteAudit(connection, transaction, "cli", "clients.set-ip-rules", client.Id, client.Name, null, "allowed", reason, null, utcNow);
            transaction.Commit();
            return GetClient(connection, normalizedName)!;
        }
    }

    /// <summary>Revokes a client. The decision is effective for the very next authentication request.</summary>
    /// <param name="name">The client name.</param>
    /// <returns>The updated client.</returns>
    public MachineClient RevokeClient(string name)
    {
        return ChangeLifecycleState(name, MachineClientStatuses.Revoked, "clients.revoke");
    }

    /// <summary>Tombstones a client. The token can never authenticate again while audit history remains intact.</summary>
    /// <param name="name">The client name.</param>
    /// <returns>The updated client.</returns>
    public MachineClient DeleteClient(string name)
    {
        return ChangeLifecycleState(name, MachineClientStatuses.Deleted, "clients.delete");
    }

    /// <summary>Rotates a token atomically. The old token is invalid as soon as this method commits.</summary>
    /// <param name="name">The client name.</param>
    /// <returns>The updated client plus the one-time new plaintext token.</returns>
    public ProvisionedMachineClient RotateClient(string name)
    {
        var normalizedName = ValidateName(name);
        var token = ClientTokenService.GenerateToken();
        var tokenHash = ClientTokenService.HashToken(token);
        var utcNow = DateTimeOffset.UtcNow;

        lock (_gate)
        {
            using var connection = OpenInitializedConnection();
            using var transaction = connection.BeginTransaction();
            var client = GetClient(connection, normalizedName, transaction)
                ?? throw new InvalidOperationException($"Client '{normalizedName}' does not exist.");
            if (client.Status == MachineClientStatuses.Deleted)
            {
                throw new InvalidOperationException($"Client '{normalizedName}' is deleted and cannot be rotated.");
            }

            using (var update = connection.CreateCommand())
            {
                update.Transaction = transaction;
                update.CommandText = "UPDATE clients SET token_hash = $hash, rotated_utc = $utc WHERE id = $id";
                update.Parameters.AddWithValue("$hash", tokenHash);
                update.Parameters.AddWithValue("$utc", FormatUtc(utcNow));
                update.Parameters.AddWithValue("$id", client.Id);
                update.ExecuteNonQuery();
            }

            WriteAudit(connection, transaction, "cli", "clients.rotate", client.Id, client.Name, null, "allowed", "rotated", null, utcNow);
            transaction.Commit();

            var updated = GetClient(connection, normalizedName)!;
            return new ProvisionedMachineClient(updated, token);
        }
    }

    /// <summary>
    /// Authenticates and authorizes one machine request, audits the decision and records successful use.
    /// Client state, token hash, scopes and IP rules are read freshly for every call.
    /// </summary>
    /// <param name="authorizationHeader">The raw Authorization header.</param>
    /// <param name="remoteIp">The immediate remote IP address, if known.</param>
    /// <param name="surface">The logical surface, normally <c>http</c> or <c>mcp</c>.</param>
    /// <param name="endpoint">The logical endpoint being accessed.</param>
    /// <param name="requiredScope">The exact scope required by the endpoint.</param>
    /// <returns>The auditable access decision.</returns>
    public ClientAccessDecision Authenticate(string? authorizationHeader, IPAddress? remoteIp, string surface, string endpoint, string requiredScope)
    {
        if (!ClientScopes.IsKnown(requiredScope))
        {
            throw new InvalidOperationException($"Endpoint requires unknown scope '{requiredScope}'.");
        }

        var utcNow = DateTimeOffset.UtcNow;
        var remoteIpText = remoteIp?.ToString();
        lock (_gate)
        {
            using var connection = OpenInitializedConnection();
            using var transaction = connection.BeginTransaction();
            // The audit row is written before reading token state. Besides preserving the final decision,
            // this write acquires SQLite write serialization across the service and the separate local CLI
            // process. A rotation/revocation that commits first is therefore observed by a waiting
            // authentication; if authentication wins the write window, rotation can only commit afterwards.
            var auditId = WritePendingAudit(connection, transaction, surface, endpoint, requiredScope, remoteIpText, utcNow);

            ClientAccessDecision Finish(bool allowed, long? clientId, string? clientName, string? code, string? reason, int status)
            {
                CompleteAudit(connection, transaction, auditId, clientId, clientName, allowed ? "allowed" : "denied", code ?? reason);
                if (allowed && clientId.HasValue)
                {
                    using var update = connection.CreateCommand();
                    update.Transaction = transaction;
                    update.CommandText = "UPDATE clients SET last_used_utc = $utc WHERE id = $id";
                    update.Parameters.AddWithValue("$utc", FormatUtc(utcNow));
                    update.Parameters.AddWithValue("$id", clientId.Value);
                    update.ExecuteNonQuery();
                }

                transaction.Commit();
                return new ClientAccessDecision(allowed, clientId, clientName, code, reason, status);
            }

            if (string.IsNullOrWhiteSpace(authorizationHeader))
            {
                return Finish(false, null, null, "CLIENT_TOKEN_MISSING", "Missing bearer token.", StatusCodes.Status401Unauthorized);
            }

            var parts = authorizationHeader.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length != 2 || !string.Equals(parts[0], "Bearer", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(parts[1]))
            {
                return Finish(false, null, null, "CLIENT_TOKEN_MALFORMED", "Malformed bearer token.", StatusCodes.Status401Unauthorized);
            }

            var presentedHash = ClientTokenService.HashToken(parts[1]);
            var rows = ListClientSecurityRows(connection, transaction);
            ClientSecurityRow? matched = null;
            foreach (var row in rows)
            {
                // Deliberately no early exit and no SQL hash equality: every persisted hash is compared
                // through the constant-time primitive so token validity does not depend on client position.
                if (ClientTokenService.FixedTimeEqualsHex(presentedHash, row.TokenHash))
                {
                    matched = row;
                }
            }

            if (matched is null)
            {
                return Finish(false, null, null, "CLIENT_TOKEN_INVALID", "Unknown client token.", StatusCodes.Status401Unauthorized);
            }

            if (matched.Client.Status == MachineClientStatuses.Revoked)
            {
                return Finish(false, matched.Client.Id, matched.Client.Name, "CLIENT_REVOKED", "Client is revoked.", StatusCodes.Status401Unauthorized);
            }

            if (matched.Client.Status == MachineClientStatuses.Deleted)
            {
                return Finish(false, matched.Client.Id, matched.Client.Name, "CLIENT_DELETED", "Client is deleted.", StatusCodes.Status401Unauthorized);
            }

            if (!ClientIpRuleMatcher.IsAllowed(matched.Client.IpRules, remoteIp))
            {
                return Finish(false, matched.Client.Id, matched.Client.Name, "CLIENT_IP_FORBIDDEN", "Remote IP is not allowed for this client.", StatusCodes.Status403Forbidden);
            }

            if (!matched.Client.Scopes.Contains(requiredScope, StringComparer.Ordinal))
            {
                return Finish(false, matched.Client.Id, matched.Client.Name, "CLIENT_SCOPE_FORBIDDEN", "Client lacks the required scope.", StatusCodes.Status403Forbidden);
            }

            var allowed = Finish(true, matched.Client.Id, matched.Client.Name, null, null, 0);
            return allowed;
        }
    }

    /// <summary>Reads newest-first client audit events for verification and later administrative surfaces.</summary>
    /// <param name="limit">Maximum row count.</param>
    /// <returns>Newest-first audit events without token material.</returns>
    public IReadOnlyList<ClientAuditEvent> GetAuditEvents(int limit = 200)
    {
        lock (_gate)
        {
            using var connection = OpenInitializedConnection();
            using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT id, occurred_utc, surface, endpoint, client_id, client_name, required_scope, outcome, reason, remote_ip
                FROM client_audit_events
                ORDER BY id DESC
                LIMIT $limit
                """;
            command.Parameters.AddWithValue("$limit", limit);
            using var reader = command.ExecuteReader();
            var events = new List<ClientAuditEvent>();
            while (reader.Read())
            {
                events.Add(new ClientAuditEvent(
                    reader.GetInt64(0),
                    ParseUtc(reader.GetString(1)),
                    reader.GetString(2),
                    reader.GetString(3),
                    reader.IsDBNull(4) ? null : reader.GetInt64(4),
                    reader.IsDBNull(5) ? null : reader.GetString(5),
                    reader.IsDBNull(6) ? null : reader.GetString(6),
                    reader.GetString(7),
                    reader.IsDBNull(8) ? null : reader.GetString(8),
                    reader.IsDBNull(9) ? null : reader.GetString(9)));
            }

            return events;
        }
    }

    private MachineClient ChangeLifecycleState(string name, string targetStatus, string auditEndpoint)
    {
        var normalizedName = ValidateName(name);
        var utcNow = DateTimeOffset.UtcNow;
        lock (_gate)
        {
            using var connection = OpenInitializedConnection();
            using var transaction = connection.BeginTransaction();
            var client = GetClient(connection, normalizedName, transaction)
                ?? throw new InvalidOperationException($"Client '{normalizedName}' does not exist.");
            if (client.Status == MachineClientStatuses.Deleted && targetStatus != MachineClientStatuses.Deleted)
            {
                throw new InvalidOperationException($"Client '{normalizedName}' is deleted and cannot be modified.");
            }

            using (var update = connection.CreateCommand())
            {
                update.Transaction = transaction;
                if (targetStatus == MachineClientStatuses.Revoked)
                {
                    update.CommandText = "UPDATE clients SET status = $status, revoked_utc = COALESCE(revoked_utc, $utc) WHERE id = $id";
                }
                else
                {
                    update.CommandText = "UPDATE clients SET status = $status, deleted_utc = COALESCE(deleted_utc, $utc), revoked_utc = COALESCE(revoked_utc, $utc) WHERE id = $id";
                }

                update.Parameters.AddWithValue("$status", targetStatus);
                update.Parameters.AddWithValue("$utc", FormatUtc(utcNow));
                update.Parameters.AddWithValue("$id", client.Id);
                update.ExecuteNonQuery();
            }

            WriteAudit(connection, transaction, "cli", auditEndpoint, client.Id, client.Name, null, "allowed", targetStatus, null, utcNow);
            transaction.Commit();
            return GetClient(connection, normalizedName)!;
        }
    }

    private SqliteConnection OpenInitializedConnection()
    {
        if (!_initialized)
        {
            lock (_initializationGate)
            {
                if (!_initialized)
                {
                    _database.Initialize();
                    _initialized = true;
                }
            }
        }

        var connection = _database.OpenConnection();
        connection.Open();
        // Client administration usually happens from the separate local CLI process while the service is
        // running. A short SQLite busy window is scoped to this security store instead of lowering the
        // command timeout of every operational database consumer.
        using (var busyTimeout = connection.CreateCommand())
        {
            busyTimeout.CommandText = "PRAGMA busy_timeout = 2000";
            busyTimeout.ExecuteNonQuery();
        }

        return connection;
    }

    private static IReadOnlyList<MachineClient> ListClients(SqliteConnection connection)
    {
        var clients = new List<MachineClient>();
        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                SELECT id, name, status, created_utc, rotated_utc, revoked_utc, deleted_utc, last_used_utc
                FROM clients
                ORDER BY name COLLATE NOCASE
                """;
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                clients.Add(ReadClient(reader));
            }
        }

        return clients.Select(client => client with
        {
            Scopes = ReadStrings(connection, "client_scopes", "scope", client.Id),
            IpRules = ReadStrings(connection, "client_ip_rules", "rule", client.Id),
        }).ToArray();
    }

    private static MachineClient? GetClient(SqliteConnection connection, string name, SqliteTransaction? transaction = null)
    {
        MachineClient? client = null;
        using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = """
                SELECT id, name, status, created_utc, rotated_utc, revoked_utc, deleted_utc, last_used_utc
                FROM clients
                WHERE name = $name COLLATE NOCASE
                """;
            command.Parameters.AddWithValue("$name", name);
            using var reader = command.ExecuteReader();
            if (reader.Read())
            {
                client = ReadClient(reader);
            }
        }

        if (client is null)
        {
            return null;
        }

        return client with
        {
            Scopes = ReadStrings(connection, "client_scopes", "scope", client.Id, transaction),
            IpRules = ReadStrings(connection, "client_ip_rules", "rule", client.Id, transaction),
        };
    }

    private static List<ClientSecurityRow> ListClientSecurityRows(SqliteConnection connection, SqliteTransaction transaction)
    {
        var rows = new List<ClientSecurityRow>();
        var values = new List<(long Id, string Hash)>();
        using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = "SELECT id, token_hash FROM clients";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                values.Add((reader.GetInt64(0), reader.GetString(1)));
            }
        }

        foreach (var value in values)
        {
            var client = GetClientById(connection, value.Id, transaction);
            if (client is not null)
            {
                rows.Add(new ClientSecurityRow(client, value.Hash));
            }
        }

        return rows;
    }

    private static MachineClient? GetClientById(SqliteConnection connection, long id, SqliteTransaction? transaction)
    {
        MachineClient? client = null;
        using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = """
                SELECT id, name, status, created_utc, rotated_utc, revoked_utc, deleted_utc, last_used_utc
                FROM clients
                WHERE id = $id
                """;
            command.Parameters.AddWithValue("$id", id);
            using var reader = command.ExecuteReader();
            if (reader.Read())
            {
                client = ReadClient(reader);
            }
        }

        if (client is null)
        {
            return null;
        }

        return client with
        {
            Scopes = ReadStrings(connection, "client_scopes", "scope", client.Id, transaction),
            IpRules = ReadStrings(connection, "client_ip_rules", "rule", client.Id, transaction),
        };
    }

    private static MachineClient ReadClient(SqliteDataReader reader)
    {
        return new MachineClient(
            reader.GetInt64(0),
            reader.GetString(1),
            reader.GetString(2),
            [],
            [],
            ParseUtc(reader.GetString(3)),
            reader.IsDBNull(4) ? null : ParseUtc(reader.GetString(4)),
            reader.IsDBNull(5) ? null : ParseUtc(reader.GetString(5)),
            reader.IsDBNull(6) ? null : ParseUtc(reader.GetString(6)),
            reader.IsDBNull(7) ? null : ParseUtc(reader.GetString(7)));
    }

    private static IReadOnlyList<string> ReadStrings(SqliteConnection connection, string table, string column, long clientId, SqliteTransaction? transaction = null)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"SELECT {column} FROM {table} WHERE client_id = $id ORDER BY {column}";
        command.Parameters.AddWithValue("$id", clientId);
        using var reader = command.ExecuteReader();
        var values = new List<string>();
        while (reader.Read())
        {
            values.Add(reader.GetString(0));
        }

        return values;
    }

    private static void InsertScopes(SqliteConnection connection, SqliteTransaction transaction, long clientId, IReadOnlyList<string> scopes, DateTimeOffset utcNow)
    {
        foreach (var scope in scopes)
        {
            using var insert = connection.CreateCommand();
            insert.Transaction = transaction;
            insert.CommandText = "INSERT INTO client_scopes (client_id, scope, granted_utc) VALUES ($id, $scope, $utc)";
            insert.Parameters.AddWithValue("$id", clientId);
            insert.Parameters.AddWithValue("$scope", scope);
            insert.Parameters.AddWithValue("$utc", FormatUtc(utcNow));
            insert.ExecuteNonQuery();
        }
    }

    private static void InsertIpRules(SqliteConnection connection, SqliteTransaction transaction, long clientId, IReadOnlyList<string> rules, DateTimeOffset utcNow)
    {
        foreach (var rule in rules)
        {
            using var insert = connection.CreateCommand();
            insert.Transaction = transaction;
            insert.CommandText = "INSERT INTO client_ip_rules (client_id, rule, created_utc) VALUES ($id, $rule, $utc)";
            insert.Parameters.AddWithValue("$id", clientId);
            insert.Parameters.AddWithValue("$rule", rule);
            insert.Parameters.AddWithValue("$utc", FormatUtc(utcNow));
            insert.ExecuteNonQuery();
        }
    }

    private static long WritePendingAudit(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string surface,
        string endpoint,
        string? requiredScope,
        string? remoteIp,
        DateTimeOffset occurredUtc)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO client_audit_events (occurred_utc, surface, endpoint, required_scope, outcome, remote_ip)
            VALUES ($utc, $surface, $endpoint, $requiredScope, 'pending', $remoteIp);
            SELECT last_insert_rowid();
            """;
        command.Parameters.AddWithValue("$utc", FormatUtc(occurredUtc));
        command.Parameters.AddWithValue("$surface", surface);
        command.Parameters.AddWithValue("$endpoint", endpoint);
        command.Parameters.AddWithValue("$requiredScope", (object?)requiredScope ?? DBNull.Value);
        command.Parameters.AddWithValue("$remoteIp", (object?)remoteIp ?? DBNull.Value);
        return (long)(command.ExecuteScalar() ?? 0L);
    }

    private static void CompleteAudit(
        SqliteConnection connection,
        SqliteTransaction transaction,
        long auditId,
        long? clientId,
        string? clientName,
        string outcome,
        string? reason)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            UPDATE client_audit_events
            SET client_id = $clientId,
                client_name = $clientName,
                outcome = $outcome,
                reason = $reason
            WHERE id = $id
            """;
        command.Parameters.AddWithValue("$id", auditId);
        command.Parameters.AddWithValue("$clientId", (object?)clientId ?? DBNull.Value);
        command.Parameters.AddWithValue("$clientName", (object?)clientName ?? DBNull.Value);
        command.Parameters.AddWithValue("$outcome", outcome);
        command.Parameters.AddWithValue("$reason", (object?)reason ?? DBNull.Value);
        command.ExecuteNonQuery();
    }

    private static void WriteAudit(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string surface,
        string endpoint,
        long? clientId,
        string? clientName,
        string? requiredScope,
        string outcome,
        string? reason,
        string? remoteIp,
        DateTimeOffset occurredUtc)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO client_audit_events (occurred_utc, surface, endpoint, client_id, client_name, required_scope, outcome, reason, remote_ip)
            VALUES ($utc, $surface, $endpoint, $clientId, $clientName, $requiredScope, $outcome, $reason, $remoteIp)
            """;
        command.Parameters.AddWithValue("$utc", FormatUtc(occurredUtc));
        command.Parameters.AddWithValue("$surface", surface);
        command.Parameters.AddWithValue("$endpoint", endpoint);
        command.Parameters.AddWithValue("$clientId", (object?)clientId ?? DBNull.Value);
        command.Parameters.AddWithValue("$clientName", (object?)clientName ?? DBNull.Value);
        command.Parameters.AddWithValue("$requiredScope", (object?)requiredScope ?? DBNull.Value);
        command.Parameters.AddWithValue("$outcome", outcome);
        command.Parameters.AddWithValue("$reason", (object?)reason ?? DBNull.Value);
        command.Parameters.AddWithValue("$remoteIp", (object?)remoteIp ?? DBNull.Value);
        command.ExecuteNonQuery();
    }

    private static string ValidateName(string name)
    {
        var normalized = name.Trim();
        if (normalized.Length is < 1 or > 200)
        {
            throw new InvalidOperationException("Client name must contain between 1 and 200 characters.");
        }

        if (normalized.Any(char.IsControl))
        {
            throw new InvalidOperationException("Client name must not contain control characters.");
        }

        if (ContainsMachineTokenShape(normalized))
        {
            // Client names are copied into persistent audit. They must never become a second storage
            // location for a one-time bearer token issued by ClientTokenService.
            throw new InvalidOperationException("Client name must not contain machine-token material.");
        }

        return normalized;
    }

    private static bool ContainsMachineTokenShape(string value)
    {
        const string prefix = "flup_";
        const int encodedEntropyLength = 43;
        var index = value.IndexOf(prefix, StringComparison.Ordinal);
        while (index >= 0)
        {
            var encodedStart = index + prefix.Length;
            if (encodedStart + encodedEntropyLength <= value.Length
                && value.Skip(encodedStart).Take(encodedEntropyLength).All(IsBase64UrlCharacter))
            {
                return true;
            }

            index = value.IndexOf(prefix, index + 1, StringComparison.Ordinal);
        }

        return false;

        static bool IsBase64UrlCharacter(char character)
            => character is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '-' or '_';
    }

    private static IReadOnlyList<string> ValidateScopes(IEnumerable<string> scopes, bool allowEmpty = true)
    {
        var normalized = scopes
            .Where(scope => !string.IsNullOrWhiteSpace(scope))
            .Select(scope => scope.Trim())
            .Distinct(StringComparer.Ordinal)
            .OrderBy(scope => scope, StringComparer.Ordinal)
            .ToArray();
        foreach (var scope in normalized)
        {
            if (!ClientScopes.IsKnown(scope))
            {
                throw new InvalidOperationException("Unknown client scope.");
            }
        }

        if (!allowEmpty && normalized.Length == 0)
        {
            throw new InvalidOperationException("At least one scope is required.");
        }

        return normalized;
    }

    private static IReadOnlyList<string> ValidateIpRules(IEnumerable<string>? rules)
    {
        var normalized = (rules ?? [])
            .Where(rule => !string.IsNullOrWhiteSpace(rule))
            .Select(rule => rule.Trim())
            .Distinct(StringComparer.Ordinal)
            .OrderBy(rule => rule, StringComparer.Ordinal)
            .ToArray();
        foreach (var rule in normalized)
        {
            if (!ClientIpRuleMatcher.IsValidRule(rule))
            {
                throw new InvalidOperationException("Invalid client IP rule.");
            }
        }

        return normalized;
    }

    private static string FormatUtc(DateTimeOffset value) => value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private static DateTimeOffset ParseUtc(string value) => DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

    private sealed record ClientSecurityRow(MachineClient Client, string TokenHash);
}
