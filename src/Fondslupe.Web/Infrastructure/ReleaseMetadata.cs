using System.Text.Json;

namespace Fondslupe.Web.Infrastructure;

/// <summary>
/// Reads the package-internal <c>release-metadata.json</c> when the application runs
/// from a packaged installation. Development runs typically have no such file.
/// </summary>
public static class ReleaseMetadata
{
    /// <summary>Attempts to read version and commit SHA from the packaged release metadata.</summary>
    public static (string? Version, string? CommitSha) TryRead(string contentRoot)
    {
        try
        {
            var path = Path.Combine(contentRoot, "release-metadata.json");
            if (!File.Exists(path))
            {
                return (null, null);
            }

            using var document = JsonDocument.Parse(File.ReadAllText(path));
            var root = document.RootElement;
            var version = root.TryGetProperty("version", out var v) ? v.GetString() : null;
            var commit = root.TryGetProperty("commitSha", out var c) ? c.GetString() : null;
            return (version, commit);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return (null, null);
        }
    }
}
