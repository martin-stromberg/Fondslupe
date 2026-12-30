namespace Fondslupe.Web.Security;

/// <summary>Canonical machine-client scopes. No scope implies another scope.</summary>
public static class ClientScopes
{
    /// <summary>Read current holdings and fund status when those endpoints are introduced.</summary>
    public const string DataRead = "data:read";

    /// <summary>Read snapshot history, changes and future data-analysis tools.</summary>
    public const string AnalysisRead = "analysis:read";

    /// <summary>Control update status, release checks, update application and update history.</summary>
    public const string UpdateControl = "update:control";

    /// <summary>Read operational health, probe state and operational alerts when those endpoints are introduced.</summary>
    public const string OperationsRead = "operations:read";

    /// <summary>Execute explicitly scoped write operations such as future alert acknowledgement.</summary>
    public const string OperationsControl = "operations:control";

    /// <summary>Use machine administration endpoints when those endpoints are introduced.</summary>
    public const string Admin = "admin";

    /// <summary>Gets every currently valid scope in canonical order.</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        DataRead,
        AnalysisRead,
        UpdateControl,
        OperationsRead,
        OperationsControl,
        Admin,
    ];

    /// <summary>Determines whether a scope is part of the server-side scope matrix.</summary>
    /// <param name="scope">The scope to validate.</param>
    /// <returns><c>true</c> when the scope is known; otherwise <c>false</c>.</returns>
    public static bool IsKnown(string scope) => All.Contains(scope, StringComparer.Ordinal);
}

/// <summary>Lifecycle status values of a machine client. Values are stored explicitly in SQLite.</summary>
public static class MachineClientStatuses
{
    /// <summary>The client may authenticate when token, scope and IP rules allow it.</summary>
    public const string Active = "active";

    /// <summary>The client is blocked but remains auditable and can be rotated or deleted.</summary>
    public const string Revoked = "revoked";

    /// <summary>The client is tombstoned and can never authenticate again; audit history is retained.</summary>
    public const string Deleted = "deleted";
}

/// <summary>Persistent machine-client representation without token material or token hash.</summary>
/// <param name="Id">Stable numeric client identity.</param>
/// <param name="Name">Operator-assigned unique display name.</param>
/// <param name="Status">Current lifecycle status.</param>
/// <param name="Scopes">Explicitly granted scopes.</param>
/// <param name="IpRules">Optional exact-IP or CIDR rules.</param>
/// <param name="CreatedAtUtc">Creation time in UTC.</param>
/// <param name="RotatedAtUtc">Most recent token rotation time in UTC, if any.</param>
/// <param name="RevokedAtUtc">Revocation time in UTC, if any.</param>
/// <param name="DeletedAtUtc">Deletion tombstone time in UTC, if any.</param>
/// <param name="LastUsedAtUtc">Most recent successful HTTP/MCP use in UTC, if any.</param>
public sealed record MachineClient(
    long Id,
    string Name,
    string Status,
    IReadOnlyList<string> Scopes,
    IReadOnlyList<string> IpRules,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? RotatedAtUtc,
    DateTimeOffset? RevokedAtUtc,
    DateTimeOffset? DeletedAtUtc,
    DateTimeOffset? LastUsedAtUtc);

/// <summary>Result of a token-issuing provisioning operation. The token is present only once in memory and output.</summary>
/// <param name="Client">The created or updated public client representation.</param>
/// <param name="Token">The one-time plaintext token. It is never persisted or audited.</param>
public sealed record ProvisionedMachineClient(MachineClient Client, string Token);

/// <summary>Access decision of the shared machine-client security core.</summary>
/// <param name="Allowed">Whether the request is allowed.</param>
/// <param name="ClientId">The matched client id when a token could be attributed.</param>
/// <param name="ClientName">The matched client name when a token could be attributed.</param>
/// <param name="ErrorCode">Stable machine-readable denial code.</param>
/// <param name="Reason">Non-secret operator-readable denial reason.</param>
/// <param name="HttpStatusCode">HTTP status appropriate for the denial; zero when allowed.</param>
public sealed record ClientAccessDecision(
    bool Allowed,
    long? ClientId,
    string? ClientName,
    string? ErrorCode,
    string? Reason,
    int HttpStatusCode)
{
    /// <summary>Creates a successful decision.</summary>
    /// <param name="clientId">The authenticated client id.</param>
    /// <param name="clientName">The authenticated client name.</param>
    /// <returns>The allowed access decision.</returns>
    public static ClientAccessDecision Success(long clientId, string clientName) =>
        new(true, clientId, clientName, null, null, 0);
}

/// <summary>Append-only client audit event. It deliberately contains no token plaintext and no full token hash.</summary>
/// <param name="Id">Audit row identity.</param>
/// <param name="OccurredAtUtc">Event time in UTC.</param>
/// <param name="Surface">Originating surface: CLI, HTTP or MCP.</param>
/// <param name="Endpoint">Logical endpoint or administration action.</param>
/// <param name="ClientId">Attributed client id, if known.</param>
/// <param name="ClientName">Attributed client name snapshot, if known.</param>
/// <param name="RequiredScope">Scope required by the access decision, if applicable.</param>
/// <param name="Outcome">Allowed or denied outcome.</param>
/// <param name="Reason">Stable non-secret reason.</param>
/// <param name="RemoteIp">Observed remote IP or null for local CLI operations.</param>
public sealed record ClientAuditEvent(
    long Id,
    DateTimeOffset OccurredAtUtc,
    string Surface,
    string Endpoint,
    long? ClientId,
    string? ClientName,
    string? RequiredScope,
    string Outcome,
    string? Reason,
    string? RemoteIp);
