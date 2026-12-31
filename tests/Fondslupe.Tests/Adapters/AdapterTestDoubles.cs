using System.Text.Json;
using Fondslupe.Web.Adapters;

namespace Fondslupe.Tests.Adapters;

/// <summary>Counting gateway testdouble: records every request and never performs network access.</summary>
internal sealed class CountingEgressGateway : IIssuerEgressGateway
{
    private readonly Func<Uri, Task<IssuerEgressResponse>> _behavior;

    public CountingEgressGateway(Func<Uri, Task<IssuerEgressResponse>> behavior)
    {
        _behavior = behavior;
    }

    public List<Uri> Requests { get; } = new();

    public int CallCount => Requests.Count;

    public static CountingEgressGateway ReturningFixture(string fixtureFile)
    {
        var bytes = AdapterFixture.Load(fixtureFile);
        return new CountingEgressGateway(_ => Task.FromResult(new IssuerEgressResponse(200, bytes, "application/xls")));
    }

    public static CountingEgressGateway ReturningStatus(int statusCode, byte[]? body = null)
    {
        var payload = body ?? Array.Empty<byte>();
        return new CountingEgressGateway(_ => Task.FromResult(new IssuerEgressResponse(statusCode, payload, null)));
    }

    public static CountingEgressGateway Throwing(string errorCode, string message)
    {
        return new CountingEgressGateway(Fail);

        // Complete transport-failure behavior of the testdouble: every call fails controlled,
        // exactly as a timed-out or unreachable issuer endpoint would.
        Task<IssuerEgressResponse> Fail(Uri url)
        {
            throw new IssuerEgressException(errorCode, message);
        }
    }

    public Task<IssuerEgressResponse> GetAsync(Uri url, CancellationToken cancellationToken = default)
    {
        Requests.Add(url);
        return _behavior(url);
    }
}

/// <summary>Access to the recorded HSBC fixtures. Never performs network access.</summary>
internal static class AdapterFixture
{
    public const string GoldenFile = "hsbc-ie00b4x9l533-holdings-2026-12-31.xls";
    public const string ChangedColumnsFile = "hsbc-mutated-changed-columns.xls";
    public const string EmptyTableFile = "hsbc-mutated-empty-table.xls";
    public const string MissingDateFile = "hsbc-mutated-missing-date.xls";
    public const string NumericIsinFile = "hsbc-mutated-numeric-isin.xls";
    public const string BadLuhnIsinFile = "hsbc-mutated-bad-luhn-isin.xls";
    public const string LowercaseIsinFile = "hsbc-mutated-lowercase-isin.xls";
    public const string NumericNameFile = "hsbc-mutated-numeric-name.xls";
    public const string NumericCurrencyFile = "hsbc-mutated-numeric-currency.xls";
    public const string NumericCountryFile = "hsbc-mutated-numeric-country.xls";
    public const string EmptyNameFile = "hsbc-mutated-empty-name.xls";
    public const string EmptyCurrencyFile = "hsbc-mutated-empty-currency.xls";
    public const string TextDateFile = "hsbc-mutated-text-date.xls";
    public const string TextWeightFile = "hsbc-mutated-text-weight.xls";
    public const string BooleanIsinFile = "hsbc-mutated-boolean-isin.xls";
    public const string ErrorIsinFile = "hsbc-mutated-error-isin.xls";
    public const string ErrorCountryFile = "hsbc-mutated-error-country.xls";
    public const string ErrorNameFile = "hsbc-mutated-error-name.xls";
    public const string ErrorWeightFile = "hsbc-mutated-error-weight.xls";
    public const string ErrorDateFile = "hsbc-mutated-error-date.xls";
    public const string FormulaUncachedIsinFile = "hsbc-mutated-formula-uncached-isin.xls";
    public const string FormulaCachedIsinFile = "hsbc-mutated-formula-cached-isin.xls";
    public const string FormulaCachedWeightFile = "hsbc-mutated-formula-cached-weight.xls";
    public const string OleDuplicateWorkbookFormulaProbeFile = "hsbc-ole-duplicate-workbook-formula-probe.xls";
    public const string BiffOffsetFormulaBypassProbeFile = "hsbc-biff-offset-formula-bypass-probe.xls";

    public static byte[] Load(string fileName)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Holdings", "Fixtures", fileName);
        Assert.True(File.Exists(path), $"Fixture '{fileName}' missing at '{path}'.");
        return File.ReadAllBytes(path);
    }

    /// <summary>Reads the documented source URL from the provenance record instead of hardcoding endpoints in tests.</summary>
    public static string DocumentedSourceUrl()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Holdings", "Fixtures", "hsbc-ie00b4x9l533-holdings-2026-12-31.provenance.json");
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.GetProperty("sourceUrl").GetString()!;
    }

    public static string DocumentedSha256()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Holdings", "Fixtures", "hsbc-ie00b4x9l533-holdings-2026-12-31.provenance.json");
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.GetProperty("sha256").GetString()!;
    }
}

/// <summary>Minimal logger testdouble capturing level and message for protocol assertions.</summary>
internal sealed class ListLogger<T> : Microsoft.Extensions.Logging.ILogger<T>
{
    public List<(Microsoft.Extensions.Logging.LogLevel Level, string Message)> Entries { get; } = new();

    IDisposable? Microsoft.Extensions.Logging.ILogger.BeginScope<TState>(TState state) => null;

    public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;

    public void Log<TState>(
        Microsoft.Extensions.Logging.LogLevel logLevel,
        Microsoft.Extensions.Logging.EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        Entries.Add((logLevel, formatter(state, exception)));
    }
}
