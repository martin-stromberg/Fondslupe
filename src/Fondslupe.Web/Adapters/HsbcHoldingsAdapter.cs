using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using ExcelDataReader;
using Fondslupe.Web.Holdings;

namespace Fondslupe.Web.Adapters;

/// <summary>
/// Verification adapter for HSBC ETF holdings XLS downloads. The adapter deliberately supports
/// only the explicitly verified verification ISIN: an ISIN does not encode its issuer, so
/// widening coverage requires an explicit, reviewed mapping rather than guessing. All network
/// access goes through the supplied egress gateway — exactly one GET per retrieval, no list
/// scans, no parallel mass queries, no retries.
/// </summary>
public sealed class HsbcHoldingsAdapter : IIssuerHoldingsAdapter
{
    /// <summary>The verified verification ISIN of step 6.</summary>
    public const string VerificationIsin = "IE00B4X9L533";

    internal const string SourceUrlTemplateValue = "https://www.assetmanagement.hsbc.co.uk/api/v1/download/document/{isin}/gb/en/holdings";

    private static readonly byte[] OleCompoundMagic = { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 };

    private static readonly string[] ExpectedColumns =
    {
        "ISIN", "CUSIP", "SecurityName", "NumberOfShare", "MarketValue", "Country", "LocalCurrencyCode", "Weighting",
    };

    private readonly TimeProvider _timeProvider;

    static HsbcHoldingsAdapter()
    {
        // BIFF (.xls) strings may use legacy code pages; the provider is part of the shared framework.
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    /// <summary>Initializes the adapter with the application time provider.</summary>
    public HsbcHoldingsAdapter(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
    }

    /// <inheritdoc />
    public AdapterSelfDescription SelfDescription { get; } = new(
        "hsbc-xls-holdings",
        "hsbc",
        "HSBC Asset Management",
        "xls-download",
        SourceUrlTemplateValue,
        SnapshotCoverage.Full,
        "1.0.0");

    /// <inheritdoc />
    public bool Supports(string normalizedIsin)
        => string.Equals(normalizedIsin, VerificationIsin, StringComparison.Ordinal);

    /// <summary>Builds the documented HSBC holdings download URL for a canonical ISIN.</summary>
    public static Uri BuildSourceUri(string normalizedIsin)
        => new(SourceUrlTemplateValue.Replace("{isin}", normalizedIsin.ToLowerInvariant(), StringComparison.Ordinal));

    /// <inheritdoc />
    public async Task<NormalizedAdapterSnapshot> RetrieveAndNormalizeAsync(
        string normalizedIsin,
        IIssuerEgressGateway gateway,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(gateway);
        if (!Supports(normalizedIsin))
        {
            throw new AdapterException("unsupported-isin", $"The HSBC adapter does not support ISIN '{normalizedIsin}'.");
        }

        var sourceUri = BuildSourceUri(normalizedIsin);
        IssuerEgressResponse response;
        try
        {
            response = await gateway.GetAsync(sourceUri, cancellationToken).ConfigureAwait(false);
        }
        catch (IssuerEgressException exception)
        {
            throw new AdapterException(exception.ErrorCode, exception.Message, exception);
        }

        if (response.StatusCode != 200)
        {
            throw new AdapterException(
                "http-error-status",
                string.Create(CultureInfo.InvariantCulture, $"The HSBC endpoint answered with HTTP {response.StatusCode} instead of delivering holdings."));
        }

        var body = response.Body;
        if (body.Length < OleCompoundMagic.Length || !body.AsSpan(0, OleCompoundMagic.Length).SequenceEqual(OleCompoundMagic))
        {
            throw new AdapterException("invalid-format", "The HSBC response is not an OLE compound (.xls) document.");
        }

        var positions = ParsePositions(body, out var referenceDate);
        var retrievedAt = _timeProvider.GetUtcNow();
        return new NormalizedAdapterSnapshot(
            normalizedIsin,
            SelfDescription.IssuerKey,
            SelfDescription.IssuerDisplayName,
            referenceDate,
            retrievedAt,
            SelfDescription.IssuerKey,
            sourceUri.AbsoluteUri,
            SnapshotCoverage.Full,
            positions,
            "xls",
            body.Length,
            Convert.ToHexString(SHA256.HashData(body)).ToLowerInvariant());
    }

    private static IReadOnlyList<HoldingPosition> ParsePositions(byte[] body, out DateOnly referenceDate)
    {
        referenceDate = default;
        try
        {
            // The bounded guard is the only OLE parser in the importing path. It extracts the
            // one unambiguous Workbook stream and rejects FORMULA records beneath the cell-value
            // layer; ExcelDataReader then receives that stream as raw BIFF instead of parsing the
            // untrusted compound container a second time with more tolerant OLE semantics.
            var workbookBytes = BiffWorkbookStructureGuard.ExtractValidatedWorkbookStream(body);
            using var stream = new MemoryStream(workbookBytes, writable: false);
            using var reader = ExcelReaderFactory.CreateBinaryReader(stream);
            do
            {
                if (!string.Equals(reader.Name, "Report", StringComparison.Ordinal))
                {
                    continue;
                }

                return ParseReportSheet(reader, out referenceDate);
            }
            while (reader.NextResult());

            throw new AdapterException("invalid-format", "The HSBC workbook does not contain the expected sheet 'Report'.");
        }
        catch (AdapterException)
        {
            throw;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Any mid-parse failure (truncated stream, broken BIFF records, unsupported encoding)
            // discards every position read so far. Partial estimates never leave the adapter.
            throw new AdapterException("invalid-format", "The HSBC workbook could not be parsed completely; it may be truncated or corrupted.", exception);
        }
    }

    private static IReadOnlyList<HoldingPosition> ParseReportSheet(IExcelDataReader reader, out DateOnly referenceDate)
    {
        referenceDate = default;
        var foundReferenceDate = false;
        var headerRowIndex = -1;
        var sawIsinHeaderStart = false;
        var positions = new List<HoldingPosition>();
        var rowIndex = -1;

        while (reader.Read())
        {
            rowIndex++;
            if (headerRowIndex < 0)
            {
                if (IsCellText(reader, 0, "Date") && !foundReferenceDate)
                {
                    var value = GetCellValue(reader, 1);
                    switch (value)
                    {
                        case null:
                            break;
                        case double serial:
                            referenceDate = DateOnly.FromDateTime(DateTime.FromOADate(serial));
                            foundReferenceDate = true;
                            break;
                        case DateTime dateTime:
                            referenceDate = DateOnly.FromDateTime(dateTime);
                            foundReferenceDate = true;
                            break;
                        default:
                            // A text-, boolean- or otherwise typed date cell is a type corruption
                            // of the key reference-date field. Converting arbitrary text dates is
                            // rejected as silent interpretation; the controlled error wins.
                            throw new AdapterException(
                                "invalid-format",
                                string.Create(
                                    CultureInfo.InvariantCulture,
                                    $"The HSBC reference date cell is not a numeric Excel date but {value.GetType().Name}; the file is treated as corrupted."));
                    }
                }

                var firstCell = GetCellText(reader, 0);
                if (string.Equals(firstCell, "ISIN", StringComparison.Ordinal))
                {
                    sawIsinHeaderStart = true;
                    if (HeaderMatches(reader))
                    {
                        headerRowIndex = rowIndex;
                    }
                }

                continue;
            }

            if (RowIsEmpty(reader))
            {
                continue;
            }

            positions.Add(ParseDataRow(reader));
        }

        if (headerRowIndex < 0)
        {
            if (sawIsinHeaderStart)
            {
                throw new AdapterException("changed-columns", "The HSBC holdings columns changed; the exact expected column sequence was not found.");
            }

            throw new AdapterException("invalid-format", "The HSBC sheet does not contain the expected holdings header row.");
        }

        if (!foundReferenceDate)
        {
            throw new AdapterException("missing-reference-date", "The HSBC sheet does not deliver a usable reference date.");
        }

        if (positions.Count == 0)
        {
            throw new AdapterException("empty-table", "The HSBC sheet contains no holdings rows.");
        }

        return positions;
    }

    private static HoldingPosition ParseDataRow(IExcelDataReader reader)
    {
        var weightValue = GetCellValue(reader, 7);
        if (weightValue is not double weighting)
        {
            throw new AdapterException("invalid-format", "A HSBC holdings row does not carry a numeric weighting.");
        }

        // Type changes in key text fields are corruption evidence, not optional absence: a
        // numeric/boolean/date-typed ISIN, name, country or currency cell must never degrade
        // silently to null. Empty cells are per-field decisions of the documented type matrix:
        // ISIN and country are legitimately empty for cash/settlement rows (105/100 rows in the
        // verified original), while name and currency are delivered in every single row of the
        // original — their absence is corruption and fails controlled instead of importing
        // unidentifiable or currency-less positions.
        var isin = ReadOptionalTextCell(reader, 0, "ISIN");
        var name = ReadOptionalTextCell(reader, 2, "security name");
        var country = ReadOptionalTextCell(reader, 5, "country");
        var currency = ReadOptionalTextCell(reader, 6, "currency");

        if (name is null)
        {
            throw new AdapterException("invalid-format", "A HSBC holdings row does not carry a security name; the position would be unidentifiable.");
        }

        if (currency is null)
        {
            throw new AdapterException("invalid-format", "A HSBC holdings row does not carry a currency code.");
        }

        if (isin is not null && !IsinValidator.IsValidAsDelivered(isin))
        {
            throw new AdapterException(
                "invalid-format",
                "A HSBC holdings row carries a textually delivered ISIN that fails the ISO 6166 shape or Luhn check digit; the file is treated as corrupted rather than importing a wrong position identifier.");
        }

        return new HoldingPosition(
            isin,
            name,
            null,
            decimal.Round((decimal)weighting, 8),
            country,
            null,
            currency,
            null);
    }

    /// <summary>
    /// Reads a text cell that may be legitimately empty. A present value of any non-string type
    /// (number, boolean, date) is a type corruption of the source file and fails controlled
    /// instead of degrading silently to null.
    /// </summary>
    private static string? ReadOptionalTextCell(IExcelDataReader reader, int column, string fieldName)
    {
        var value = GetCellValue(reader, column);
        if (value is null)
        {
            return null;
        }

        if (value is string text)
        {
            return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        }

        throw new AdapterException(
            "invalid-format",
            string.Create(
                CultureInfo.InvariantCulture,
                $"A HSBC holdings row carries a non-textual {fieldName} cell ({value.GetType().Name}); the file is treated as corrupted instead of silently dropping the field."));
    }

    private static bool HeaderMatches(IExcelDataReader reader)
    {
        if (reader.FieldCount < ExpectedColumns.Length)
        {
            return false;
        }

        for (var column = 0; column < ExpectedColumns.Length; column++)
        {
            if (!string.Equals(GetCellText(reader, column), ExpectedColumns[column], StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    private static bool RowIsEmpty(IExcelDataReader reader)
    {
        for (var column = 0; column < reader.FieldCount; column++)
        {
            if (GetCellValue(reader, column) is not null)
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsCellText(IExcelDataReader reader, int column, string expected)
        => string.Equals(GetCellText(reader, column), expected, StringComparison.Ordinal);

    /// <summary>
    /// Central cell access for every field of the sheet. An Excel error cell (#N/A, #REF!,
    /// #VALUE! and the other error literals) surfaces as null at the value layer — it is never
    /// legitimate emptiness, so it fails controlled here for every field, optional ones
    /// included, instead of silently dropping the field. Formula cells whose cached result is
    /// an error are covered by the same error marker; formula cells with any other cached or
    /// missing result are already rejected structurally before parsing.
    /// </summary>
    private static object? GetCellValue(IExcelDataReader reader, int column)
    {
        if (column >= reader.FieldCount)
        {
            return null;
        }

        if (reader.GetCellError(column) is { } cellError)
        {
            throw new AdapterException(
                "invalid-format",
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"A HSBC holdings cell carries the Excel error value {cellError}; error cells are corruption evidence, never legitimate emptiness."));
        }

        return reader.GetValue(column);
    }

    private static string? GetCellText(IExcelDataReader reader, int column)
        => GetCellValue(reader, column) as string;

    private static string? EmptyToNull(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
