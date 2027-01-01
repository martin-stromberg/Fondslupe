using Fondslupe.Tests.Updating;
using Fondslupe.Web.Security;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using msTools.Updater;

namespace Fondslupe.Tests.Security;

internal sealed class UpdateApiTestHost : IDisposable
{
    private readonly string _tempRoot;

    private UpdateApiTestHost(WebApplicationFactory<Program> factory, FakeUpdater updater, string tempRoot, RecordingLoggerProvider logs)
    {
        _tempRoot = tempRoot;
        Factory = factory;
        Updater = updater;
        Logs = logs;
        // Materialize the host before resolving scoped-independent singleton services.
        using var probe = factory.CreateClient();
        Clients = factory.Services.GetRequiredService<ClientSecurityStore>();
    }

    public WebApplicationFactory<Program> Factory { get; }
    public ClientSecurityStore Clients { get; }
    public FakeUpdater Updater { get; }
    public RecordingLoggerProvider Logs { get; }
    public string DataDirectory => Path.Combine(_tempRoot, "data");
    public string WorkspaceDirectory => Path.Combine(_tempRoot, "update-workspace");

    public static UpdateApiTestHost Create(
        Action<FakeUpdater>? configureUpdater = null,
        bool useFixtureReleaseSource = false,
        IReadOnlyDictionary<string, string?>? additionalConfiguration = null,
        Action<IServiceCollection>? configureAdditionalServices = null)
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "fondslupe-update-api-tests", Guid.NewGuid().ToString("N"));
        var updater = new FakeUpdater();
        var logs = new RecordingLoggerProvider();
        configureUpdater?.Invoke(updater);
        // Isolation is configuration-local. Deliberately no process-global environment mutation:
        // xUnit runs unrelated test collections concurrently, and global variables would make hosts race.
        var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) =>
            {
                var configuration = new Dictionary<string, string?>
                {
                    ["Fondslupe:DataDirectory"] = Path.Combine(tempRoot, "data"),
                    ["Fondslupe:BackupDirectory"] = Path.Combine(tempRoot, "backups"),
                    ["Fondslupe:Update:WorkspaceDirectory"] = Path.Combine(tempRoot, "update-workspace"),
                    // API hosts are network-independent by default. Lazy-retrieval tests opt in
                    // explicitly and replace the egress gateway with a fixture double.
                    ["Fondslupe:InitialRetrieval:Enabled"] = "false",
                    // Maximally verbose logging on purpose: secret-hygiene probes must prove that no
                    // attacker-controlled string reaches any server log even when the SDK logs everything.
                    ["Logging:LogLevel:Default"] = "Trace",
                    ["Logging:LogLevel:Microsoft.AspNetCore"] = "Trace",
                };
                if (additionalConfiguration is not null)
                {
                    foreach (var entry in additionalConfiguration)
                    {
                        configuration[entry.Key] = entry.Value;
                    }
                }

                config.AddInMemoryCollection(configuration);
            });
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<Microsoft.Extensions.Logging.ILoggerProvider>(logs);
                configureAdditionalServices?.Invoke(services);
                services.RemoveAll<IAutoUpdateOrchestrator>();
                if (useFixtureReleaseSource)
                {
                    // Exercise the real msTools release-check/download validation path against the offline
                    // update.json fixture. Only the final process-boundary installer is inert: it writes a real
                    // boundary marker at the script path and records Start without replacing or terminating the test application.
                    var fixture = OfflineReleaseFixture.Create(Path.Combine(tempRoot, "fixture-release"));
                    var workspace = Path.Combine(tempRoot, "update-workspace");
                    var options = new AutoUpdateOptions
                    {
                        DownloadPath = workspace,
                        Source = new OfflineFixtureReleaseSource(fixture, new AutoUpdatePlatformResolver()),
                        AllowPrereleaseUpdates = true,
                        HealthTimeoutSeconds = 600,
                    };
                    var packageStore = new FileSystemAutoUpdatePackageStore(new FixtureEnvironment(Path.Combine(tempRoot, "application")), options, TimeProvider.System);
                    var statusService = new AutoUpdateStatusService(new FileSystemAutoUpdateStateStore(packageStore), new FixtureInstalledVersionProvider());
                    var orchestrator = new AutoUpdateOrchestrator(
                        options,
                        new AutoUpdateEvents(),
                        statusService,
                        packageStore,
                        new AutoUpdatePackageValidator(),
                        new FixtureInstalledVersionProvider(),
                        new ScriptRecordingInstaller(),
                        new InertHostTerminator(),
                        TimeProvider.System);
                    services.RemoveAll<IAutoUpdatePackageStore>();
                    services.RemoveAll<AutoUpdateStatusService>();
                    services.AddSingleton<IAutoUpdatePackageStore>(packageStore);
                    services.AddSingleton(statusService);
                    services.AddSingleton<IAutoUpdateOrchestrator>(orchestrator);
                }
                else
                {
                    services.AddSingleton<IAutoUpdateOrchestrator>(updater);
                }
            });
        });
        return new UpdateApiTestHost(factory, updater, tempRoot, logs);
    }

    public void Dispose()
    {
        Factory.Dispose();
        try
        {
            if (Directory.Exists(_tempRoot))
            {
                Directory.Delete(_tempRoot, recursive: true);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}

internal sealed class FakeUpdater : IAutoUpdateOrchestrator
{
    public int CheckCalls { get; private set; }
    public int DownloadCalls { get; private set; }
    public int InstallCalls { get; private set; }
    public Func<CancellationToken, Task<AutoUpdateResult>>? InstallHandler { get; set; }
    public Func<AutoUpdateResult>? CheckResultFactory { get; set; }

    public Task<AutoUpdateResult> RunUpdateAsync(CancellationToken ct)
        => Task.FromResult(new AutoUpdateResult(AutoUpdateOutcome.Success, AutoUpdateState.Success, AutoUpdateResultCode.Success, "run", null));

    public Task<AutoUpdateResult> CheckForUpdateAsync(CancellationToken ct)
    {
        CheckCalls++;
        return Task.FromResult(CheckResultFactory?.Invoke() ?? new AutoUpdateResult(AutoUpdateOutcome.Success, AutoUpdateState.UpdateAvailable, AutoUpdateResultCode.UpdateAvailable, "update", null));
    }

    public Task<AutoUpdateResult> DownloadAsync(CancellationToken ct)
    {
        DownloadCalls++;
        return Task.FromResult(new AutoUpdateResult(AutoUpdateOutcome.Success, AutoUpdateState.ReadyToInstall, AutoUpdateResultCode.ReadyToInstall, "ready", null));
    }

    public Task<AutoUpdateResult> InstallAsync(bool confirmDowntime, bool force, CancellationToken ct)
    {
        InstallCalls++;
        Assert.True(confirmDowntime);
        Assert.False(force);
        return InstallHandler?.Invoke(ct) ?? Task.FromResult(new AutoUpdateResult(AutoUpdateOutcome.Success, AutoUpdateState.Installing, AutoUpdateResultCode.InstallationStarted, "installing", null));
    }

    public Task<AutoUpdateStatusSnapshot> GetStatusAsync(CancellationToken ct)
        => Task.FromResult(AutoUpdateStatusSnapshot.Idle("1.0.0"));

    public void Dispose()
    {
    }
}

internal sealed class ScriptRecordingInstaller : IAutoUpdateInstaller
{
    public async Task<string> PrepareAsync(AutoUpdatePackageDescriptor package, string zipPath, CancellationToken ct = default)
    {
        var scriptPath = zipPath + ".install-script";
        await File.WriteAllTextAsync(scriptPath, "offline fixture installer boundary reached", ct);
        return scriptPath;
    }

    public void Start(string scriptPath)
    {
        // Deliberately inert: the security E2E proves the continuously locked chain up to the process boundary
        // without replacing or terminating the test host.
    }
}

internal sealed class InertHostTerminator : IAutoUpdateHostTerminator
{
    public void StopApplication()
    {
    }
}

internal sealed class FixtureInstalledVersionProvider : IInstalledVersionProvider
{
    public Task<InstalledReleaseInfo> GetAsync(CancellationToken ct = default)
        => Task.FromResult(new InstalledReleaseInfo("1.0.0", null, null, null, null));
}

internal sealed class FixtureEnvironment(string applicationDirectory) : IAutoUpdateEnvironment
{
    public string ApplicationDirectory { get; } = applicationDirectory;
}

/// <summary>Captures every formatted server log message so secret-hygiene probes can prove absence of attacker-controlled content. The alias makes provider-specific filter rules (<c>Logging:Recording:LogLevel:*</c>) bind to this provider exactly the way <c>Logging:Console:LogLevel:*</c> binds to the aliased production console provider, so hostile provider-scoped configuration is exercised against the real .NET rule-selection path.</summary>
[Microsoft.Extensions.Logging.ProviderAlias("Recording")]
internal sealed class RecordingLoggerProvider : Microsoft.Extensions.Logging.ILoggerProvider, Microsoft.Extensions.Logging.ISupportExternalScope
{
    private readonly object _gate = new();
    private readonly List<string> _messages = [];
    private Microsoft.Extensions.Logging.IExternalScopeProvider _scopeProvider = new Microsoft.Extensions.Logging.LoggerExternalScopeProvider();

    public IReadOnlyList<string> Snapshot()
    {
        lock (_gate)
        {
            return _messages.ToArray();
        }
    }

    public Microsoft.Extensions.Logging.ILogger CreateLogger(string categoryName) => new Logger(categoryName, this);

    public void SetScopeProvider(Microsoft.Extensions.Logging.IExternalScopeProvider scopeProvider)
    {
        _scopeProvider = scopeProvider;
    }

    public void Dispose()
    {
    }

    private IDisposable Push<TState>(TState state)
        where TState : notnull => _scopeProvider.Push(state);

    private void Add(string message)
    {
        lock (_gate)
        {
            _messages.Add(message);
        }
    }

    private string RenderCurrentScopes()
    {
        var scopes = new List<string>();
        _scopeProvider.ForEachScope(static (scope, rendered) => rendered.Add(DescribeScope(scope)), scopes);
        return scopes.Count == 0 ? string.Empty : "|scopes:" + string.Join("=>", scopes);
    }

    private static string DescribeScope(object? scope)
    {
        if (scope is null)
        {
            return string.Empty;
        }

        var rendered = scope.ToString() ?? string.Empty;
        if (scope is IEnumerable<KeyValuePair<string, object?>> items)
        {
            rendered += "{" + string.Join(",", items.Select(item => item.Key + "=" + item.Value)) + "}";
        }

        return rendered;
    }

    private sealed class Logger(string category, RecordingLoggerProvider sink) : Microsoft.Extensions.Logging.ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => sink.Push(state);

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;

        public void Log<TState>(
            Microsoft.Extensions.Logging.LogLevel logLevel,
            Microsoft.Extensions.Logging.EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            sink.Add(category + "|" + logLevel + "|" + formatter(state, exception) + (exception is null ? string.Empty : "|" + exception) + sink.RenderCurrentScopes());
        }
    }
}
