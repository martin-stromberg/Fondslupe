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
        // Coverlet temporarily injects a file-writing tracker type into the loaded production
        // DLL while coverage tests execute. The architecture proof must inspect the compiler
        // output instead, so the test project preserves it under this non-module file name.
        var path = Path.Combine(AppContext.BaseDirectory, "Fondslupe.Web.adapterscan");
        Assert.True(File.Exists(path), $"The uninstrumented production assembly scan artifact must exist beside the test assembly: {path}");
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
    /// Structural compiler-lowering invariant: the sanctioned network implementation must not
    /// lower network code into nested state machines or closures. Every nested type in the
    /// assembly is scanned, so reintroducing async/await or lambdas into the gateway turns the
    /// assembly-wide network proof red instead of silently inheriting the sanction.
    /// </summary>
    [Fact]
    public void ProductionGateway_ContainsNoNestedCompilerLoweringTypes()
    {
        using var assembly = Mono.Cecil.AssemblyDefinition.ReadAssembly(ProductionAssemblyPath());
        var gateway = assembly.MainModule.GetType("Fondslupe.Web.Adapters.HttpIssuerEgressGateway");
        Assert.NotNull(gateway);
        Assert.Empty(gateway.NestedTypes);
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

    /// <summary>
    /// Owner-decided final regression probe: XmlUrlResolver is HTTP-capable without carrying any
    /// System.Net reference. The old namespace denylist structurally could not see it; default-deny
    /// rejects it because System.Xml is not in the curated adapter API inventory.
    /// </summary>
    [Fact]
    public void Scan_DetectsXmlUrlResolverFrameworkFacadeWithoutSystemNetMetadata()
    {
        var violations = AdapterMetadataScan.ScanSingleType(
            TestAssemblyPath(),
            "Fondslupe.Web.Infrastructure.XmlFacadeEgressHelperProbe");
        Assert.Contains(violations, violation =>
            violation.Contains("System.Xml.XmlUrlResolver", StringComparison.Ordinal)
            && violation.Contains("non-positive-list", StringComparison.Ordinal));
        Assert.DoesNotContain(violations, violation => violation.Contains("System.Net", StringComparison.Ordinal));
    }

    /// <summary>The transitive hull follows own helper types across namespaces, closing the cross-namespace evasion.</summary>
    [Fact]
    public void Scan_FollowsTransitiveOwnHelperOutsideAdapterNamespace()
    {
        var violations = AdapterMetadataScan.ScanSingleType(
            TestAssemblyPath(),
            "Fondslupe.Tests.Adapters.SmuggleProbes.TransitiveXmlFacadeRootProbe");
        Assert.Contains(violations, violation =>
            violation.Contains("XmlFacadeEgressHelperProbe", StringComparison.Ordinal)
            && violation.Contains("System.Xml.XmlUrlResolver", StringComparison.Ordinal));
    }

    /// <summary>Root-selection regression: SPI implementation through a derived interface is still an adapter root, and its cross-namespace helper is scanned.</summary>
    [Fact]
    public void AdapterScan_RootsIndirectSpiImplementationsAndScansTheirTransitiveHull()
    {
        var violations = AdapterMetadataScan.FindAdapterViolations(
            TestAssemblyPath(),
            ProductionAdapterNamespace,
            SanctionedGatewayType);
        Assert.Contains(violations, violation =>
            violation.Contains("XmlFacadeEgressHelperProbe", StringComparison.Ordinal)
            && violation.Contains("System.Xml.XmlUrlResolver", StringComparison.Ordinal));
    }

    /// <summary>Member-level regression: Uri is positive as a passive value type, but non-inventory members are still rejected.</summary>
    [Fact]
    public void Scan_DetectsNonInventoryMemberOnMemberControlledPositiveType()
    {
        var violations = AdapterMetadataScan.ScanSingleType(
            TestAssemblyPath(),
            "Fondslupe.Tests.Adapters.SmuggleProbes.MemberControlledUriProbe");
        Assert.Contains(violations, violation =>
            violation.Contains("System.Uri.get_IsFile", StringComparison.Ordinal)
            && violation.Contains("-> System.Boolean", StringComparison.Ordinal)
            && violation.Contains("non-positive-list member", StringComparison.Ordinal));
    }

    /// <summary>
    /// Positive-list hygiene: the curated inventory is exact rather than a gradually widening bag of
    /// conveniences. Every entry must be observed either in the production adapter hull or in the
    /// legitimate gateway-only probe hull, and every observed external type must be curated.
    /// </summary>
    [Fact]
    public void PositiveInventory_IsExactForLegitimateAdapterHull()
    {
        var observed = AdapterMetadataScan.InventoryAdapterExternalTypes(ProductionAssemblyPath(), ProductionAdapterNamespace)
            .Concat(AdapterMetadataScan.InventorySingleTypeExternalTypes(
                TestAssemblyPath(),
                "Fondslupe.Tests.Adapters.SmuggleProbes.LegitimateAdapterProbe"))
            .ToHashSet(StringComparer.Ordinal);
        var curated = AdapterMetadataScan.PositiveExternalInventoryNames.ToHashSet(StringComparer.Ordinal);

        var configurationDependentEntries = AdapterMetadataScan.ConfigurationDependentPositiveInventoryNames.ToHashSet(StringComparer.Ordinal);
        var unusedCuratedEntries = curated
            .Except(observed)
            .Except(configurationDependentEntries)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();
        var uncataloguedObservedEntries = observed.Except(curated).OrderBy(name => name, StringComparer.Ordinal).ToArray();
        Assert.Empty(configurationDependentEntries.Except(curated));
        Assert.True(unusedCuratedEntries.Length == 0, "Unused positive-inventory entries: " + string.Join(", ", unusedCuratedEntries));
        Assert.True(uncataloguedObservedEntries.Length == 0, "Observed but uncatalogued external entries: " + string.Join(", ", uncataloguedObservedEntries));
    }

    /// <summary>Hybrid-granularity hygiene: every type marked member-controlled has an explicit member inventory, with no orphan inventory.</summary>
    [Fact]
    public void PositiveInventory_MemberControlledTypesMatchTheirMemberInventory()
    {
        Assert.Equal(
            AdapterMetadataScan.MemberControlledPositiveTypeNames,
            AdapterMetadataScan.PositiveControlledMemberTypeNames);
    }

    /// <summary>Round-6 CLR-signature regression: generic arity and return type are part of member evidence, not just name/parameters.</summary>
    [Fact]
    public void Scan_MemberSignatureEvidenceIncludesGenericArityAndReturnType()
    {
        var violations = AdapterMetadataScan.ScanSingleType(
            TestAssemblyPath(),
            "Fondslupe.Tests.Adapters.SmuggleProbes.GenericMemberSignatureProbe");

        Assert.Contains(violations, violation =>
            violation.Contains("System.Array.AsReadOnly`1", StringComparison.Ordinal)
            && violation.Contains(" -> ", StringComparison.Ordinal)
            && violation.Contains("non-positive-list member", StringComparison.Ordinal));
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

    /// <summary>
    /// Round-5 structural de-circularization: root recognition is asserted directly against
    /// compiled fixtures of every inheritance shape, independent of any hull/inventory logic.
    /// The generic base-class shape is the examiner's exact evasion — before the correction this
    /// test fails because the concrete derivative never becomes a root.
    /// </summary>
    [Fact]
    public void AdapterScan_RecognizesEveryConcreteRootShapeButNeverAbstractOrOpenGenericTypes()
    {
        var roots = AdapterMetadataScan.FindAdapterRoots(TestAssemblyPath(), ProductionAdapterNamespace);

        Assert.Contains("Fondslupe.Web.Adapters.DirectSpiXmlEgressShapeProbe", roots);
        Assert.Contains("Fondslupe.Web.Adapters.NonGenericDerivedXmlEgressShapeProbe", roots);
        Assert.Contains("Fondslupe.Web.Adapters.GenericBaseXmlEgressShapeProbe", roots);
        Assert.Contains("Fondslupe.Web.Adapters.GenericInterfaceXmlEgressShapeProbe", roots);
        Assert.Contains("Fondslupe.Web.Adapters.IndirectSpiXmlFacadeAdapterProbe", roots);

        Assert.Contains("Fondslupe.Web.Adapters.ExternalBaseRootProbe", roots);
        Assert.Contains("Fondslupe.Web.Adapters.ChainLevelARootProbe", roots);
        Assert.Contains("Fondslupe.Web.Adapters.DeepGenericChainRootProbe", roots);
        Assert.Contains("Fondslupe.Web.Adapters.GenericInterfaceChainRootProbe", roots);
        Assert.Contains("Fondslupe.Web.Adapters.MixedGenericRootProbe", roots);
        Assert.Contains("Fondslupe.Web.Adapters.NestedGenericBaseRootProbe", roots);
        Assert.Contains("Fondslupe.Web.Adapters.NonGenericInterfaceChainRootProbe", roots);
        Assert.Contains("Fondslupe.Web.Adapters.NonGenericIntermediateRootProbe", roots);

        // Negative shapes: abstract bases and open generic definitions are not instantiable and
        // must never pose as roots — their concrete derivatives carry them into the hull instead.
        Assert.DoesNotContain("Fondslupe.Web.Adapters.NonGenericBaseShapeProbe", roots);
        Assert.DoesNotContain("Fondslupe.Web.Adapters.GenericBaseShapeProbe`1", roots);
        Assert.DoesNotContain("Fondslupe.Web.Adapters.OpenGenericShapeProbe`1", roots);
    }

    /// <summary>
    /// The exact round-5 examiner probe as a compiled regression: a concrete adapter hidden behind
    /// a generic base-class instantiation, carrying XmlUrlResolver. Before the correction this test
    /// is red because the type never enters the hull — no violation can be reported for it.
    /// </summary>
    [Fact]
    public void AdapterScan_DetectsXmlEgressBehindGenericBaseClassInstantiation()
    {
        var violations = AdapterMetadataScan.FindAdapterViolations(
            TestAssemblyPath(),
            ProductionAdapterNamespace,
            SanctionedGatewayType);
        Assert.Contains(violations, violation =>
            violation.Contains("GenericBaseXmlEgressShapeProbe", StringComparison.Ordinal)
            && violation.Contains("System.Xml.XmlUrlResolver", StringComparison.Ordinal));
    }

    /// <summary>Root-shape coverage: every compiled payload shape is reached by the strict scan through its own root recognition.</summary>
    [Theory]
    [InlineData("DirectSpiXmlEgressShapeProbe")]
    [InlineData("NonGenericDerivedXmlEgressShapeProbe")]
    [InlineData("GenericBaseXmlEgressShapeProbe")]
    [InlineData("GenericInterfaceXmlEgressShapeProbe")]
    [InlineData("ExternalBaseRootProbe")]
    [InlineData("ChainLevelARootProbe")]
    [InlineData("DeepGenericChainRootProbe")]
    [InlineData("GenericInterfaceChainRootProbe")]
    [InlineData("MixedGenericRootProbe")]
    [InlineData("NestedGenericBaseRootProbe")]
    [InlineData("NonGenericInterfaceChainRootProbe")]
    [InlineData("NonGenericIntermediateRootProbe")]
    public void AdapterScan_ScansEveryRootShapePayload(string probeTypeName)
    {
        var violations = AdapterMetadataScan.FindAdapterViolations(
            TestAssemblyPath(),
            ProductionAdapterNamespace,
            SanctionedGatewayType);
        Assert.Contains(violations, violation =>
            violation.Contains(probeTypeName, StringComparison.Ordinal)
            && violation.Contains("System.Xml.XmlUrlResolver", StringComparison.Ordinal));
    }

    /// <summary>
    /// Round-6 structural nested-type regression: the examiner's exact hand-written nested type
    /// carries the freely forgeable CompilerGenerated attribute and its own HttpClient. The scan
    /// must scan the type content instead of trusting the attribute or inheriting any sanction.
    /// </summary>
    [Fact]
    public void Scan_DetectsHandwrittenNestedHttpClientBehindForgedCompilerGeneratedAttribute()
    {
        const string sanctionedProbeParent = "Fondslupe.Tests.Adapters.SmuggleProbes.NestedSanctionGatewayProbe";
        var violations = AdapterMetadataScan.ScanSingleType(
            TestAssemblyPath(),
            sanctionedProbeParent,
            sanctionedProbeParent);

        Assert.Contains(violations, violation =>
            violation.Contains("ForgedNestedVerificationProbe", StringComparison.Ordinal)
            && violation.Contains("System.Net", StringComparison.Ordinal));
    }

    /// <summary>
    /// Assembly-wide proof at the exact production gateway metadata name: even though the parent is
    /// the one sanctioned network location, a forged compiler-generated nested type is scanned and
    /// its independent HttpClient violates. This is the end-to-end form of the examiner injection.
    /// </summary>
    [Fact]
    public void AssemblyWideScan_DetectsNestedGatewayHttpClientBehindForgedCompilerGeneratedAttribute()
    {
        var violations = AdapterMetadataScan.FindAssemblyWideViolations(
            TestAssemblyPath(),
            "Fondslupe.Web.Adapters.IIssuerEgressGateway",
            "Fondslupe.Web.Adapters.HttpIssuerEgressGateway");

        Assert.Contains(violations, violation =>
            violation.Contains("HttpIssuerEgressGateway/ForgedNestedVerificationProbe", StringComparison.Ordinal)
            && violation.Contains("System.Net.Http.HttpClient", StringComparison.Ordinal));
    }

    /// <summary>Round-5 signature regression: the Stream overload of SHA256.HashData is not part of the reviewed in-memory subset.</summary>
    [Fact]
    public void Scan_DetectsSha256HashDataStreamOverload()
    {
        var violations = AdapterMetadataScan.ScanSingleType(
            TestAssemblyPath(),
            "Fondslupe.Tests.Adapters.SmuggleProbes.Sha256StreamOverloadProbe");
        Assert.Contains(violations, violation =>
            violation.Contains("SHA256.HashData(System.IO.Stream)", StringComparison.Ordinal)
            && violation.Contains("non-positive-list member", StringComparison.Ordinal));
    }

    /// <summary>Round-5 regression: fire-and-forget continuations are not passive async surface; only awaiter access is admitted on Task&lt;T&gt;.</summary>
    [Fact]
    public void Scan_DetectsTaskContinueWithFireAndForget()
    {
        var violations = AdapterMetadataScan.ScanSingleType(
            TestAssemblyPath(),
            "Fondslupe.Tests.Adapters.SmuggleProbes.TaskContinuationProbe");
        Assert.Contains(violations, violation =>
            violation.Contains("ContinueWith", StringComparison.Ordinal)
            && violation.Contains("non-positive-list member", StringComparison.Ordinal));
    }

    /// <summary>Round-5 regression: process-global encoding registration is composition-root power, never adapter surface.</summary>
    [Fact]
    public void Scan_DetectsEncodingRegisterProviderProcessGlobalHook()
    {
        var violations = AdapterMetadataScan.ScanSingleType(
            TestAssemblyPath(),
            "Fondslupe.Tests.Adapters.SmuggleProbes.EncodingRegisterProviderProbe");
        Assert.Contains(violations, violation =>
            violation.Contains("RegisterProvider", StringComparison.Ordinal));
    }

    /// <summary>Round-5 regression: retyping the shared gateway into IDisposable ownership is forbidden even though IDisposable itself stays positive for parsing resources.</summary>
    [Fact]
    public void Scan_DetectsCastToIDisposableGatewayDisposal()
    {
        var violations = AdapterMetadataScan.ScanSingleType(
            TestAssemblyPath(),
            "Fondslupe.Tests.Adapters.SmuggleProbes.GatewayDisposableCastProbe");
        Assert.Contains(violations, violation => violation.Contains("cast to System.IDisposable", StringComparison.Ordinal));
    }

    /// <summary>
    /// End-round fail-closed regression: scan resolution must not depend on the harness working
    /// directory and must never skip unresolvable inheritance edges silently. Scanned beside its
    /// complete dependency closure, the copied artifact scans exactly like the original — in
    /// particular the external-base root is recognized through directory-of-assembly resolution.
    /// </summary>
    [Fact]
    public void Scan_ResolvesExternalInheritanceFromScannedAssemblyDirectory()
    {
        var isolatedDirectory = CreateIsolatedScanCopy(excludeFileName: null);
        try
        {
            var roots = AdapterMetadataScan.FindAdapterRoots(
                Path.Combine(isolatedDirectory, "Fondslupe.Tests.dll"),
                ProductionAdapterNamespace);
            Assert.Contains("Fondslupe.Web.Adapters.ExternalBaseRootProbe", roots);
        }
        finally
        {
            Directory.Delete(isolatedDirectory, recursive: true);
        }
    }

    /// <summary>
    /// Fail-closed regression: the same copy without the external SPI-base fixture leaves the
    /// inheritance chain of ExternalBaseRootProbe unresolvable — exactly the independent
    /// end-round harness situation. The scan must stop with a clear error naming the
    /// unresolvable reference — a silently truncated chain used to make external adapter bases
    /// invisible depending on the harness working directory.
    /// </summary>
    [Fact]
    public void Scan_FailsClosedWithClearErrorWhenInheritanceDependencyIsUnresolvable()
    {
        var isolatedDirectory = CreateIsolatedScanCopy(excludeFileName: "Fondslupe.ExternalSpiBaseFixture.dll");
        try
        {
            var exception = Assert.Throws<AdapterMetadataScan.AdapterScanResolutionException>(
                () => AdapterMetadataScan.FindAdapterRoots(
                    Path.Combine(isolatedDirectory, "Fondslupe.Tests.dll"),
                    ProductionAdapterNamespace));
            Assert.Contains("Fail-closed scan error", exception.Message, StringComparison.Ordinal);
            Assert.Contains("ExternalSpiBaseFixture", exception.Message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(isolatedDirectory, recursive: true);
        }
    }

    private static string CreateIsolatedScanCopy(string? excludeFileName)
    {
        var isolatedDirectory = Path.Combine(Path.GetTempPath(), "fondslupe-scan-isolated-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(isolatedDirectory);
        foreach (var sourcePath in Directory.EnumerateFiles(AppContext.BaseDirectory, "*.dll"))
        {
            var fileName = Path.GetFileName(sourcePath);
            if (string.Equals(fileName, excludeFileName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            File.Copy(sourcePath, Path.Combine(isolatedDirectory, fileName));
        }

        return isolatedDirectory;
    }
}
