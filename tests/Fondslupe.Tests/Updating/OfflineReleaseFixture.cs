using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using msTools.Updater;

namespace Fondslupe.Tests.Updating;

/// <summary>Creates deterministic offline release fixtures using exactly the productive update.json contract.</summary>
internal static class OfflineReleaseFixture
{
    public static string Create(string directory)
    {
        WriteValidManifestAndAssets(directory);
        return directory;
    }

    public static void WriteValidManifestAndAssets(string directory, bool mutateHash = false, bool mutateSize = false)
    {
        Directory.CreateDirectory(directory);
        var win = WriteZipAsset(directory, "Fondslupe-v9.9.9-win-x64.zip");
        var linux = WriteZipAsset(directory, "Fondslupe-v9.9.9-linux-x64.zip");
        const string urlBase = "https" + "://" + "github.com/martin-stromberg/Fondslupe/releases/download/v9.9.9/";
        string Hash(string path) => mutateHash ? new string('0', 64) : Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
        long Size(string path) => new FileInfo(path).Length + (mutateSize ? 1 : 0);
        var manifest = new
        {
            version = "9.9.9",
            releaseNotes = "offline fixture release",
            publishedAt = "2026-01-01T00:00:00.000Z",
            assets = new object[]
            {
                new { platform = "windows", runtimeIdentifier = "win-x64", assetName = Path.GetFileName(win), assetUrl = urlBase + Path.GetFileName(win), sha256 = Hash(win), sizeBytes = Size(win) },
                new { platform = "linux", runtimeIdentifier = "linux-x64", assetName = Path.GetFileName(linux), assetUrl = urlBase + Path.GetFileName(linux), sha256 = Hash(linux), sizeBytes = Size(linux) },
            },
        };
        File.WriteAllText(Path.Combine(directory, "update.json"), JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static string WriteZipAsset(string directory, string fileName)
    {
        var path = Path.Combine(directory, fileName);
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        var entry = archive.CreateEntry("release-metadata.json");
        using var writer = new StreamWriter(entry.Open());
        writer.Write("{\"schemaVersion\":\"1\"}");
        return path;
    }
}

/// <summary>Offline fake release source using exactly the productive update.json contract.</summary>
internal sealed class OfflineFixtureReleaseSource(string sourceDirectory, AutoUpdatePlatformResolver platformResolver) : IAutoUpdateSource
{
    public async Task<AutoUpdateCheckResult> CheckAsync(CancellationToken ct)
    {
        var json = await File.ReadAllTextAsync(Path.Combine(sourceDirectory, "update.json"), ct);
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var version = RequiredString(root, "version");
        var releaseNotes = RequiredString(root, "releaseNotes");
        var publishedAt = DateTimeOffset.Parse(RequiredString(root, "publishedAt"), CultureInfo.InvariantCulture);
        var assets = root.GetProperty("assets");
        if (assets.ValueKind != JsonValueKind.Array || assets.GetArrayLength() == 0)
        {
            throw new InvalidOperationException("offline fixture manifest has no assets");
        }

        foreach (var asset in assets.EnumerateArray())
        {
            _ = RequiredString(asset, "platform");
            _ = RequiredString(asset, "runtimeIdentifier");
            _ = RequiredString(asset, "assetName");
            var url = RequiredString(asset, "assetUrl");
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            {
                throw new InvalidOperationException("offline fixture asset URL is invalid");
            }

            var hash = RequiredString(asset, "sha256");
            if (hash.Length != 64 || !asset.TryGetProperty("sizeBytes", out var size) || size.GetInt64() <= 0)
            {
                throw new InvalidOperationException("offline fixture asset integrity fields are invalid");
            }
        }

        var selected = assets.EnumerateArray().Single(asset => asset.GetProperty("runtimeIdentifier").GetString() == platformResolver.CurrentRuntimeIdentifier);
        var package = new AutoUpdatePackageDescriptor(
            version,
            selected.GetProperty("platform").GetString()!,
            selected.GetProperty("runtimeIdentifier").GetString()!,
            selected.GetProperty("assetName").GetString()!,
            new Uri(selected.GetProperty("assetUrl").GetString()!),
            selected.GetProperty("sha256").GetString()!,
            selected.GetProperty("sizeBytes").GetInt64());
        return new AutoUpdateCheckResult(version, package, releaseNotes, publishedAt, IsPrerelease: true);
    }

    public async Task DownloadAsync(AutoUpdatePackageDescriptor package, string targetPath, long maxBytes, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var source = Path.Combine(sourceDirectory, package.FileName);
        if (!File.Exists(source))
        {
            throw new InvalidOperationException("offline fixture package asset is missing");
        }

        var sourceLength = new FileInfo(source).Length;
        if (sourceLength > maxBytes)
        {
            throw new InvalidOperationException("offline fixture package exceeds maximum size");
        }

        await using var input = File.OpenRead(source);
        await using var output = File.Create(targetPath);
        await input.CopyToAsync(output, ct);
    }

    private static string RequiredString(JsonElement element, string propertyName)
    {
        if (!element.TryGetProperty(propertyName, out var property) || property.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(property.GetString()))
        {
            throw new InvalidOperationException($"offline fixture manifest misses mandatory field {propertyName}");
        }

        return property.GetString()!;
    }
}
