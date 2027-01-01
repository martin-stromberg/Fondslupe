using Fondslupe.Web.Adapters;
using Fondslupe.Web.Holdings;
using Fondslupe.Web.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

var registrationProbe = args.Length == 3 && string.Equals(args[1], "register", StringComparison.Ordinal);
var blockingRetrievalProbe = args.Length == 3 && string.Equals(args[1], "run-blocking-retrieval", StringComparison.Ordinal);
var positionCount = 0;
if (!registrationProbe && !blockingRetrievalProbe)
{
    if (args.Length != 2 || !int.TryParse(args[1], out positionCount) || positionCount <= 0)
    {
        Console.Error.WriteLine("Usage: Fondslupe.SnapshotCrashProbe <data-directory> <position-count>");
        Console.Error.WriteLine("       Fondslupe.SnapshotCrashProbe <data-directory> register <isin>");
        Console.Error.WriteLine("       Fondslupe.SnapshotCrashProbe <data-directory> run-blocking-retrieval <isin>");
        return 2;
    }
}

try
{
    var configuration = new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { ["Fondslupe:DataDirectory"] = args[0] })
        .Build();
    var initializer = new DatabaseInitializer(configuration, new ProbeEnvironment(), NullLogger<DatabaseInitializer>.Instance);
    initializer.Initialize();
    var service = new HoldingsSnapshotService(initializer, new SnapshotValidationOptions(), TimeProvider.System);
    if (registrationProbe)
    {
        service.EnsureFund(args[2]);
        Console.WriteLine("REGISTERED");
        Console.Out.Flush();
        // Stay alive after the committed registration so the parent test can kill the process
        // at exactly this post-commit boundary. SQLite durability must not depend on orderly disposal.
        Thread.Sleep(Timeout.Infinite);
        return 0;
    }

    if (blockingRetrievalProbe)
    {
        var jobs = new FundInitialRetrievalJobStore(initializer, service, TimeProvider.System);
        jobs.EnsureJob(args[2]);
        var claimed = jobs.ClaimNextQueued() ?? throw new InvalidOperationException("The probe could not claim its durable initial-retrieval job.");
        if (claimed.State != InitialRetrievalJobState.Running)
        {
            throw new InvalidOperationException("The probe job did not reach the durable running state.");
        }

        var gateway = new BlockingProbeEgressGateway();
        var adapter = new HsbcHoldingsAdapter(TimeProvider.System);
        var resolver = new IssuerAdapterResolver(new IIssuerHoldingsAdapter[] { adapter });
        var retrieval = new IssuerAdapterRetrievalService(snapshots: service, resolver, gateway, NullLogger<IssuerAdapterRetrievalService>.Instance);
        _ = retrieval.RetrieveOnceAsync(args[2]);
        // The gateway never completes. Killing this process therefore leaves a truthful
        // durable running job behind, exactly like a crash in the middle of issuer retrieval.
        Thread.Sleep(Timeout.Infinite);
        return 0;
    }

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

internal sealed class BlockingProbeEgressGateway : IIssuerEgressGateway
{
    public Task<IssuerEgressResponse> GetAsync(Uri url, CancellationToken cancellationToken = default)
    {
        // Deliberately never completing and never performing network access: the parent test
        // kills the process while the adapter awaits this gateway boundary.
        Console.WriteLine("RETRIEVAL_RUNNING");
        Console.Out.Flush();
        return new TaskCompletionSource<IssuerEgressResponse>().Task;
    }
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
