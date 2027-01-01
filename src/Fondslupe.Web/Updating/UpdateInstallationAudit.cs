namespace Fondslupe.Web.Updating;

/// <summary>Names and deterministic audit identifiers for the rollback-safe, cross-process installation audit trail.</summary>
public static class UpdateInstallationAudit
{
    /// <summary>File written by the detached installation script in the update workspace before it releases the msTools lock.</summary>
    public const string ResultMarkerFileName = "update-installation-result.json";

    /// <summary>Gets the full path of the pending installation-result marker.</summary>
    public static string GetResultMarkerPath(string workspaceRoot) => Path.Combine(workspaceRoot, ResultMarkerFileName);

    /// <summary>Gets the attempt-specific consumed marker path used after successful database reconciliation.</summary>
    public static string GetReconciledMarkerPath(string workspaceRoot, string installationAttemptId)
        => Path.Combine(workspaceRoot, $"update-installation-result.{installationAttemptId}.reconciled.json");

    /// <summary>Gets the deterministic audit identifier of the pre-update backup event.</summary>
    public static string BackupEventId(string installationAttemptId) => installationAttemptId + ":backup";

    /// <summary>Gets the deterministic audit identifier of the final apply event.</summary>
    public static string ApplyEventId(string installationAttemptId) => installationAttemptId + ":apply";

    /// <summary>Gets the deterministic audit identifier of the rollback event.</summary>
    public static string RollbackEventId(string installationAttemptId) => installationAttemptId + ":rollback";
}
