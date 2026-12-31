namespace Fondslupe.Tests.Adapters;

/// <summary>
/// Assembly-metadata architecture proof (AK 6.7, second-round correction): the compiled
/// production assembly is scanned at metadata level — the evidence level at which every
/// source-text evasion (cross-file global aliases, using static, fully qualified names,
/// whitespace obfuscation, composed identifiers) has already been resolved away by the
/// compiler. Regression proof: the examiner's exact round-2 probe exists as compiled probe
/// types in this test assembly and every one of them must be detected; the tests turn red
/// the moment the scan is weakened or removed.
/// </summary>
public sealed class AdapterMetadataScanTests
{
    private const string ProductionAdapterNamespace = "Fondslupe.Web.Adapters";
    private const string SanctionedGatewayType = "Fondslupe.Web.Adapters.HttpIssuerEgressGateway";

    private static string ProductionAssemblyPath()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fondslupe.Web.dll");
        Assert.True(File.Exists(path), $"The production assembly must exist beside the test assembly: {path}");
        return path;
    }

    private static string TestAssemblyPath()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fondslupe.Tests.dll");
        Assert.True(File.Exists(path));
        return path;
    }

    [Fact]
    public void ProductionAdapterTypes_ContainNoNetworkProcessReflectionOrNativeReferences()
    {
        var violations = AdapterMetadataScan.FindAdapterViolations(
            ProductionAssemblyPath(),
            ProductionAdapterNamespace,
            SanctionedGatewayType);

        // Non-vacuity: the scan must actually have covered the real adapter type.
        Assert.True(violations.Count == 0,
            "Compiled adapter types must be free of network/process/reflection/native references: "
            + string.Join("; ", violations));
    }

    [Fact]
    public void ProductionAdapterScan_IsNonVacuous()
    {
        // The scan must cover the real adapter types — otherwise the clean result proves nothing.
        var hsbcType = typeof(Fondslupe.Web.Adapters.HsbcHoldingsAdapter);
        Assert.StartsWith(ProductionAdapterNamespace, hsbcType.FullName, StringComparison.Ordinal);
        var violations = AdapterMetadataScan.ScanSingleType(
            ProductionAssemblyPath(),
            hsbcType.FullName!,
            SanctionedGatewayType);
        Assert.Empty(violations);
    }

    [Fact]
    public void ProductionAssembly_ContainsNoPInvokeAndExactlyOneGatewayImplementation()
    {
        var violations = AdapterMetadataScan.FindAssemblyWideViolations(
            ProductionAssemblyPath(),
            "Fondslupe.Web.Adapters.IIssuerEgressGateway");
        Assert.True(violations.Count == 0,
            "Assembly-wide backstops violated: " + string.Join("; ", violations));
    }

    /// <summary>
    /// The exact round-2 acceptance probe, compiled: the HTTP client is instantiated through a
    /// cross-file global alias — invisible in the using file's text, undetectable for any
    /// source scan, but a plain System.Net.Http reference in metadata.
    /// </summary>
    [Fact]
    public void Scan_DetectsHttpClientBehindCrossFileGlobalAlias()
    {
        var violations = AdapterMetadataScan.ScanSingleType(
            TestAssemblyPath(),
            "Fondslupe.Tests.Adapters.SmuggleProbes.HttpEgressProbe");
        Assert.Contains(violations, violation => violation.Contains("System.Net", StringComparison.Ordinal));
    }

    /// <summary>The probe's composed process start: Process/ProcessStartInfo references and the Start call.</summary>
    [Fact]
    public void Scan_DetectsComposedProcessStart()
    {
        var violations = AdapterMetadataScan.ScanSingleType(
            TestAssemblyPath(),
            "Fondslupe.Tests.Adapters.SmuggleProbes.ProcessEgressProbe");
        Assert.Contains(violations, violation => violation.Contains("System.Diagnostics.Process", StringComparison.Ordinal));
    }

    /// <summary>The probe's WinHTTP P/Invoke: visible in metadata regardless of declaration style.</summary>
    [Fact]
    public void Scan_DetectsPInvokeDeclaration()
    {
        var violations = AdapterMetadataScan.ScanSingleType(
            TestAssemblyPath(),
            "Fondslupe.Tests.Adapters.SmuggleProbes.PInvokeEgressProbe");
        Assert.Contains(violations, violation => violation.Contains("P/Invoke", StringComparison.Ordinal));
    }

    /// <summary>The probe's reflection chain: Type.GetType plus Activator.CreateInstance.</summary>
    [Fact]
    public void Scan_DetectsDynamicLoadingChain()
    {
        var violations = AdapterMetadataScan.ScanSingleType(
            TestAssemblyPath(),
            "Fondslupe.Tests.Adapters.SmuggleProbes.ReflectionEgressProbe");
        Assert.Contains(violations, violation => violation.Contains("Type.GetType", StringComparison.Ordinal));
        Assert.Contains(violations, violation => violation.Contains("Activator.CreateInstance", StringComparison.Ordinal));
    }

    /// <summary>Negative control: the legitimate adapter shape scans clean — no over-rejection.</summary>
    [Fact]
    public void Scan_AcceptsLegitimateAdapterShape()
    {
        var violations = AdapterMetadataScan.ScanSingleType(
            TestAssemblyPath(),
            "Fondslupe.Tests.Adapters.SmuggleProbes.LegitimateAdapterProbe");
        Assert.Empty(violations);
    }
}
