using Fondslupe.Web.Infrastructure;

namespace Fondslupe.Tests.Infrastructure;

public sealed class ReleaseMetadataTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), "fondslupe-meta-tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public void TryRead_WithoutFile_ReturnsNulls()
    {
        Directory.CreateDirectory(_tempRoot);

        var (version, commit) = ReleaseMetadata.TryRead(_tempRoot);

        Assert.Null(version);
        Assert.Null(commit);
    }

    [Fact]
    public void TryRead_WithValidFile_ReturnsVersionAndCommit()
    {
        Directory.CreateDirectory(_tempRoot);
        File.WriteAllText(Path.Combine(_tempRoot, "release-metadata.json"),
            """{"schemaVersion":"1","productName":"Fondslupe","version":"1.2.3","commitSha":"abc123","buildUtc":"2026-01-01T00:00:00Z","runtimeIdentifier":"win-x64","packageFormat":"zip","updateChannel":"prerelease"}""");

        var (version, commit) = ReleaseMetadata.TryRead(_tempRoot);

        Assert.Equal("1.2.3", version);
        Assert.Equal("abc123", commit);
    }

    [Fact]
    public void TryRead_WithCorruptFile_ReturnsNullsInsteadOfThrowing()
    {
        Directory.CreateDirectory(_tempRoot);
        File.WriteAllText(Path.Combine(_tempRoot, "release-metadata.json"), "{ not json");

        var (version, commit) = ReleaseMetadata.TryRead(_tempRoot);

        Assert.Null(version);
        Assert.Null(commit);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
        {
            Directory.Delete(_tempRoot, recursive: true);
        }
    }
}
