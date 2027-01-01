using System.Buffers.Binary;
using System.Text;
using Fondslupe.Tests.Holdings;
using Fondslupe.Web.Adapters;

namespace Fondslupe.Tests.Adapters;

/// <summary>
/// Fixture-based, fully network-independent verification of the HSBC adapter: golden-file
/// normalization, provenance, honest null fields, controlled failures and exactly-one-fetch behavior.
/// </summary>
public sealed class HsbcHoldingsAdapterTests
{
    private static readonly DateTimeOffset RetrievalTime = new(2026, 12, 12, 8, 0, 0, TimeSpan.Zero);

    private static (HsbcHoldingsAdapter Adapter, ControlledTimeProvider Clock) CreateAdapter()
    {
        var clock = new ControlledTimeProvider(RetrievalTime);
        return (new HsbcHoldingsAdapter(clock), clock);
    }

    [Fact]
    public void SelfDescription_IsCompleteAndDocumented()
    {
        var (adapter, _) = CreateAdapter();
        var description = adapter.SelfDescription;

        Assert.Equal("hsbc-xls-holdings", description.AdapterName);
        Assert.Equal("hsbc", description.IssuerKey);
        Assert.False(string.IsNullOrWhiteSpace(description.IssuerDisplayName));
        Assert.Equal("xls-download", description.SourceType);
        Assert.False(string.IsNullOrWhiteSpace(description.AdapterVersion));
        Assert.True(description.Coverage.IsFull);
        Assert.Contains("/api/v1/download/document/", description.SourceUrlTemplate);
        Assert.Contains("{isin}", description.SourceUrlTemplate);
    }

    [Fact]
    public void Supports_OnlyTheExplicitlyVerifiedIsinWithoutGuessing()
    {
        var (adapter, _) = CreateAdapter();
        Assert.True(adapter.Supports(HsbcHoldingsAdapter.VerificationIsin));
        Assert.False(adapter.Supports("US0378331005"));
        Assert.False(adapter.Supports("IE00B4X9L534"));
    }

    [Fact]
    public async Task GoldenFixture_NormalizesCompletelyIntoUnifiedPositionModel()
    {
        var (adapter, _) = CreateAdapter();
        var gateway = CountingEgressGateway.ReturningFixture(AdapterFixture.GoldenFile);

        var snapshot = await adapter.RetrieveAndNormalizeAsync(HsbcHoldingsAdapter.VerificationIsin, gateway);

        // Exactly one fetch for exactly this ISIN; no scans, no follow-up requests.
        Assert.Equal(1, gateway.CallCount);
        Assert.Equal(AdapterFixture.DocumentedSourceUrl(), gateway.Requests[0].AbsoluteUri);

        // Provenance: source, source URL and source reference date are traceable.
        Assert.Equal("hsbc", snapshot.SourceKey);
        Assert.Equal(AdapterFixture.DocumentedSourceUrl(), snapshot.SourceUrl);
        Assert.Equal(new DateOnly(2026, 12, 9), snapshot.IssuerReferenceDate);
        Assert.Equal(RetrievalTime, snapshot.RetrievedAtUtc);
        Assert.Equal("xls", snapshot.RawFormat);
        Assert.Equal(AdapterFixture.Load(AdapterFixture.GoldenFile).Length, snapshot.RawByteCount);
        Assert.Equal(AdapterFixture.DocumentedSha256(), snapshot.RawSha256);
        Assert.True(snapshot.Coverage.IsFull);

        // Full normalization of all rows.
        Assert.Equal(1290, snapshot.Positions.Count);

        var apple = snapshot.Positions[0];
        Assert.Equal("US0378331005", apple.Isin);
        Assert.Equal("Apple Inc", apple.Name);
        Assert.Equal(5.95402m, apple.WeightPercent);
        Assert.Equal("United States", apple.Country);
        Assert.Equal("USD", apple.Currency);

        var microsoft = snapshot.Positions[1];
        Assert.Equal("Microsoft Corp", microsoft.Name);
        Assert.Equal(3.73732m, microsoft.WeightPercent);

        // The source does not deliver ticker, sector or asset class at all: they stay empty everywhere.
        Assert.All(snapshot.Positions, position =>
        {
            Assert.Null(position.Ticker);
            Assert.Null(position.Sector);
            Assert.Null(position.AssetClass);
        });

        // Cash/settlement rows without ISIN or country keep those fields empty instead of inventing values.
        var withoutIsin = snapshot.Positions.Where(position => position.Isin is null).ToArray();
        Assert.Equal(105, withoutIsin.Length);
        Assert.Equal(100, snapshot.Positions.Count(position => position.Country is null));
        var last = snapshot.Positions[^1];
        Assert.Equal("Usd Distribution Payable", last.Name);
        Assert.Null(last.Isin);
        Assert.Null(last.Country);
        Assert.Equal("USD", last.Currency);
        Assert.Equal(0m, last.WeightPercent);

        // The delivered weights sum to the documented full-coverage total.
        var sum = snapshot.Positions.Sum(position => position.WeightPercent);
        Assert.Equal(99.99988m, sum);
    }

    [Fact]
    public async Task CorruptedOleMagic_ProducesControlledErrorWithoutPositions()
    {
        var (adapter, _) = CreateAdapter();
        var corrupted = AdapterFixture.Load(AdapterFixture.GoldenFile);
        corrupted[0] = 0x00;
        corrupted[1] = 0x00;
        var gateway = new CountingEgressGateway(_ => Task.FromResult(new IssuerEgressResponse(200, corrupted, "application/xls")));

        var exception = await Assert.ThrowsAsync<AdapterException>(() => adapter.RetrieveAndNormalizeAsync(HsbcHoldingsAdapter.VerificationIsin, gateway));
        Assert.Equal("invalid-format", exception.ErrorCode);
        Assert.Equal(1, gateway.CallCount);
    }

    [Fact]
    public async Task TruncatedFile_ProducesControlledErrorWithoutPartialPositions()
    {
        var (adapter, _) = CreateAdapter();
        var original = AdapterFixture.Load(AdapterFixture.GoldenFile);
        var truncated = original.Take(original.Length / 2).ToArray();
        var gateway = new CountingEgressGateway(_ => Task.FromResult(new IssuerEgressResponse(200, truncated, "application/xls")));

        var exception = await Assert.ThrowsAsync<AdapterException>(() => adapter.RetrieveAndNormalizeAsync(HsbcHoldingsAdapter.VerificationIsin, gateway));
        Assert.False(string.IsNullOrWhiteSpace(exception.ErrorCode));
        Assert.Equal(1, gateway.CallCount);
    }

    [Fact]
    public async Task JsonLikeBytes_ProduceControlledInvalidFormatError()
    {
        var (adapter, _) = CreateAdapter();
        var jsonBytes = Encoding.UTF8.GetBytes("{\"holdings\":[{\"name\":\"invented\"}]}");
        var gateway = new CountingEgressGateway(_ => Task.FromResult(new IssuerEgressResponse(200, jsonBytes, "application/json")));

        var exception = await Assert.ThrowsAsync<AdapterException>(() => adapter.RetrieveAndNormalizeAsync(HsbcHoldingsAdapter.VerificationIsin, gateway));
        Assert.Equal("invalid-format", exception.ErrorCode);
    }

    [Fact]
    public async Task ChangedColumns_ProduceControlledError()
    {
        var (adapter, _) = CreateAdapter();
        var gateway = CountingEgressGateway.ReturningFixture(AdapterFixture.ChangedColumnsFile);

        var exception = await Assert.ThrowsAsync<AdapterException>(() => adapter.RetrieveAndNormalizeAsync(HsbcHoldingsAdapter.VerificationIsin, gateway));
        Assert.Equal("changed-columns", exception.ErrorCode);
    }

    [Fact]
    public async Task EmptyTable_ProducesControlledError()
    {
        var (adapter, _) = CreateAdapter();
        var gateway = CountingEgressGateway.ReturningFixture(AdapterFixture.EmptyTableFile);

        var exception = await Assert.ThrowsAsync<AdapterException>(() => adapter.RetrieveAndNormalizeAsync(HsbcHoldingsAdapter.VerificationIsin, gateway));
        Assert.Equal("empty-table", exception.ErrorCode);
    }

    [Fact]
    public async Task MissingReferenceDate_ProducesControlledError()
    {
        var (adapter, _) = CreateAdapter();
        var gateway = CountingEgressGateway.ReturningFixture(AdapterFixture.MissingDateFile);

        var exception = await Assert.ThrowsAsync<AdapterException>(() => adapter.RetrieveAndNormalizeAsync(HsbcHoldingsAdapter.VerificationIsin, gateway));
        Assert.Equal("missing-reference-date", exception.ErrorCode);
    }

    [Fact]
    public async Task HttpErrorStatus_ProducesControlledErrorWithExactlyOneFetch()
    {
        var (adapter, _) = CreateAdapter();
        var gateway = CountingEgressGateway.ReturningStatus(403, Encoding.UTF8.GetBytes("<html>forbidden</html>"));

        var exception = await Assert.ThrowsAsync<AdapterException>(() => adapter.RetrieveAndNormalizeAsync(HsbcHoldingsAdapter.VerificationIsin, gateway));
        Assert.Equal("http-error-status", exception.ErrorCode);
        Assert.Contains("403", exception.Message);
        Assert.Equal(1, gateway.CallCount);
    }

    [Fact]
    public async Task GatewayTimeout_ProducesControlledErrorWithoutRetry()
    {
        var (adapter, _) = CreateAdapter();
        var gateway = CountingEgressGateway.Throwing("egress-timeout", "timeout");

        var exception = await Assert.ThrowsAsync<AdapterException>(() => adapter.RetrieveAndNormalizeAsync(HsbcHoldingsAdapter.VerificationIsin, gateway));
        Assert.Equal("egress-timeout", exception.ErrorCode);
        Assert.Equal(1, gateway.CallCount);
    }

    [Fact]
    public async Task UnsupportedIsin_FailsBeforeAnyNetworkAccess()
    {
        var (adapter, _) = CreateAdapter();
        var gateway = CountingEgressGateway.ReturningFixture(AdapterFixture.GoldenFile);

        var exception = await Assert.ThrowsAsync<AdapterException>(() => adapter.RetrieveAndNormalizeAsync("US0378331005", gateway));
        Assert.Equal("unsupported-isin", exception.ErrorCode);
        Assert.Equal(0, gateway.CallCount);
    }

    /// <summary>
    /// Type-matrix regression tests (acceptance deviation AK 6.3): type-corrupted or
    /// illegitimately empty key cells must fail controlled instead of silently degrading.
    /// Every case is a dedicated single-cell mutation of the golden fixture, so a passing
    /// test is never vacuous — the unmutated remainder would import successfully.
    /// </summary>
    [Theory]
    [InlineData(AdapterFixture.NumericIsinFile, "numeric ISIN cell (acceptance probe)")]
    [InlineData(AdapterFixture.NumericNameFile, "numeric security-name cell")]
    [InlineData(AdapterFixture.NumericCurrencyFile, "numeric currency cell")]
    [InlineData(AdapterFixture.NumericCountryFile, "numeric country cell")]
    [InlineData(AdapterFixture.EmptyNameFile, "emptied security-name cell")]
    [InlineData(AdapterFixture.EmptyCurrencyFile, "emptied currency cell")]
    [InlineData(AdapterFixture.TextDateFile, "text-typed reference date cell")]
    [InlineData(AdapterFixture.TextWeightFile, "text-typed weighting cell")]
    [InlineData(AdapterFixture.BadLuhnIsinFile, "textual ISIN with wrong Luhn check digit")]
    [InlineData(AdapterFixture.LowercaseIsinFile, "lowercase textual ISIN")]
    public async Task TypeCorruptedKeyCells_ProduceControlledInvalidFormatErrorWithoutPositions(string fixtureFile, string scenario)
    {
        var (adapter, _) = CreateAdapter();
        var gateway = CountingEgressGateway.ReturningFixture(fixtureFile);

        var exception = await Assert.ThrowsAsync<AdapterException>(() => adapter.RetrieveAndNormalizeAsync(HsbcHoldingsAdapter.VerificationIsin, gateway));
        Assert.Equal("invalid-format", exception.ErrorCode);
        Assert.Equal(1, gateway.CallCount);
        Assert.False(string.IsNullOrWhiteSpace(scenario));
    }

    /// <summary>
    /// Error-cell matrix rows (acceptance deviation 1, second round): genuine Excel error cells
    /// (#N/A, error code 42, in every key field incl. the optional ISIN/country columns and the
    /// reference date) are corruption evidence, never legitimate emptiness. They surface as null
    /// at the value layer, so without the central error check they were silently imported. Every
    /// fixture is a verified single-cell mutation whose unmutated remainder would import fine.
    /// </summary>
    [Theory]
    [InlineData(AdapterFixture.ErrorIsinFile, "#N/A error in the optional ISIN cell")]
    [InlineData(AdapterFixture.ErrorCountryFile, "#N/A error in the optional country cell")]
    [InlineData(AdapterFixture.ErrorNameFile, "#N/A error in the security-name cell")]
    [InlineData(AdapterFixture.ErrorWeightFile, "#N/A error in the weighting cell")]
    [InlineData(AdapterFixture.ErrorDateFile, "#N/A error in the reference-date cell")]
    [InlineData(AdapterFixture.BooleanIsinFile, "boolean-typed ISIN cell")]
    public async Task ErrorAndBooleanCells_ProduceControlledInvalidFormatErrorWithoutPositions(string fixtureFile, string scenario)
    {
        var (adapter, _) = CreateAdapter();
        var gateway = CountingEgressGateway.ReturningFixture(fixtureFile);

        var exception = await Assert.ThrowsAsync<AdapterException>(() => adapter.RetrieveAndNormalizeAsync(HsbcHoldingsAdapter.VerificationIsin, gateway));
        Assert.Equal("invalid-format", exception.ErrorCode);
        Assert.Equal(1, gateway.CallCount);
        Assert.False(string.IsNullOrWhiteSpace(scenario));
    }

    /// <summary>
    /// Formula matrix rows (acceptance deviation 1, second round): the verified export contains
    /// zero formula records, so every formula shape is structural corruption — including the
    /// dangerous cached forms whose value layer is indistinguishable from correctly typed cells
    /// (verified cellwise identical to the golden fixture) and the uncached xlwt shape that
    /// silently degraded the Apple ISIN to null before this correction.
    /// </summary>
    [Theory]
    [InlineData(AdapterFixture.FormulaUncachedIsinFile, "uncached formula in the ISIN cell (acceptance probe)")]
    [InlineData(AdapterFixture.FormulaCachedIsinFile, "formula with correct cached string in the ISIN cell")]
    [InlineData(AdapterFixture.FormulaCachedWeightFile, "formula with correct cached number in the weighting cell")]
    public async Task FormulaCells_ProduceControlledInvalidFormatErrorWithoutPositions(string fixtureFile, string scenario)
    {
        var (adapter, _) = CreateAdapter();
        var gateway = CountingEgressGateway.ReturningFixture(fixtureFile);

        var exception = await Assert.ThrowsAsync<AdapterException>(() => adapter.RetrieveAndNormalizeAsync(HsbcHoldingsAdapter.VerificationIsin, gateway));
        Assert.Equal("invalid-format", exception.ErrorCode);
        Assert.Equal(1, gateway.CallCount);
        Assert.False(string.IsNullOrWhiteSpace(scenario));
    }

    /// <summary>
    /// Hidden and very-hidden worksheets remain reader-reachable through BOUNDSHEET: visibility
    /// suppresses UI display, not substream interpretation. The offset walk therefore ignores
    /// visibility as a filtering criterion. Mutating only that byte must never make the cached
    /// formula in the same worksheet invisible to the guard.
    /// </summary>
    [Theory]
    [InlineData(1, "hidden")]
    [InlineData(2, "very hidden")]
    public async Task FormulaInHiddenOrVeryHiddenWorksheet_IsStillRejected(byte visibility, string scenario)
    {
        var probe = AdapterFixture.Load(AdapterFixture.FormulaCachedIsinFile);
        var visibilityOffset = FindFirstBoundSheetVisibilityOffset(probe);
        Assert.Equal(0, probe[visibilityOffset]);
        probe[visibilityOffset] = visibility;
        var (adapter, _) = CreateAdapter();
        var gateway = new CountingEgressGateway(_ => Task.FromResult(new IssuerEgressResponse(200, probe, "application/xls")));

        var exception = await Assert.ThrowsAsync<AdapterException>(() => adapter.RetrieveAndNormalizeAsync(HsbcHoldingsAdapter.VerificationIsin, gateway));

        Assert.Equal("invalid-format", exception.ErrorCode);
        Assert.Contains("formula", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(string.IsNullOrWhiteSpace(scenario));
        Assert.Equal(1, gateway.CallCount);
    }

    /// <summary>
    /// Chart, macro-sheet and VBA-module substreams are reader-addressable workbook substreams
    /// even though they are not worksheet value surfaces. The guard must not use the BOUNDSHEET
    /// type as a scan filter: a FORMULA opcode in each of these substream shapes remains
    /// corruption evidence. The mutations keep BOUNDSHEET.dt and the target BOF.dt consistent.
    /// </summary>
    [Theory]
    [InlineData(0x02, 0x0020, "chart")]
    [InlineData(0x01, 0x0040, "macro")]
    [InlineData(0x06, 0x0006, "module")]
    public async Task FormulaInChartMacroOrModuleSubstream_IsStillRejected(int sheetType, int bofType, string scenario)
    {
        var probe = AdapterFixture.Load(AdapterFixture.FormulaCachedIsinFile);
        var boundSheetOffset = FindFirstBoundSheetRecordOffset(probe);
        var workbookOffset = FindRegularWorkbookStreamOffset(probe);
        var sheetTarget = (int)BinaryPrimitives.ReadUInt32LittleEndian(probe.AsSpan(boundSheetOffset + 4, 4));
        var sheetOffset = workbookOffset + sheetTarget;
        Assert.Equal(0, probe[boundSheetOffset + 9]);
        Assert.Equal(0x0010, BinaryPrimitives.ReadUInt16LittleEndian(probe.AsSpan(sheetOffset + 6, 2)));
        probe[boundSheetOffset + 9] = (byte)sheetType;
        BinaryPrimitives.WriteUInt16LittleEndian(probe.AsSpan(sheetOffset + 6, 2), (ushort)bofType);
        var (adapter, _) = CreateAdapter();
        var gateway = new CountingEgressGateway(_ => Task.FromResult(new IssuerEgressResponse(200, probe, "application/xls")));

        var exception = await Assert.ThrowsAsync<AdapterException>(() => adapter.RetrieveAndNormalizeAsync(HsbcHoldingsAdapter.VerificationIsin, gateway));

        Assert.Equal("invalid-format", exception.ErrorCode);
        Assert.Contains("formula", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(string.IsNullOrWhiteSpace(scenario));
        Assert.Equal(1, gateway.CallCount);
    }

    [Fact]
    public async Task InvalidBoundSheetType_FailsClosedBeforeTargetInterpretation()
    {
        var probe = AdapterFixture.Load(AdapterFixture.FormulaCachedIsinFile);
        var boundSheetOffset = FindFirstBoundSheetRecordOffset(probe);
        probe[boundSheetOffset + 9] = 3; // outside the MS-XLS dt inventory 0/1/2/6
        var (adapter, _) = CreateAdapter();
        var gateway = new CountingEgressGateway(_ => Task.FromResult(new IssuerEgressResponse(200, probe, "application/xls")));

        var exception = await Assert.ThrowsAsync<AdapterException>(() => adapter.RetrieveAndNormalizeAsync(HsbcHoldingsAdapter.VerificationIsin, gateway));

        Assert.Equal("invalid-format", exception.ErrorCode);
        Assert.Contains("invalid hidden state or sheet type", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, gateway.CallCount);
    }

    [Fact]
    public async Task NestedBofInsideSheetSubstream_FailsClosedInsteadOfRestartingFraming()
    {
        var probe = AdapterFixture.Load(AdapterFixture.FormulaCachedIsinFile);
        var workbookOffset = FindRegularWorkbookStreamOffset(probe);
        var sheetOffset = workbookOffset + 56755;
        var firstRecordAfterBof = sheetOffset + 20; // fixed four-byte header plus sixteen-byte BIFF8 BOF payload
        Assert.NotEqual(0x0809, BinaryPrimitives.ReadUInt16LittleEndian(probe.AsSpan(firstRecordAfterBof, 2)));
        BinaryPrimitives.WriteUInt16LittleEndian(probe.AsSpan(firstRecordAfterBof, 2), 0x0809);
        var (adapter, _) = CreateAdapter();
        var gateway = new CountingEgressGateway(_ => Task.FromResult(new IssuerEgressResponse(200, probe, "application/xls")));

        var exception = await Assert.ThrowsAsync<AdapterException>(() => adapter.RetrieveAndNormalizeAsync(HsbcHoldingsAdapter.VerificationIsin, gateway));

        Assert.Equal("invalid-format", exception.ErrorCode);
        Assert.Contains("nested BOF", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, gateway.CallCount);
    }

    /// <summary>
    /// Builds a tiny well-formed sheet BOF/EOF island inside the opaque payload of the large
    /// workbook-globals SST record, then points BOUNDSHEET at it. The island itself can be
    /// walked, so rejection must come from the coverage check proving overlap with globals —
    /// not from a truncated fake substream or from non-zero tail bytes.
    /// </summary>
    [Fact]
    public async Task SheetOffsetOverlappingWorkbookGlobals_FailsClosedAfterWalkingTheTarget()
    {
        var probe = AdapterFixture.Load(AdapterFixture.FormulaCachedIsinFile);
        var boundSheetOffset = FindFirstBoundSheetRecordOffset(probe);
        var workbookOffset = FindRegularWorkbookStreamOffset(probe);
        const int overlappingTarget = 1000; // inside the first large SST record payload, before the globals EOF at 56751
        BinaryPrimitives.WriteUInt32LittleEndian(probe.AsSpan(boundSheetOffset + 4, 4), overlappingTarget);
        var fakeSubstream = new byte[24];
        fakeSubstream[0] = 0x09;
        fakeSubstream[1] = 0x08;
        fakeSubstream[2] = 0x10; // fixed BIFF8 BOF payload length 16
        fakeSubstream[5] = 0x06; // version 0x0600
        fakeSubstream[6] = 0x10; // worksheet BOF type 0x0010
        fakeSubstream[20] = 0x0A; // zero-length EOF immediately after the BOF
        fakeSubstream.CopyTo(probe, workbookOffset + overlappingTarget);
        var (adapter, _) = CreateAdapter();
        var gateway = new CountingEgressGateway(_ => Task.FromResult(new IssuerEgressResponse(200, probe, "application/xls")));

        var exception = await Assert.ThrowsAsync<AdapterException>(() => adapter.RetrieveAndNormalizeAsync(HsbcHoldingsAdapter.VerificationIsin, gateway));

        Assert.Equal("invalid-format", exception.ErrorCode);
        Assert.True(exception.Message.Contains("overlap", StringComparison.OrdinalIgnoreCase), exception.Message);
        Assert.Equal(1, gateway.CallCount);
    }

    /// <summary>
    /// Non-vacuum control for the gap/coverage rule on the exact final-verification probe:
    /// neutralizing the FORMULA opcode must not make the four inserted non-zero bytes
    /// acceptable. The rejection then comes from unreachable non-zero coverage rather than
    /// formula detection.
    /// </summary>
    [Fact]
    public async Task ExactBiffOffsetProbeWithoutFormula_StillFailsOnNonZeroUnreachableGap()
    {
        var probe = AdapterFixture.Load(AdapterFixture.BiffOffsetFormulaBypassProbeFile);
        BinaryPrimitives.WriteUInt16LittleEndian(probe.AsSpan(57341 + 512, 2), 0x0000); // FORMULA
        BinaryPrimitives.WriteUInt16LittleEndian(probe.AsSpan(57370 + 512, 2), 0x0000); // cached-result STRING companion
        var (adapter, _) = CreateAdapter();
        var gateway = new CountingEgressGateway(_ => Task.FromResult(new IssuerEgressResponse(200, probe, "application/xls")));

        var exception = await Assert.ThrowsAsync<AdapterException>(() => adapter.RetrieveAndNormalizeAsync(HsbcHoldingsAdapter.VerificationIsin, gateway));

        Assert.Equal("invalid-format", exception.ErrorCode);
        Assert.Contains("outside the scanned", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, gateway.CallCount);
    }

    [Fact]
    public async Task NonBiff8WorkbookVersion_FailsClosedInsteadOfGuessingLegacyFraming()
    {
        var probe = AdapterFixture.Load(AdapterFixture.FormulaCachedIsinFile);
        var workbookOffset = FindRegularWorkbookStreamOffset(probe);
        Assert.Equal(0x0600, BinaryPrimitives.ReadUInt16LittleEndian(probe.AsSpan(workbookOffset + 4, 2)));
        BinaryPrimitives.WriteUInt16LittleEndian(probe.AsSpan(workbookOffset + 4, 2), 0x0500);
        var (adapter, _) = CreateAdapter();
        var gateway = new CountingEgressGateway(_ => Task.FromResult(new IssuerEgressResponse(200, probe, "application/xls")));

        var exception = await Assert.ThrowsAsync<AdapterException>(() => adapter.RetrieveAndNormalizeAsync(HsbcHoldingsAdapter.VerificationIsin, gateway));

        Assert.Equal("invalid-format", exception.ErrorCode);
        Assert.Contains("not BIFF8", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, gateway.CallCount);
    }

    [Fact]
    public async Task FilePassRecord_FailsClosedBecauseEncryptedBiffCannotBeScannedEquivalently()
    {
        var probe = AdapterFixture.Load(AdapterFixture.FormulaCachedIsinFile);
        var workbookOffset = FindRegularWorkbookStreamOffset(probe);
        var firstRecordAfterGlobalsBof = workbookOffset + 20;
        BinaryPrimitives.WriteUInt16LittleEndian(probe.AsSpan(firstRecordAfterGlobalsBof, 2), 0x002F);
        var (adapter, _) = CreateAdapter();
        var gateway = new CountingEgressGateway(_ => Task.FromResult(new IssuerEgressResponse(200, probe, "application/xls")));

        var exception = await Assert.ThrowsAsync<AdapterException>(() => adapter.RetrieveAndNormalizeAsync(HsbcHoldingsAdapter.VerificationIsin, gateway));

        Assert.Equal("invalid-format", exception.ErrorCode);
        Assert.Contains("encrypted or obfuscated", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, gateway.CallCount);
    }

    /// <summary>
    /// Exact final-acceptance OLE probe: the tree-reachable Workbook stream is the valid
    /// 212992-byte workbook of the cached-formula fixture and contains one FORMULA record; a
    /// later orphaned duplicate directory entry carries the same accepted name but points to a
    /// neutral 4096-byte stream. ExcelDataReader/xlrd select the former, while the old linear
    /// last-match guard scanned the latter and allowed a full import. Duplicate accepted stream
    /// names are ambiguous container corruption and must fail closed before reader selection.
    /// </summary>
    [Fact]
    public async Task DuplicateWorkbookDirectoryEntry_FailsClosedInsteadOfScanningTheOrphanedNeutralStream()
    {
        var probe = AdapterFixture.Load(AdapterFixture.OleDuplicateWorkbookFormulaProbeFile);
        Assert.Equal(220160, probe.Length);
        Assert.Equal(2, CountByteSequence(probe, Encoding.Unicode.GetBytes("Workbook")));
        Assert.Equal(new byte[] { 0x06, 0x00, 0x19, 0x00 }, probe.Skip(57849).Take(4).ToArray());
        var (adapter, _) = CreateAdapter();
        var gateway = new CountingEgressGateway(_ => Task.FromResult(new IssuerEgressResponse(200, probe, "application/xls")));

        var exception = await Assert.ThrowsAsync<AdapterException>(() => adapter.RetrieveAndNormalizeAsync(HsbcHoldingsAdapter.VerificationIsin, gateway));

        Assert.Equal("invalid-format", exception.ErrorCode);
        Assert.Contains("duplicate workbook stream", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, gateway.CallCount);
    }

    /// <summary>
    /// Exact final-verification probe, byte-identical including its SHA-256: four bytes
    /// `00 00 e8 03` were inserted immediately after the workbook-globals EOF and the
    /// BOUNDSHEET target was advanced by the same four bytes. A linear scan interprets those
    /// bytes as a length-1000 record and jumps beyond the real FORMULA record at 57341, while
    /// ExcelDataReader jumps to the adjusted absolute sheet offset and evaluates the formula.
    /// The offset-following guard must therefore reject this file specifically as formula
    /// corruption; rejection only because of the non-zero gap would not prove the regression.
    /// </summary>
    [Fact]
    public async Task ExactBiffOffsetFormulaBypassProbe_FailsClosedAtTheOffsetReachedFormulaRecord()
    {
        var probe = AdapterFixture.Load(AdapterFixture.BiffOffsetFormulaBypassProbeFile);
        Assert.Equal(216576, probe.Length);
        Assert.Equal(
            "b0cc37089f510ecc2e54e12353cb7f3afc942e165f0bc4aceade07358f74c756",
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(probe)).ToLowerInvariant());
        Assert.Equal(new byte[] { 0x00, 0x00, 0xE8, 0x03 }, probe.Skip(56755 + 512).Take(4).ToArray());
        Assert.Equal(new byte[] { 0x06, 0x00, 0x19, 0x00 }, probe.Skip(57341 + 512).Take(4).ToArray());
        var (adapter, _) = CreateAdapter();
        var gateway = new CountingEgressGateway(_ => Task.FromResult(new IssuerEgressResponse(200, probe, "application/xls")));

        var exception = await Assert.ThrowsAsync<AdapterException>(() => adapter.RetrieveAndNormalizeAsync(HsbcHoldingsAdapter.VerificationIsin, gateway));

        Assert.Equal("invalid-format", exception.ErrorCode);
        Assert.Contains("formula", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, gateway.CallCount);
    }

    /// <summary>
    /// Exact final-verification CFB probe, byte-identical including its SHA-256: the workbook
    /// directory entry is unchanged except that the high DWORD of its 64-bit stream-size field
    /// is one. Ignoring the upper word makes the malformed file importable; the strict CFB
    /// subset must instead read the full field and fail closed before chain extraction.
    /// </summary>
    [Fact]
    public async Task ExactOleHighDwordStreamSizeProbe_FailsClosedBeforeTruncatingTheSizeTo32Bits()
    {
        var probe = AdapterFixture.Load(AdapterFixture.GoldenFile);
        var directorySector = (int)BinaryPrimitives.ReadUInt32LittleEndian(probe.AsSpan(48, 4));
        var workbookEntryOffset = 512 + (directorySector * 512) + 128;
        probe[workbookEntryOffset + 124] = 1; // high DWORD of the 64-bit stream size, exactly the final-verification mutation
        Assert.Equal(243200, probe.Length);
        Assert.Equal(
            "d00a29b083ac1a271880e7418b11198188fb6e9d8dd7dfdb20c812e3be7e44b7",
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(probe)).ToLowerInvariant());
        Assert.Equal(1u, BinaryPrimitives.ReadUInt32LittleEndian(probe.AsSpan(workbookEntryOffset + 124, 4)));
        var (adapter, _) = CreateAdapter();
        var gateway = new CountingEgressGateway(_ => Task.FromResult(new IssuerEgressResponse(200, probe, "application/xls")));

        var exception = await Assert.ThrowsAsync<AdapterException>(() => adapter.RetrieveAndNormalizeAsync(HsbcHoldingsAdapter.VerificationIsin, gateway));

        Assert.Equal("invalid-format", exception.ErrorCode);
        Assert.Contains("high 32-bit word", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, gateway.CallCount);
    }

    /// <summary>
    /// Companion selection probe: ExcelDataReader 3.9's FindEntry does not check whether the
    /// matching directory object is a stream. A storage-typed Workbook object therefore selects
    /// bytes just like a stream, while a type-filtering guard would skip it and scan the later
    /// neutral duplicate. The strict reader must reject the object type instead of scanning on.
    /// </summary>
    [Fact]
    public async Task NonStreamWorkbookDirectoryEntry_FailsClosedInsteadOfBeingSkipped()
    {
        var probe = AdapterFixture.Load(AdapterFixture.OleDuplicateWorkbookFormulaProbeFile);
        var directorySector = (int)BinaryPrimitives.ReadUInt32LittleEndian(probe.AsSpan(48, 4));
        var firstWorkbookEntryOffset = 512 + (directorySector * 512) + 128;
        probe[firstWorkbookEntryOffset + 66] = 1; // STGTY_STORAGE: same name/location, no longer a stream object
        var (adapter, _) = CreateAdapter();
        var gateway = new CountingEgressGateway(_ => Task.FromResult(new IssuerEgressResponse(200, probe, "application/xls")));

        var exception = await Assert.ThrowsAsync<AdapterException>(() => adapter.RetrieveAndNormalizeAsync(HsbcHoldingsAdapter.VerificationIsin, gateway));

        Assert.Equal("invalid-format", exception.ErrorCode);
        Assert.Contains("not a stream object", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, gateway.CallCount);
    }

    /// <summary>
    /// ExcelDataReader treats the first directory slot as RootEntry even when its object type is
    /// wrong. Because the mini-stream container is selected through that slot, searching for a
    /// later type-5 root would be another guard/reader divergence. The strict subset rejects the
    /// malformed root layout instead.
    /// </summary>
    [Fact]
    public async Task DirectoryWithoutLeadingRootEntry_FailsClosedInsteadOfDivergingOnMiniStreamSelection()
    {
        var probe = AdapterFixture.Load(AdapterFixture.OleDuplicateWorkbookFormulaProbeFile);
        var directorySector = (int)BinaryPrimitives.ReadUInt32LittleEndian(probe.AsSpan(48, 4));
        var rootEntryOffset = 512 + (directorySector * 512);
        probe[rootEntryOffset + 66] = 2; // first slot is no longer the required root object
        var (adapter, _) = CreateAdapter();
        var gateway = new CountingEgressGateway(_ => Task.FromResult(new IssuerEgressResponse(200, probe, "application/xls")));

        var exception = await Assert.ThrowsAsync<AdapterException>(() => adapter.RetrieveAndNormalizeAsync(HsbcHoldingsAdapter.VerificationIsin, gateway));

        Assert.Equal("invalid-format", exception.ErrorCode);
        Assert.Contains("does not start with its single root entry", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, gateway.CallCount);
    }

    /// <summary>
    /// Directory names are null-terminated in valid CFB, but ExcelDataReader decodes exactly the
    /// declared byte count without requiring that terminator. A length-16 non-terminated
    /// Workbook name therefore still matches the reader while a subtraction-based guard would
    /// decode only seven characters, skip the formula-bearing first entry and scan the neutral
    /// duplicate. Malformed names must be corruption, never a skipped selection candidate.
    /// </summary>
    [Fact]
    public async Task UnterminatedWorkbookDirectoryName_FailsClosedInsteadOfBeingSkipped()
    {
        var probe = AdapterFixture.Load(AdapterFixture.OleDuplicateWorkbookFormulaProbeFile);
        var directorySector = (int)BinaryPrimitives.ReadUInt32LittleEndian(probe.AsSpan(48, 4));
        var firstWorkbookEntryOffset = 512 + (directorySector * 512) + 128;
        BinaryPrimitives.WriteUInt16LittleEndian(probe.AsSpan(firstWorkbookEntryOffset + 64, 2), 16);
        Assert.Equal("Workbook", Encoding.Unicode.GetString(probe, firstWorkbookEntryOffset, 16));
        var (adapter, _) = CreateAdapter();
        var gateway = new CountingEgressGateway(_ => Task.FromResult(new IssuerEgressResponse(200, probe, "application/xls")));

        var exception = await Assert.ThrowsAsync<AdapterException>(() => adapter.RetrieveAndNormalizeAsync(HsbcHoldingsAdapter.VerificationIsin, gateway));

        Assert.Equal("invalid-format", exception.ErrorCode);
        Assert.Contains("malformed stream name", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, gateway.CallCount);
    }

    /// <summary>
    /// Exact final-acceptance amplification shape: 4608 bytes total, 4096-byte sectors, a
    /// maximal FAT sector count and a DIFAT self-loop/repeated sector references. The old reader
    /// multiplied one physical sector into roughly a billion FAT entries before any controlled
    /// error. The correction must reject the physically impossible declaration before growth;
    /// the time and per-thread allocation assertions make a regression visible instead of only
    /// proving that some outer exception eventually occurs.
    /// </summary>
    [Fact]
    public async Task DifatSelfLoopAmplificationProbe_FailsBeforeAllocationGrowth()
    {
        var (adapter, _) = CreateAdapter();
        var probe = CreateDifatAmplificationProbe();
        var gateway = new CountingEgressGateway(_ => Task.FromResult(new IssuerEgressResponse(200, probe, "application/xls")));
        var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        var started = System.Diagnostics.Stopwatch.GetTimestamp();

        var exception = await Assert.ThrowsAsync<AdapterException>(() => adapter.RetrieveAndNormalizeAsync(HsbcHoldingsAdapter.VerificationIsin, gateway));

        var elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(started);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
        Assert.Equal("invalid-format", exception.ErrorCode);
        Assert.Contains("physically contains", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.True(elapsed < TimeSpan.FromSeconds(2), $"DIFAT probe took too long: {elapsed}");
        Assert.True(allocated < 16 * 1024 * 1024, $"DIFAT probe allocated {allocated} bytes before failing");
    }

    /// <summary>
    /// The mini-FAT is container structure even when the selected workbook is a regular stream.
    /// The guard therefore validates an existing mini-FAT eagerly; a cyclic mini-FAT must make
    /// the whole container fail closed instead of remaining hidden in an importable workbook.
    /// </summary>
    [Fact]
    public async Task CyclicMiniFatInRegularWorkbookFile_FailsClosed()
    {
        var probe = AdapterFixture.Load(AdapterFixture.OleDuplicateWorkbookFormulaProbeFile);
        BinaryPrimitives.WriteUInt32LittleEndian(probe.AsSpan(60, 4), 416); // first mini-FAT sector
        BinaryPrimitives.WriteUInt32LittleEndian(probe.AsSpan(64, 4), 1); // one mini-FAT sector
        var fatEntry416Offset = 512 + (428 * 512) + ((416 - 384) * 4);
        BinaryPrimitives.WriteUInt32LittleEndian(probe.AsSpan(fatEntry416Offset, 4), 416); // self-cycle
        var (adapter, _) = CreateAdapter();
        var gateway = new CountingEgressGateway(_ => Task.FromResult(new IssuerEgressResponse(200, probe, "application/xls")));

        var exception = await Assert.ThrowsAsync<AdapterException>(() => adapter.RetrieveAndNormalizeAsync(HsbcHoldingsAdapter.VerificationIsin, gateway));

        Assert.Equal("invalid-format", exception.ErrorCode);
        Assert.Contains("sector chain is broken or cyclic", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, gateway.CallCount);
    }

    /// <summary>
    /// A declared-length stream chain is exact in valid CFB. If the workbook chain continues
    /// after the byte count has been reached, those extra sectors are not benign padding: they
    /// are a malformed allocation chain and, in the worst case, a cycle beyond the bytes the
    /// value reader would consume. The strict extractor must reject the continuation at the
    /// final declared sector instead of ignoring everything after the logical stream length.
    /// </summary>
    [Fact]
    public async Task WorkbookChainContinuingBeyondDeclaredLength_FailsClosed()
    {
        var probe = AdapterFixture.Load(AdapterFixture.OleDuplicateWorkbookFormulaProbeFile);
        WriteProbeFatEntry(probe, 415, 416); // the 416-sector workbook chain now continues into the neutral stream chain
        var (adapter, _) = CreateAdapter();
        var gateway = new CountingEgressGateway(_ => Task.FromResult(new IssuerEgressResponse(200, probe, "application/xls")));

        var exception = await Assert.ThrowsAsync<AdapterException>(() => adapter.RetrieveAndNormalizeAsync(HsbcHoldingsAdapter.VerificationIsin, gateway));

        Assert.Equal("invalid-format", exception.ErrorCode);
        Assert.Contains("continues beyond its declared length", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, gateway.CallCount);
    }

    /// <summary>
    /// The inverse allocation-chain corruption: the declared workbook length needs 416 sectors,
    /// but the chain already ends after 415. Even if enough leading BIFF bytes exist to look
    /// plausible, the compound container does not physically deliver the declared stream and is
    /// corruption rather than a shortened workbook.
    /// </summary>
    [Fact]
    public async Task WorkbookChainEndingBeforeDeclaredLength_FailsClosed()
    {
        var probe = AdapterFixture.Load(AdapterFixture.OleDuplicateWorkbookFormulaProbeFile);
        WriteProbeFatEntry(probe, 414, 0xFFFFFFFE); // end one sector before the declared 212992-byte workbook is complete
        var (adapter, _) = CreateAdapter();
        var gateway = new CountingEgressGateway(_ => Task.FromResult(new IssuerEgressResponse(200, probe, "application/xls")));

        var exception = await Assert.ThrowsAsync<AdapterException>(() => adapter.RetrieveAndNormalizeAsync(HsbcHoldingsAdapter.VerificationIsin, gateway));

        Assert.Equal("invalid-format", exception.ErrorCode);
        Assert.Contains("ends before its declared length", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, gateway.CallCount);
    }

    /// <summary>
    /// CreateBinaryReader auto-detects compound documents by their first bytes. Because the
    /// extraction architecture deliberately passes raw BIFF, a Workbook stream beginning with
    /// the OLE signature would otherwise re-enter the tolerant compound parser as a nested
    /// container. That shape is impossible for a valid BIFF BOF header and must fail closed.
    /// </summary>
    [Fact]
    public async Task NestedOleSignatureInsideExtractedWorkbook_FailsClosedBeforeBinaryReader()
    {
        var probe = AdapterFixture.Load(AdapterFixture.GoldenFile);
        var workbookOffset = FindRegularWorkbookStreamOffset(probe);
        Assert.Equal(0x09, probe[workbookOffset]); // valid BIFF BOF low byte before mutation
        new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 }.CopyTo(probe, workbookOffset);
        var (adapter, _) = CreateAdapter();
        var gateway = new CountingEgressGateway(_ => Task.FromResult(new IssuerEgressResponse(200, probe, "application/xls")));

        var exception = await Assert.ThrowsAsync<AdapterException>(() => adapter.RetrieveAndNormalizeAsync(HsbcHoldingsAdapter.VerificationIsin, gateway));

        Assert.Equal("invalid-format", exception.ErrorCode);
        Assert.Contains("nested OLE compound document", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, gateway.CallCount);
    }

    private static int FindFirstBoundSheetVisibilityOffset(byte[] probe)
        => FindFirstBoundSheetRecordOffset(probe) + 4 + 4; // record header + lbPlyPos, then the visibility byte

    private static int FindFirstBoundSheetRecordOffset(byte[] probe)
    {
        var position = FindRegularWorkbookStreamOffset(probe);
        while (position + 4 <= probe.Length)
        {
            var opcode = BinaryPrimitives.ReadUInt16LittleEndian(probe.AsSpan(position, 2));
            var length = BinaryPrimitives.ReadUInt16LittleEndian(probe.AsSpan(position + 2, 2));
            if (opcode == 0x0085)
            {
                Assert.True(length >= 6, "The fixture BOUNDSHEET record must carry offset, visibility and type bytes.");
                return position;
            }

            if (opcode == 0x000A)
            {
                break;
            }

            position += 4 + length;
        }

        throw new InvalidOperationException("The fixture workbook globals do not contain a BOUNDSHEET record in their contiguous first chain.");
    }

    private static int FindRegularWorkbookStreamOffset(byte[] probe)
    {
        var directorySector = BinaryPrimitives.ReadUInt32LittleEndian(probe.AsSpan(48, 4));
        var directoryOffset = 512 + ((int)directorySector * 512);
        for (var entryOffset = directoryOffset; entryOffset + 128 <= directoryOffset + 512; entryOffset += 128)
        {
            var nameLength = BinaryPrimitives.ReadUInt16LittleEndian(probe.AsSpan(entryOffset + 64, 2));
            if (nameLength < 2)
            {
                continue;
            }

            var name = Encoding.Unicode.GetString(probe, entryOffset, nameLength - 2).TrimEnd('\0');
            if (!string.Equals(name, "Workbook", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var startSector = BinaryPrimitives.ReadUInt32LittleEndian(probe.AsSpan(entryOffset + 116, 4));
            var streamSize = BinaryPrimitives.ReadUInt32LittleEndian(probe.AsSpan(entryOffset + 120, 4));
            Assert.True(streamSize >= 4096, "The golden workbook must be a regular FAT stream for this byte-level mutation.");
            return 512 + ((int)startSector * 512);
        }

        throw new InvalidOperationException("The golden fixture does not expose a Workbook entry in its first directory sector.");
    }

    private static void WriteProbeFatEntry(byte[] probe, int fatEntryIndex, uint value)
    {
        const int entriesPerSector = 128;
        var difatSlot = fatEntryIndex / entriesPerSector;
        var fatSector = BinaryPrimitives.ReadUInt32LittleEndian(probe.AsSpan(76 + (difatSlot * 4), 4));
        Assert.NotEqual(0xFFFFFFFFu, fatSector);
        var offset = 512 + ((int)fatSector * 512) + ((fatEntryIndex % entriesPerSector) * 4);
        BinaryPrimitives.WriteUInt32LittleEndian(probe.AsSpan(offset, 4), value);
    }

    private static int CountByteSequence(byte[] bytes, byte[] sequence)
    {
        var count = 0;
        for (var offset = 0; offset + sequence.Length <= bytes.Length; offset++)
        {
            if (bytes.AsSpan(offset, sequence.Length).SequenceEqual(sequence))
            {
                count++;
            }
        }

        return count;
    }

    private static byte[] CreateDifatAmplificationProbe()
    {
        var probe = new byte[4608];
        probe[0] = 0xD0;
        probe[1] = 0xCF;
        probe[2] = 0x11;
        probe[3] = 0xE0;
        probe[4] = 0xA1;
        probe[5] = 0xB1;
        probe[6] = 0x1A;
        probe[7] = 0xE1;
        BinaryPrimitives.WriteUInt16LittleEndian(probe.AsSpan(24, 2), 0x003E);
        BinaryPrimitives.WriteUInt16LittleEndian(probe.AsSpan(26, 2), 0x0004);
        BinaryPrimitives.WriteUInt16LittleEndian(probe.AsSpan(28, 2), 0xFFFE);
        BinaryPrimitives.WriteUInt16LittleEndian(probe.AsSpan(30, 2), 12);
        BinaryPrimitives.WriteUInt16LittleEndian(probe.AsSpan(32, 2), 6);
        BinaryPrimitives.WriteUInt32LittleEndian(probe.AsSpan(44, 4), uint.MaxValue);
        BinaryPrimitives.WriteUInt32LittleEndian(probe.AsSpan(48, 4), 0);
        BinaryPrimitives.WriteUInt32LittleEndian(probe.AsSpan(56, 4), 4096);
        BinaryPrimitives.WriteUInt32LittleEndian(probe.AsSpan(60, 4), 0);
        BinaryPrimitives.WriteUInt32LittleEndian(probe.AsSpan(64, 4), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(probe.AsSpan(68, 4), 0);
        BinaryPrimitives.WriteUInt32LittleEndian(probe.AsSpan(72, 4), 1024);
        for (var index = 0; index < 109; index++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(probe.AsSpan(76 + (index * 4), 4), 0);
        }

        return probe;
    }

    [Fact]
    public async Task CachedValueFormula_IsRejectedDespiteCellwiseIdenticalValues()
    {
        // Explicit non-vacuity proof of the record-level scan: the cached-ISIN formula fixture
        // carries the byte-correct Apple ISIN as its cached result — value-level reading alone
        // could never reject it. The rejection must therefore come from the FORMULA record scan,
        // and its error message names the formula evidence.
        var (adapter, _) = CreateAdapter();
        var gateway = CountingEgressGateway.ReturningFixture(AdapterFixture.FormulaCachedIsinFile);

        var exception = await Assert.ThrowsAsync<AdapterException>(() => adapter.RetrieveAndNormalizeAsync(HsbcHoldingsAdapter.VerificationIsin, gateway));
        Assert.Equal("invalid-format", exception.ErrorCode);
        Assert.Contains("formula", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task TypeCorruptedIsinCell_DoesNotSilentlyDropTheIsin()
    {
        // The exact acceptance-probe mutation: numerically typed first ISIN cell. Before the
        // hardening this row was imported with Isin silently set to null; now the whole file
        // must be rejected controlled — no partial truth, no silent data loss.
        var (adapter, _) = CreateAdapter();
        var gateway = CountingEgressGateway.ReturningFixture(AdapterFixture.NumericIsinFile);

        var exception = await Assert.ThrowsAsync<AdapterException>(() => adapter.RetrieveAndNormalizeAsync(HsbcHoldingsAdapter.VerificationIsin, gateway));
        Assert.Equal("invalid-format", exception.ErrorCode);
        Assert.Contains("ISIN", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GoldenFixture_StillImportsWithEmptyIsinAndCountryRowsIntact()
    {
        // Non-vacuity anchor of the type matrix: legitimately empty optional cells (cash and
        // settlement rows without ISIN/country) remain null and import fine — the hardening
        // must not over-reject the verified original.
        var (adapter, _) = CreateAdapter();
        var gateway = CountingEgressGateway.ReturningFixture(AdapterFixture.GoldenFile);

        var snapshot = await adapter.RetrieveAndNormalizeAsync(HsbcHoldingsAdapter.VerificationIsin, gateway);

        Assert.Equal(1290, snapshot.Positions.Count);
        Assert.Equal(105, snapshot.Positions.Count(position => position.Isin is null));
        Assert.Equal(100, snapshot.Positions.Count(position => position.Country is null));
        Assert.All(snapshot.Positions, position =>
        {
            Assert.NotNull(position.Name);
            Assert.NotNull(position.Currency);
        });
    }
}
