using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using msTools.Updater;

namespace Fondslupe.Tests.Updating;

public sealed class LocalReleaseSourceContractTests : TempDirectoryTest
{
    [Fact]
    public async Task ValidFixture_SelectsRuntimeMatchingAssetAndDownloadPassesHashSizeAndZipValidation()
    {
        var directory = CreateFixtureDirectory("valid");
        WriteValidManifestAndAssets(directory);
        var resolver = new AutoUpdatePlatformResolver();
        var source = new ContractFixtureReleaseSource(directory, resolver);

        var check = await source.CheckAsync(CancellationToken.None);

        Assert.NotNull(check.Package);
        Assert.Equal(resolver.CurrentRuntimeIdentifier, check.Package.RuntimeIdentifier);
        Assert.Equal("9.9.9", check.AvailableVersion);
        var downloadPath = Path.Combine(directory, "downloaded.zip");
        await source.DownloadAsync(check.Package, downloadPath, check.Package.SizeBytes + 1024, CancellationToken.None);
        await new AutoUpdatePackageValidator().ValidateDownloadedPackageAsync(check.Package, downloadPath, check.Package.SizeBytes + 1024, CancellationToken.None);
    }

    [Fact]
    public async Task MutatedHash_IsRejectedByIntegrityValidation()
    {
        var directory = CreateFixtureDirectory("hash");
        WriteValidManifestAndAssets(directory, mutateHash: true);
        var source = new ContractFixtureReleaseSource(directory, new AutoUpdatePlatformResolver());
        var check = await source.CheckAsync(CancellationToken.None);

        Assert.NotNull(check.Package);
        await Assert.ThrowsAnyAsync<Exception>(() => new AutoUpdatePackageValidator().ValidateDownloadedPackageAsync(
            check.Package,
            Path.Combine(directory, check.Package.FileName),
            check.Package.SizeBytes + 1024,
            CancellationToken.None));
    }

    [Fact]
    public async Task MutatedSize_IsRejectedByIntegrityValidation()
    {
        var directory = CreateFixtureDirectory("size");
        WriteValidManifestAndAssets(directory, mutateSize: true);
        var source = new ContractFixtureReleaseSource(directory, new AutoUpdatePlatformResolver());
        var check = await source.CheckAsync(CancellationToken.None);

        Assert.NotNull(check.Package);
        await Assert.ThrowsAnyAsync<Exception>(() => new AutoUpdatePackageValidator().ValidateDownloadedPackageAsync(
            check.Package,
            Path.Combine(directory, check.Package.FileName),
            check.Package.SizeBytes + 1024,
            CancellationToken.None));
    }

    [Fact]
    public async Task MissingMandatoryAssetFields_AreRejectedByFakeReleaseSource()
    {
        var directory = CreateFixtureDirectory("missing-fields");
        WriteValidManifestAndAssets(directory);
        var manifestPath = Path.Combine(directory, "update.json");
        var manifest = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(await File.ReadAllTextAsync(manifestPath))!;
        var assets = manifest["assets"].Deserialize<List<Dictionary<string, JsonElement>>>()!;
        assets[0].Remove("sha256");
        assets[1].Remove("sha256");
        manifest["assets"] = JsonSerializer.SerializeToElement(assets);
        await File.WriteAllTextAsync(manifestPath, JsonSerializer.Serialize(manifest));

        var source = new ContractFixtureReleaseSource(directory, new AutoUpdatePlatformResolver());

        await Assert.ThrowsAnyAsync<Exception>(() => source.CheckAsync(CancellationToken.None));
    }

    [Fact]
    public async Task CorruptManifest_IsRejectedByFakeReleaseSource()
    {
        var directory = CreateFixtureDirectory("corrupt");
        await File.WriteAllTextAsync(Path.Combine(directory, "update.json"), "{ not json");
        var source = new ContractFixtureReleaseSource(directory, new AutoUpdatePlatformResolver());

        await Assert.ThrowsAnyAsync<Exception>(() => source.CheckAsync(CancellationToken.None));
    }

    [Fact]
    public async Task CorruptZipDownload_IsRejectedByIntegrityValidation()
    {
        var directory = CreateFixtureDirectory("corrupt-zip");
        WriteValidManifestAndAssets(directory);
        var source = new ContractFixtureReleaseSource(directory, new AutoUpdatePlatformResolver());
        var check = await source.CheckAsync(CancellationToken.None);
        Assert.NotNull(check.Package);
        var corrupt = Path.Combine(directory, "corrupt.zip");
        await File.WriteAllTextAsync(corrupt, "not a zip archive");

        await Assert.ThrowsAnyAsync<Exception>(() => new AutoUpdatePackageValidator().ValidateDownloadedPackageAsync(
            check.Package,
            corrupt,
            check.Package.SizeBytes + 1024,
            CancellationToken.None));
    }

    [Fact]
    public async Task DownloadAbort_IsInjectedAndDoesNotCreateAPartialTrustedPackage()
    {
        var directory = CreateFixtureDirectory("download-abort");
        WriteValidManifestAndAssets(directory);
        var source = new ContractFixtureReleaseSource(directory, new AutoUpdatePlatformResolver());
        var check = await source.CheckAsync(CancellationToken.None);
        Assert.NotNull(check.Package);
        var target = Path.Combine(directory, "aborted.zip");
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => source.DownloadAsync(
            check.Package,
            target,
            check.Package.SizeBytes + 1024,
            cancellation.Token));
        Assert.False(File.Exists(target));
    }

    private string CreateFixtureDirectory(string name)
    {
        var directory = Path.Combine(TempRoot, name);
        Directory.CreateDirectory(directory);
        return directory;
    }

    private static void WriteValidManifestAndAssets(string directory, bool mutateHash = false, bool mutateSize = false)
    {
        var win = WriteZipAsset(directory, "Fondslupe-v9.9.9-win-x64.zip");
        var linux = WriteZipAsset(directory, "Fondslupe-v9.9.9-linux-x64.zip");
        var urlBase = "https" + "://" + "github.com/martin-stromberg/Fondslupe/releases/download/v9.9.9/";
        string Hash(string path) => mutateHash ? new string('0', 64) : Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
        long Size(string path) => new FileInfo(path).Length + (mutateSize ? 1 : 0);
        var manifest = new
        {
            version = "9.9.9",
            releaseNotes = "fixture release",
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
        using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            var entry = archive.CreateEntry("release-metadata.json");
            using var writer = new StreamWriter(entry.Open());
            writer.Write("{\"schemaVersion\":\"1\"}");
        }

        return path;
    }

    /// <summary>Offline fake release source using exactly the productive update.json contract.</summary>
    private sealed class ContractFixtureReleaseSource(string sourceDirectory, AutoUpdatePlatformResolver platformResolver) : IAutoUpdateSource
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
                throw new InvalidOperationException("fixture manifest has no assets");
            }

            foreach (var asset in assets.EnumerateArray())
            {
                _ = RequiredString(asset, "platform");
                _ = RequiredString(asset, "runtimeIdentifier");
                _ = RequiredString(asset, "assetName");
                var url = RequiredString(asset, "assetUrl");
                if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
                {
                    throw new InvalidOperationException("fixture asset URL is invalid");
                }

                var hash = RequiredString(asset, "sha256");
                if (hash.Length != 64 || !asset.TryGetProperty("sizeBytes", out var size) || size.GetInt64() <= 0)
                {
                    throw new InvalidOperationException("fixture asset integrity fields are invalid");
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
                throw new InvalidOperationException("fixture package asset is missing");
            }

            if (new FileInfo(source).Length > maxBytes)
            {
                var error = new InvalidOperationException("fixture package exceeds maximum size");
                throw error;
            }

            await using var input = File.OpenRead(source);
            await using var output = File.Create(targetPath);
            await input.CopyToAsync(output, ct);
        }

        private static string RequiredString(JsonElement element, string propertyName)
        {
            if (!element.TryGetProperty(propertyName, out var property) || property.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(property.GetString()))
            {
                throw new InvalidOperationException($"fixture manifest misses mandatory field {propertyName}");
            }

            return property.GetString()!;
        }
    }
}
