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

    /// <summary>
    /// Final-round probe: the executable HTTP client hides in a helper type in
    /// Fondslupe.Web.Infrastructure, outside the adapter namespace. The scan must find it through
    /// the assembly-wide pass itself, not through a single-type adapter-scope convenience scan.
    /// </summary>
    [Fact]
    public void AssemblyWideScan_DetectsHttpHelperOutsideAdapterNamespace()
    {
        var violations = AssemblyWideProbeViolations();
        Assert.Contains(violations, violation =>
            violation.Contains("AssemblyWideHttpHelperProbe", StringComparison.Ordinal)
            && violation.Contains("System.Net", StringComparison.Ordinal));
    }

    /// <summary>Final-round probe: NativeLibrary.TryLoad/GetExport is native loading without DllImport metadata.</summary>
    [Fact]
    public void AssemblyWideScan_DetectsNativeLibraryLoadingOutsideAdapterNamespace()
    {
        var violations = AssemblyWideProbeViolations();
        Assert.Contains(violations, violation =>
            violation.Contains("AssemblyWideNativeLibraryProbe", StringComparison.Ordinal)
            && violation.Contains("NativeLibrary", StringComparison.Ordinal));
    }

    /// <summary>
    /// Exact final-verification indirection probe: the compiled type reaches the gateway's
    /// private client with Type.GetField/FieldInfo.GetValue and invokes GetAsync through a
    /// compiled expression tree. It deliberately carries no direct System.Net metadata reference,
    /// so detection must come from the newly forbidden reflection/expression surface itself.
    /// </summary>
    [Fact]
    public void AssemblyWideScan_DetectsReflectionExpressionIndirectionWithoutAnySystemNetReference()
    {
        var violations = AssemblyWideProbeViolations();
        var probeViolations = violations.Where(violation => violation.Contains("AssemblyWideReflectionExpressionProbe", StringComparison.Ordinal)).ToArray();
        Assert.Contains(probeViolations, violation => violation.Contains("Type.GetField", StringComparison.Ordinal));
        Assert.Contains(probeViolations, violation => violation.Contains("FieldInfo.GetValue", StringComparison.Ordinal));
        Assert.Contains(probeViolations, violation => violation.Contains("Type.GetMethod", StringComparison.Ordinal));
        Assert.Contains(probeViolations, violation => violation.Contains("Type.GetProperty", StringComparison.Ordinal));
        Assert.Contains(probeViolations, violation => violation.Contains("PropertyInfo.GetValue", StringComparison.Ordinal));
        Assert.Contains(probeViolations, violation => violation.Contains("MethodInfo.Invoke", StringComparison.Ordinal) || violation.Contains("MethodBase.Invoke", StringComparison.Ordinal));
        Assert.Contains(probeViolations, violation => violation.Contains("expression-tree", StringComparison.OrdinalIgnoreCase) || violation.Contains("Expression.Call", StringComparison.Ordinal));
        Assert.Contains(probeViolations, violation => violation.Contains("Compile", StringComparison.Ordinal));
        Assert.DoesNotContain(probeViolations, violation => violation.Contains("System.Net", StringComparison.Ordinal));
    }

    /// <summary>Unsafe memory reinterpretation and Marshal indirection are detected even without any network type reference.</summary>
    [Fact]
    public void AssemblyWideScan_DetectsUnsafeAndMarshalIndirectionWithoutAnySystemNetReference()
    {
        var violations = AssemblyWideProbeViolations();
        var probeViolations = violations.Where(violation => violation.Contains("AssemblyWideUnsafeMarshalProbe", StringComparison.Ordinal)).ToArray();
        Assert.Contains(probeViolations, violation => violation.Contains("Unsafe", StringComparison.Ordinal));
        Assert.Contains(probeViolations, violation => violation.Contains("Marshal.AllocHGlobal", StringComparison.Ordinal) || violation.Contains("System.Runtime.InteropServices.Marshal", StringComparison.Ordinal));
        Assert.Contains(probeViolations, violation => violation.Contains("MemoryMarshal", StringComparison.Ordinal));
        Assert.Contains(probeViolations, violation => violation.Contains("GCHandle", StringComparison.Ordinal));
        Assert.DoesNotContain(probeViolations, violation => violation.Contains("System.Net", StringComparison.Ordinal));
    }

    /// <summary>Non-HTTP regression: Ping proves the scan does not depend on an enumerable denylist of client types.</summary>
    [Fact]
    public void AssemblyWideScan_DetectsNonHttpNetworkCapabilityOutsidePassiveInventory()
    {
        var violations = AssemblyWideProbeViolations();
        Assert.Contains(violations, violation =>
            violation.Contains("AssemblyWidePingProbe", StringComparison.Ordinal)
            && violation.Contains("System.Net.NetworkInformation.Ping", StringComparison.Ordinal));
    }

    /// <summary>Final-round probe: HttpClient exists only as a generic argument of an otherwise neutral shell.</summary>
    [Fact]
    public void AssemblyWideScan_DetectsNetworkTypeInsideGenericArgument()
    {
        var violations = AssemblyWideProbeViolations();
        Assert.Contains(violations, violation =>
            violation.Contains("AssemblyWideGenericInstantiationProbe", StringComparison.Ordinal)
            && violation.Contains("System.Net.Http.HttpClient", StringComparison.Ordinal));
    }

    /// <summary>Custom-attribute regression: a typeof() argument is metadata surface even when no executable IL references the type.</summary>
    [Fact]
    public void AssemblyWideScan_DetectsNetworkTypeInsideAttributeArgument()
    {
        var violations = AssemblyWideProbeViolations();
        Assert.Contains(violations, violation =>
            violation.Contains("AssemblyWideAttributeTypeProbe", StringComparison.Ordinal)
            && violation.Contains("System.Net.Http.HttpClient", StringComparison.Ordinal));
    }

    /// <summary>Direct single-type proof that generic arguments are part of the strict scan surface.</summary>
    [Fact]
    public void ScanSingleType_DetectsNetworkTypeInsideGenericArgument()
    {
        var violations = AdapterMetadataScan.ScanSingleType(
            TestAssemblyPath(),
            "Fondslupe.Web.Infrastructure.AssemblyWideGenericInstantiationProbe");
        Assert.Contains(violations, violation => violation.Contains("System.Net.Http.HttpClient", StringComparison.Ordinal));
    }

    private static IReadOnlyList<string> AssemblyWideProbeViolations()
        => AdapterMetadataScan.FindAssemblyWideViolations(
            TestAssemblyPath(),
            "Fondslupe.Web.Adapters.IIssuerEgressGateway",
            "Fondslupe.Web.Infrastructure.AssemblyWide");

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
