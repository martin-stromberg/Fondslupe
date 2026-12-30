using System.Text.Json;
using System.Text.Json.Serialization;
using Fondslupe.Web.Components;
using Fondslupe.Web.Infrastructure;
using Fondslupe.Web.Security;
using Fondslupe.Web.Updating;
using msTools.Updater;

if (ClientCommandLineRunner.IsClientCommand(args))
{
    return await ClientCommandLineRunner.RunAsync(args, Console.Out, Console.Error);
}

var builder = WebApplication.CreateBuilder(args);

var dataDirectory = FondslupePaths.ResolveDataDirectory(builder.Configuration, builder.Environment.ContentRootPath);
var updateSettings = UpdateConfiguration.Load(builder.Configuration, dataDirectory);
UpdateConfiguration.ValidateSelfUpdatePaths(updateSettings, builder.Configuration, dataDirectory, builder.Environment.ContentRootPath);
UpdateWorkspace.EnsureWritable(updateSettings.WorkspaceDirectory);

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();
builder.Services.AddSingleton<DatabaseInitializer>();
builder.Services.AddSingleton<ClientSecurityStore>();
builder.Services.AddSingleton<DatabaseBackupService>();
builder.Services.AddSingleton<UpdateHistoryStore>();
builder.Services.AddSingleton<UpdateInstallationReconciler>();
builder.Services.AddSingleton(updateSettings);
builder.Services.AddSingleton<SelfUpdateCoordinator>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHostedService<SelfUpdateHostedService>();

builder.UseAutoUpdate(cfg =>
{
    cfg.DisableHostedServices()
        .UseGithubSource(UpdateConfiguration.ExpectedRepositoryOwner, UpdateConfiguration.ExpectedRepositoryName)
        .WithDownloadPath(updateSettings.WorkspaceDirectory)
        .WithUpdateUnitName("fondslupe-update");

    if (updateSettings.AllowPrereleaseUpdates)
    {
        cfg.EnablePrereleaseUpdates();
    }
});
// Replace only the installation-script seam of msTools. Release discovery, download validation,
// package-store locking and status reconciliation remain library responsibilities. Fondslupe requires
// a full application-directory backup plus health-checked rollback, which msTools 0.11.0-rc.8 does not generate.
builder.Services.AddSingleton<IAutoUpdateScriptGenerator, RollbackAwareUpdateScriptGenerator>();
builder.Services.AddSingleton<IUpdateOrchestration, UpdateOrchestrationService>();
var mcpSerializerOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web)
{
    TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver(),
};
mcpSerializerOptions.Converters.Add(new JsonStringEnumConverter());
builder.Services.AddMcpServer()
    .WithHttpTransport()
    .WithTools<FondslupeUpdateMcpTools>(mcpSerializerOptions);

var bindAddresses = NetworkBinding.ResolveBindAddresses(builder.Configuration);
if (!NetworkBinding.IsRunningUnderIIS())
{
    builder.WebHost.UseUrls(bindAddresses.ToArray());
}

var app = builder.Build();

if (!NetworkBinding.IsLoopbackOnly(bindAddresses))
{
    var warning = NetworkBinding.BuildNonLoopbackWarning(bindAddresses);
    app.Logger.LogWarning("{NonLoopbackWarning}", warning);
    Console.WriteLine(warning);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);

// Operational database: created/migrated before the first request is served.
// A failure here is fatal on purpose - the service must not appear healthy without its store.
app.Services.GetRequiredService<DatabaseInitializer>().Initialize();
app.Services.GetRequiredService<UpdateHistoryStore>().SaveSettingsSnapshot(updateSettings, DateTimeOffset.UtcNow);
// Import the outcome of a detached installation before hosted self-update impulses or requests can be accepted.
// The marker lives outside the SQLite file and therefore survives a rollback-induced database restore.
app.Services.GetRequiredService<UpdateInstallationReconciler>().ReconcilePendingAsync().GetAwaiter().GetResult();

app.MapGet("/health", (DatabaseInitializer database, IWebHostEnvironment environment) =>
{
    var (version, commitSha) = ReleaseMetadata.TryRead(environment.ContentRootPath);
    var migrations = database.GetAppliedMigrationCount();
    var databaseOk = migrations >= 0;
    var payload = new
    {
        status = databaseOk ? "ok" : "degraded",
        version = version ?? "0.0.0-dev",
        commitSha = commitSha ?? "unknown",
        database = databaseOk ? "ok" : "unavailable",
        utcNow = DateTimeOffset.UtcNow.ToString("O"),
    };
    return databaseOk ? Results.Ok(payload) : Results.Json(payload, statusCode: StatusCodes.Status503ServiceUnavailable);
});

// The MCP transport deliberately has no credential model of its own. This terminal pre-dispatch
// guard applies exactly the same client token, scope, IP, revocation and audit semantics as HTTP.
app.Use(async (context, next) =>
{
    // Endpoint routing is case-insensitive; the fail-closed guard must use the same matching semantics
    // or an uppercase /MCP spelling would bypass authentication while still reaching MapMcp below.
    if (context.Request.Path.StartsWithSegments("/mcp", StringComparison.OrdinalIgnoreCase))
    {
        var clients = context.RequestServices.GetRequiredService<ClientSecurityStore>();
        var inspection = await McpJsonRpcGuard.InspectAsync(context, context.RequestAborted);
        if (ClientAccessEvaluator.Evaluate(context, clients, ClientScopes.UpdateControl, inspection.LogicalEndpoint, "mcp") is { } denied)
        {
            await denied.ExecuteAsync(context);
            return;
        }

        if (inspection.Rejected)
        {
            // The MCP SDK echoes unknown method/tool names into JSON-RPC errors and server logs and can
            // log unparsable raw messages. Anything outside the strict allowlist is answered here with a
            // constant canonical error that never contains a single attacker-controlled byte.
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync(McpJsonRpcGuard.CanonicalRejectionBody, context.RequestAborted);
            return;
        }
    }

    await next();
});

app.MapFondslupeUpdateApi();
app.MapMcp("/mcp");

app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

await app.RunAsync();
return 0;

/// <summary>Entry point class, exposed for WebApplicationFactory-based host tests.</summary>
public partial class Program;
