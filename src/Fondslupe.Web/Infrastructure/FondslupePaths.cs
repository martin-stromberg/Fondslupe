namespace Fondslupe.Web.Infrastructure;

/// <summary>Resolves operator-configurable application paths without hard-coded machine-local values.</summary>
public static class FondslupePaths
{
    /// <summary>Resolves the data directory from configuration or the default below the content root.</summary>
    public static string ResolveDataDirectory(IConfiguration configuration, string contentRootPath)
    {
        var configured = configuration["Fondslupe:DataDirectory"];
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return Path.GetFullPath(configured);
        }

        return Path.GetFullPath(Path.Combine(contentRootPath, "data"));
    }
}
