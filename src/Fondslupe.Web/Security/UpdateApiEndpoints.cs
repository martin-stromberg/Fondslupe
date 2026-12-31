using System.Text.Json;
using Fondslupe.Web.Updating;

namespace Fondslupe.Web.Security;

/// <summary>Maps the protected machine-facing update HTTP API. The endpoints contain no update logic of their own.</summary>
public static class UpdateApiEndpoints
{
    /// <summary>Adds all protected update endpoints to the application route builder.</summary>
    /// <param name="app">The endpoint route builder.</param>
    public static void MapFondslupeUpdateApi(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/update");

        group.MapGet("/status", async (HttpContext context, ClientSecurityStore clients, IUpdateOrchestration updates) =>
        {
            if (ClientAccessEvaluator.Evaluate(context, clients, ClientScopes.UpdateControl, "/api/update/status", "http") is { } denied)
            {
                return denied;
            }

            return Results.Ok(await updates.GetStatusAsync(context.RequestAborted));
        });

        group.MapPost("/check", async (HttpContext context, ClientSecurityStore clients, IUpdateOrchestration updates) =>
        {
            if (ClientAccessEvaluator.Evaluate(context, clients, ClientScopes.UpdateControl, "/api/update/check", "http") is { } denied)
            {
                return denied;
            }

            return Results.Ok(await updates.CheckAsync(UpdateTriggerKind.Manual, context.RequestAborted));
        });

        group.MapPost("/apply", async (HttpContext context, ClientSecurityStore clients, IUpdateOrchestration updates) =>
        {
            if (ClientAccessEvaluator.Evaluate(context, clients, ClientScopes.UpdateControl, "/api/update/apply", "http") is { } denied)
            {
                return denied;
            }

            UpdateApplyRequest? request;
            try
            {
                request = await JsonSerializer.DeserializeAsync<UpdateApplyRequest>(context.Request.Body, JsonOptions, context.RequestAborted);
            }
            catch (JsonException)
            {
                request = null;
            }

            if (request?.ConfirmDowntime != true)
            {
                return Results.Json(
                    new
                    {
                        error = "DOWNTIME_CONFIRMATION_REQUIRED",
                        message = "The request body must explicitly set confirmDowntime to true.",
                    },
                    statusCode: StatusCodes.Status400BadRequest);
            }

            return Results.Ok(await updates.RunManualAsync(context.RequestAborted));
        });

        group.MapGet("/history", async (HttpContext context, ClientSecurityStore clients, IUpdateOrchestration updates) =>
        {
            if (ClientAccessEvaluator.Evaluate(context, clients, ClientScopes.UpdateControl, "/api/update/history", "http") is { } denied)
            {
                return denied;
            }

            var limit = 100;
            if (context.Request.Query.TryGetValue("limit", out var rawLimit)
                && (!int.TryParse(rawLimit.ToString(), out limit) || limit < 1 || limit > 200))
            {
                return Results.Json(
                    new
                    {
                        error = "INVALID_HISTORY_LIMIT",
                        message = "limit must be an integer between 1 and 200.",
                    },
                    statusCode: StatusCodes.Status400BadRequest);
            }

            return Results.Ok(updates.GetHistory(limit));
        });
    }

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private sealed record UpdateApplyRequest(bool ConfirmDowntime);
}
