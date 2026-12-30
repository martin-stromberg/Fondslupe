namespace Fondslupe.Web.Updating;

/// <summary>Validates and prepares the configured update workspace.</summary>
public static class UpdateWorkspace
{
    /// <summary>Creates the workspace and proves writability without leaving probe data behind.</summary>
    public static void EnsureWritable(string workspaceDirectory)
    {
        try
        {
            Directory.CreateDirectory(workspaceDirectory);
            // Unique probe names avoid false writability failures when independent application
            // instances start concurrently; the probe proves directory writability only and is not a lock.
            var probe = Path.Combine(workspaceDirectory, ".write-probe-" + Guid.NewGuid().ToString("N"));
            File.WriteAllText(probe, "probe");
            File.Delete(probe);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException(
                "The configured update workspace is not writable. Configure a writable directory via 'Fondslupe:Update:WorkspaceDirectory'.",
                ex);
        }
    }
}
