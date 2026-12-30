using System.ComponentModel;
using Fondslupe.Web.Updating;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Fondslupe.Web.Security;

/// <summary>
/// MCP update tools. This type intentionally contains no authentication or update implementation:
/// transport access is enforced before MCP dispatch by the shared client-security core, and every
/// operation delegates to the Step-2 update orchestration boundary.
/// </summary>
[McpServerToolType]
public sealed class FondslupeUpdateMcpTools(IUpdateOrchestration orchestration)
{
    /// <summary>Reads the current machine-readable update status.</summary>
    /// <returns>The current update status snapshot.</returns>
    [McpServerTool(Name = "update.status", ReadOnly = true, UseStructuredContent = true)]
    [Description("Reads the current Fondslupe update status.")]
    public Task<UpdateStatusSnapshot> GetStatusAsync() => orchestration.GetStatusAsync();

    /// <summary>Checks the configured release source without downloading or installing.</summary>
    /// <returns>The machine-readable check result.</returns>
    [McpServerTool(Name = "update.check", ReadOnly = false, Destructive = false, Idempotent = false, UseStructuredContent = true)]
    [Description("Checks whether a Fondslupe update is available without downloading it.")]
    public Task<UpdateOperationResult> CheckAsync() => orchestration.CheckAsync(UpdateTriggerKind.Manual);

    /// <summary>
    /// Triggers the continuously locked manual update chain (check, download, mandatory backup and apply).
    /// </summary>
    /// <param name="confirmDowntime">Must be true to confirm the controlled downtime caused by installation.</param>
    /// <returns>The machine-readable final result of the continuous update chain.</returns>
    [McpServerTool(Name = "update.apply", ReadOnly = false, Destructive = true, Idempotent = false, UseStructuredContent = true)]
    [Description("Triggers a manual Fondslupe update after explicit downtime confirmation.")]
    public Task<UpdateOperationResult> ApplyAsync([Description("Set true to confirm controlled downtime.")] bool confirmDowntime)
    {
        if (!confirmDowntime)
        {
            // Same validation contract as the HTTP API: McpException messages are propagated into the
            // tool error result by design, so the machine-readable code survives the MCP error hull.
            throw new McpException("DOWNTIME_CONFIRMATION_REQUIRED: confirmDowntime must be true before an update can be triggered.");
        }

        return orchestration.RunManualAsync();
    }

    /// <summary>Reads newest-first persistent update history.</summary>
    /// <param name="limit">Maximum number of entries; must be an integer between 1 and 200, exactly as over HTTP.</param>
    /// <returns>Newest-first update history entries.</returns>
    [McpServerTool(Name = "update.history", ReadOnly = true, UseStructuredContent = true)]
    [Description("Reads newest-first persistent Fondslupe update history.")]
    public IReadOnlyList<UpdateHistoryEntry> GetHistory([Description("Maximum entries, integer between 1 and 200.")] int limit = 100)
    {
        if (limit < 1 || limit > 200)
        {
            // Same validation contract as the HTTP API: reject instead of silently clamping, with the
            // same machine-readable error code carried inside the propagated McpException message.
            throw new McpException("INVALID_HISTORY_LIMIT: limit must be an integer between 1 and 200.");
        }

        return orchestration.GetHistory(limit);
    }
}
