using Fondslupe.Web.Components;
using Fondslupe.Web.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();
builder.Services.AddSingleton<DatabaseInitializer>();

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

app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();

/// <summary>Entry point class, exposed for WebApplicationFactory-based host tests.</summary>
public partial class Program;
