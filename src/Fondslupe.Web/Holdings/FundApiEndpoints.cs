using Fondslupe.Web.Security;
using Microsoft.Data.Sqlite;

namespace Fondslupe.Web.Holdings;

/// <summary>Maps the protected machine-facing ISIN fund contract.</summary>
public static class FundApiEndpoints
{
    /// <summary>Adds the holdings and status endpoints to the application route builder.</summary>
    /// <param name="app">The endpoint route builder.</param>
    public static void MapFondslupeFundApi(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/funds");
        group.MapGet("/{isin}/holdings", GetHoldings);
        group.MapGet("/{isin}/status", GetStatus);
    }

    private static IResult GetHoldings(
        HttpContext context,
        ClientSecurityStore clients,
        FundContractService funds,
        string isin)
    {
        if (ClientAccessEvaluator.Evaluate(context, clients, ClientScopes.DataRead, "/api/funds/{isin}/holdings", "http") is { } denied)
        {
            return denied;
        }

        if (!IsinValidator.TryNormalize(isin, out var normalizedIsin))
        {
            return InvalidIsinResult();
        }

        context.Response.Headers.CacheControl = "no-store";
        try
        {
            return Results.Ok(funds.GetHoldings(normalizedIsin));
        }
        catch (Exception exception) when (IsPersistenceFailure(exception))
        {
            return StoreUnavailableResult();
        }
    }

    private static IResult GetStatus(
        HttpContext context,
        ClientSecurityStore clients,
        FundContractService funds,
        string isin)
    {
        if (ClientAccessEvaluator.Evaluate(context, clients, ClientScopes.DataRead, "/api/funds/{isin}/status", "http") is { } denied)
        {
            return denied;
        }

        if (!IsinValidator.TryNormalize(isin, out var normalizedIsin))
        {
            return InvalidIsinResult();
        }

        context.Response.Headers.CacheControl = "no-store";
        try
        {
            return Results.Ok(funds.GetStatus(normalizedIsin));
        }
        catch (Exception exception) when (IsPersistenceFailure(exception))
        {
            return StoreUnavailableResult();
        }
    }

    private static bool IsPersistenceFailure(Exception exception)
    {
        return exception is SqliteException or IOException or UnauthorizedAccessException or InvalidOperationException;
    }

    private static IResult InvalidIsinResult()
    {
        return Results.Json(
            new
            {
                error = "INVALID_ISIN",
                message = "The ISIN must contain twelve characters in ISIN shape and a valid check digit.",
            },
            statusCode: StatusCodes.Status400BadRequest);
    }

    private static IResult StoreUnavailableResult()
    {
        return Results.Json(
            new
            {
                error = "FUND_STORE_UNAVAILABLE",
                message = "The persistent fund store could not complete the registration or read operation. The response is not a pending fund state.",
            },
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
}
