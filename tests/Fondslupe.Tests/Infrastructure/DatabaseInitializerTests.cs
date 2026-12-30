using Fondslupe.Web.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fondslupe.Tests.Infrastructure;

public sealed class DatabaseInitializerTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), "fondslupe-db-tests", Guid.NewGuid().ToString("N"));

    private static DatabaseInitializer CreateInitializer(string dataDirectory)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Fondslupe:DataDirectory"] = dataDirectory })
            .Build();
        return new DatabaseInitializer(configuration, new FakeEnvironment(), NullLogger<DatabaseInitializer>.Instance);
    }

    [Fact]
    public void Initialize_FreshStart_CreatesDatabaseAndAppliesMigrations()
    {
        var directory = Path.Combine(_tempRoot, "fresh");
        var initializer = CreateInitializer(directory);

        initializer.Initialize();

        Assert.True(File.Exists(Path.Combine(directory, "fondslupe.db")));
        Assert.True(initializer.GetAppliedMigrationCount() >= 1);
    }

    [Fact]
    public void Initialize_RepeatedStart_DoesNotDuplicateMigrations()
    {
        var directory = Path.Combine(_tempRoot, "repeat");
        var initializer = CreateInitializer(directory);

        initializer.Initialize();
        var countAfterFirst = initializer.GetAppliedMigrationCount();
        initializer.Initialize();
        var countAfterSecond = initializer.GetAppliedMigrationCount();

        Assert.Equal(countAfterFirst, countAfterSecond);
    }

    [Fact]
    public void Initialize_UnwritableDirectory_FailsWithActionableMessage()
    {
        // A path below a file (not a directory) can never be created - deterministic on every OS.
        var blockingFile = Path.Combine(_tempRoot, "blocking-file");
        Directory.CreateDirectory(_tempRoot);
        File.WriteAllText(blockingFile, "occupied");
        var impossibleDirectory = Path.Combine(blockingFile, "subdir");
        var initializer = CreateInitializer(impossibleDirectory);

        var exception = Assert.Throws<InvalidOperationException>(() => initializer.Initialize());

        Assert.Contains("not writable", exception.Message);
        Assert.Contains("Fondslupe:DataDirectory", exception.Message);
    }

    [Fact]
    public void GetDataDirectory_UsesConfiguredValue()
    {
        var initializer = CreateInitializer(Path.Combine(_tempRoot, "configured"));

        Assert.Equal(Path.GetFullPath(Path.Combine(_tempRoot, "configured")), initializer.GetDataDirectory());
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempRoot))
            {
                Directory.Delete(_tempRoot, recursive: true);
            }
        }
        catch (IOException)
        {
            // SQLite file handles can be released lazily; cleanup failure must not fail the test run.
        }
    }

    private sealed class FakeEnvironment : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "Fondslupe.Tests";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = "";
        public string EnvironmentName { get; set; } = Environments.Production;
        public string ContentRootPath { get; set; } = Path.GetTempPath();
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
