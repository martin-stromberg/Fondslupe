using Fondslupe.Web.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fondslupe.Tests;

internal static class TestDatabase
{
    public static DatabaseInitializer CreateInitializer(string dataDirectory)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Fondslupe:DataDirectory"] = dataDirectory })
            .Build();
        return new DatabaseInitializer(configuration, new FakeEnvironment(), NullLogger<DatabaseInitializer>.Instance);
    }

    public static IConfiguration CreateConfiguration(string dataDirectory, IDictionary<string, string?>? additional = null)
    {
        var values = new Dictionary<string, string?> { ["Fondslupe:DataDirectory"] = dataDirectory };
        if (additional is not null)
        {
            foreach (var pair in additional)
            {
                values[pair.Key] = pair.Value;
            }
        }

        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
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

public abstract class TempDirectoryTest : IDisposable
{
    protected string TempRoot { get; } = Path.Combine(Path.GetTempPath(), "fondslupe-step2-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(TempRoot))
            {
                Directory.Delete(TempRoot, recursive: true);
            }
        }
        catch (IOException)
        {
            // SQLite/native handles may be released lazily; test evidence is already collected.
        }
        catch (UnauthorizedAccessException)
        {
            // Best-effort cleanup only.
        }
    }
}
