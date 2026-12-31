using Fondslupe.Web.Holdings;
using Fondslupe.Web.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

if (args.Length != 2 || !int.TryParse(args[1], out var positionCount) || positionCount <= 0)
{
    Console.Error.WriteLine("Usage: Fondslupe.SnapshotCrashProbe <data-directory> <position-count>");
    return 2;
}

try
{
    var configuration = new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { ["Fondslupe:DataDirectory"] = args[0] })
        .Build();
    var initializer = new DatabaseInitializer(configuration, new ProbeEnvironment(), NullLogger<DatabaseInitializer>.Instance);
    initializer.Initialize();
    var service = new HoldingsSnapshotService(initializer, new SnapshotValidationOptions(), TimeProvider.System);
    var now = DateTimeOffset.UtcNow;
    var positions = Enumerable.Range(0, positionCount)
        .Select(index => new HoldingPosition(null, null, null, 17.25m, null, null, null, null))
        .ToArray();
    var import = new SnapshotImport(
        "IE00CRASH001",
        "crash-probe-issuer",
        "Crash Probe Issuer",
        DateOnly.FromDateTime(now.UtcDateTime),
        now,
        "crash-source",
        "fixture://issuer/crash-probe.csv",
        SnapshotCoverage.Partial("crash-profile"),
        positions);

    Console.WriteLine("STARTING_IMPORT");
    Console.Out.Flush();
    var result = service.ImportSnapshot(import);
    Console.WriteLine("COMPLETED:" + result.Outcome);
    Console.Out.Flush();
    return result.Accepted ? 0 : 1;
}
catch (Exception ex)
{
    Console.Error.WriteLine(ex.GetType().Name + ": " + ex.Message);
    return 1;
}

internal sealed class ProbeEnvironment : IWebHostEnvironment
{
    public string ApplicationName { get; set; } = "Fondslupe.SnapshotCrashProbe";
    public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
    public string WebRootPath { get; set; } = string.Empty;
    public string EnvironmentName { get; set; } = Environments.Production;
    public string ContentRootPath { get; set; } = Path.GetTempPath();
    public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
}
