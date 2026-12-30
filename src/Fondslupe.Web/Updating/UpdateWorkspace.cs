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
            var probe = Path.Combine(workspaceDirectory, ".write-probe");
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
