using System.Text.Json;
using msTools.Updater;

namespace Fondslupe.Tests.Updating;

public sealed class LocalReleaseSourceContractTests : TempDirectoryTest
{
    [Fact]
    public async Task ValidFixture_SelectsRuntimeMatchingAssetAndDownloadPassesHashSizeAndZipValidation()
    {
        var directory = CreateFixtureDirectory("valid");
        OfflineReleaseFixture.WriteValidManifestAndAssets(directory);
        var resolver = new AutoUpdatePlatformResolver();
        var source = new OfflineFixtureReleaseSource(directory, resolver);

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
        OfflineReleaseFixture.WriteValidManifestAndAssets(directory, mutateHash: true);
        var source = new OfflineFixtureReleaseSource(directory, new AutoUpdatePlatformResolver());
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
        OfflineReleaseFixture.WriteValidManifestAndAssets(directory, mutateSize: true);
        var source = new OfflineFixtureReleaseSource(directory, new AutoUpdatePlatformResolver());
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
        OfflineReleaseFixture.WriteValidManifestAndAssets(directory);
        var manifestPath = Path.Combine(directory, "update.json");
        var manifest = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(await File.ReadAllTextAsync(manifestPath))!;
        var assets = manifest["assets"].Deserialize<List<Dictionary<string, JsonElement>>>()!;
        assets[0].Remove("sha256");
        assets[1].Remove("sha256");
        manifest["assets"] = JsonSerializer.SerializeToElement(assets);
        await File.WriteAllTextAsync(manifestPath, JsonSerializer.Serialize(manifest));

        var source = new OfflineFixtureReleaseSource(directory, new AutoUpdatePlatformResolver());

        await Assert.ThrowsAnyAsync<Exception>(() => source.CheckAsync(CancellationToken.None));
    }

    [Fact]
    public async Task CorruptManifest_IsRejectedByFakeReleaseSource()
    {
        var directory = CreateFixtureDirectory("corrupt");
        await File.WriteAllTextAsync(Path.Combine(directory, "update.json"), "{ not json");
        var source = new OfflineFixtureReleaseSource(directory, new AutoUpdatePlatformResolver());

        await Assert.ThrowsAnyAsync<Exception>(() => source.CheckAsync(CancellationToken.None));
    }

    [Fact]
    public async Task CorruptZipDownload_IsRejectedByIntegrityValidation()
    {
        var directory = CreateFixtureDirectory("corrupt-zip");
        OfflineReleaseFixture.WriteValidManifestAndAssets(directory);
        var source = new OfflineFixtureReleaseSource(directory, new AutoUpdatePlatformResolver());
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
        OfflineReleaseFixture.WriteValidManifestAndAssets(directory);
        var source = new OfflineFixtureReleaseSource(directory, new AutoUpdatePlatformResolver());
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
}
