using Mono.Cecil;
using Mono.Cecil.Cil;

namespace Fondslupe.Tests.Adapters;

/// <summary>
/// Assembly-metadata egress scan — the primary evidence of AK 6.7. Unlike any source-text scan
/// this operates on the compiled assembly, where every source-level indirection is already
/// resolved by the compiler: global or local aliases, using-static imports, fully qualified
/// names, whitespace obfuscation and cross-file declarations all compile to the exact same
/// metadata references, so none of them can hide a forbidden API. The scan walks every type
/// (including compiler-generated nested types for lambdas, closures and state machines), generic
/// arguments and constraints, base types, interfaces, attributes including typeof() arguments,
/// properties, events, fields, method signatures, local variables and every IL instruction.
/// Native interop is inspected both as P/Invoke method metadata and as the managed
/// <c>NativeLibrary</c> loading surface.
/// </summary>
internal static class AdapterMetadataScan
{
    /// <summary>
    /// Fail-closed scan error: an inheritance-chain reference of the scanned artifact could not
    /// be resolved to its defining assembly. The scan can neither prove nor exclude SPI
    /// implementation through that chain, so an unresolvable reference is a scan ERROR with a
    /// clear message — never a silently skipped edge (independent end-round finding: resolution
    /// used to depend on the harness working directory and fail silently). Resolution is
    /// deliberate and hermetic: framework references resolve from the running runtime's shared
    /// frameworks, everything else must sit beside the scanned assembly.
    /// </summary>
    public sealed class AdapterScanResolutionException : InvalidOperationException
    {
        public AdapterScanResolutionException(string message, Exception? innerException = null)
            : base(message, innerException)
        {
        }
    }

    private const string ProductionGatewayType = "Fondslupe.Web.Adapters.HttpIssuerEgressGateway";
    private const string ProductionGatewayProxyType = "Fondslupe.Web.Adapters.IssuerEgressGatewayProxy";

    // Least-privilege positive lists of the final-round assembly inventory. Being sanctioned is
    // surface-specific: the gateway may touch System.Net.Http, the composition root may wire the
    // concrete gateway, and only the inventoried update-boundary types may reference the updater
    // library whose implementation performs release downloads outside this assembly. None of
    // these permissions transfers to newly added helper types.
    private static readonly string[] NetworkEgressSanctionedTypes =
    {
        ProductionGatewayType,
    };

    // Positive inventory of passive network value references outside the gateway. Anything else
    // in System.Net* is treated as potential egress capability instead of relying on an always
    // incomplete denylist of currently known client types (for example Ping or future APIs).
    private static readonly string[] PassiveNetworkValueTypes =
    {
        "System.Net.IPAddress",
        "System.Net.Sockets.AddressFamily",
    };

    private static readonly string[] ConcreteGatewayReferenceSanctionedTypes =
    {
        "Program",
        ProductionGatewayType,
    };

    private static readonly string[] UpdaterBoundarySanctionedTypes =
    {
        "Program",
        "Fondslupe.Web.Updating.RollbackAwareUpdateScriptGenerator",
        "Fondslupe.Web.Updating.UpdateInstallationReconciler",
        "Fondslupe.Web.Updating.UpdateOrchestrationService",
    };

    /// <summary>One deliberately reviewed external API type in the adapter positive inventory.</summary>
    private sealed record PositiveTypeSurface(string FullName, string Reason, bool MemberControlled = false);

    // Owner-decided default-deny inventory for adapter-reachable code. Every entry is a reviewed
    // type surface; entries marked member-controlled additionally admit only the explicitly named
    // members below. The comments are the review rationale, not decorative documentation. Deliberately
    // absent: System.Xml*, System.Net*, configuration/environment/file-path/process/serialization
    // types and every other framework facade that is unnecessary for parsing the verified workbook.
    private static readonly PositiveTypeSurface[] PositiveExternalTypes =
    {
        new("System.Void", "method-return metadata required by compiled constructors and void methods"),
        new("System.Object", "CLR object root required by every compiled type"),
        new("System.String", "immutable textual source and normalized model data"),
        new("System.Char", "character-wise ISIN and binary/text validation"),
        new("System.Boolean", "primitive control-flow and result value"),
        new("System.Byte", "raw workbook bytes"),
        new("System.UInt16", "unsigned BIFF/OLE record fields"),
        new("System.Int32", "primitive indexes, counts and status codes"),
        new("System.UInt32", "unsigned OLE sector/FAT fields"),
        new("System.Int64", "bounded stream sizes and byte counts"),
        new("System.UInt64", "unsigned 64-bit CFB size evidence"),
        new("System.Double", "Excel serial dates and numeric weighting cells"),
        new("System.Decimal", "normalized position weight precision"),
        new("System.DateTime", "Excel OA-date materialization before normalization"),
        new("System.DateTimeOffset", "retrieval timestamp in the normalized snapshot"),
        new("System.DateOnly", "issuer reference date in the normalized snapshot"),
        new("System.Array", "array utilities for bounded binary parsing", MemberControlled: true),
        new("System.Type", "compile-time typeof/token identity used by records and diagnostics; reflection methods remain separately forbidden", MemberControlled: true),
        new("System.ValueType", "base type of primitive values"),
        new("System.Exception", "controlled exception base surface"),
        new("System.ArgumentException", "validated value failure in immutable model helpers"),
        new("System.ArgumentNullException", "null guards at adapter boundaries"),
        new("System.InvalidOperationException", "controlled invalid-state failure"),
        new("System.OperationCanceledException", "cooperative cancellation propagation"),
        new("System.StringComparison", "explicit ordinal comparison policy"),
        new("System.Uri", "passive URL value handed to the egress gateway; no resolution or download capability", MemberControlled: true),
        new("System.Convert", "hex rendering of the already-computed response hash", MemberControlled: true),
        new("System.MemoryExtensions", "span-based binary comparisons without unsafe reinterpretation"),
        new("System.TimeProvider", "testable clock abstraction", MemberControlled: true),
        new("System.IDisposable", "deterministic disposal of in-memory parsing resources"),
        new("System.IEquatable`1", "compiler-generated record equality contract"),
        new("System.Collections.Generic.List`1", "bounded in-memory positions and sector lists"),
        new("System.Collections.Generic.HashSet`1", "cycle and duplicate detection in bounded OLE tables"),
        new("System.Collections.Generic.IEnumerable`1", "LINQ/enumeration abstraction"),
        new("System.Collections.Generic.IEnumerator`1", "enumeration implementation surface"),
        new("System.Collections.Generic.IReadOnlyList`1", "immutable adapter result position collection"),
        new("System.Collections.Generic.EqualityComparer`1", "compiler-generated record equality implementation"),
        new("System.Collections.IEnumerator", "non-generic enumerator interface surface"),
        new("System.Linq.Enumerable", "local in-memory LINQ over already materialized parsing data"),
        new("System.IO.Stream", "in-memory workbook stream abstraction only; adapter code never opens files or sockets"),
        new("System.IO.MemoryStream", "bounded in-memory byte assembly for OLE chain decoding", MemberControlled: true),
        new("System.Buffers.Binary.BinaryPrimitives", "explicit little-endian OLE/BIFF integer decoding", MemberControlled: true),
        new("System.Text.Encoding", "bounded legacy workbook text decoding; provider registration is a process-global hook done by the composition root, never by the adapter", MemberControlled: true),
        new("System.Text.StringBuilder", "efficient local diagnostic/text assembly"),
        new("System.Globalization.CultureInfo", "invariant formatting/parsing culture", MemberControlled: true),
        new("System.Security.Cryptography.SHA256", "content hash of the gateway-delivered bytes", MemberControlled: true),
        new("System.Threading.CancellationToken", "cooperative cancellation passed through the gateway call"),
        new("System.Threading.Tasks.Task`1", "asynchronous adapter SPI result surface; member-controlled because fire-and-forget continuations are not passive parsing surface", MemberControlled: true),
        new("System.Runtime.CompilerServices.AsyncTaskMethodBuilder`1", "compiler-generated async state-machine infrastructure"),
        new("System.Runtime.CompilerServices.IAsyncStateMachine", "compiler-generated async state-machine infrastructure"),
        new("System.Runtime.CompilerServices.TaskAwaiter`1", "compiler-generated await infrastructure"),
        new("System.Runtime.CompilerServices.ConfiguredTaskAwaitable`1", "compiler-generated ConfigureAwait infrastructure"),
        new("System.Runtime.CompilerServices.ConfiguredTaskAwaitable`1/ConfiguredTaskAwaiter", "compiler-generated ConfigureAwait infrastructure"),
        new("System.Runtime.CompilerServices.CompilerGeneratedAttribute", "compiler-generated closure/state-machine metadata"),
        new("System.Runtime.CompilerServices.NullableAttribute", "nullable annotation metadata"),
        new("System.Runtime.CompilerServices.NullableContextAttribute", "nullable annotation metadata"),
        new("System.Runtime.CompilerServices.IsExternalInit", "compiler modreq marker for init-only record/model properties"),
        new("System.Diagnostics.DebuggerHiddenAttribute", "compiler debugging metadata"),
        new("System.Diagnostics.DebuggerBrowsableAttribute", "compiler-generated backing-field debugging annotation"),
        new("System.Diagnostics.DebuggerBrowsableState", "compiler-generated backing-field debugging annotation value"),
        new("System.Data.IDataReader", "passive tabular reader interface inherited by ExcelDataReader"),
        new("System.Data.IDataRecord", "passive row-value reader interface inherited by ExcelDataReader"),
        new("ExcelDataReader.IExcelDataReader", "reviewed workbook reader API surface"),
        new("ExcelDataReader.ExcelReaderFactory", "single reviewed factory entry point for the prevalidated in-memory BIFF stream", MemberControlled: true),
        new("ExcelDataReader.ExcelReaderConfiguration", "passive optional-configuration type present in the reviewed factory signature"),
        new("ExcelDataReader.CellError", "error-cell evidence surfaced by the reader; never interpreted as data"),
        new("System.Func`2", "compiler-generated local lambda delegates over in-memory data"),
        new("System.IFormatProvider", "invariant-culture formatting interface"),
        new("System.IntPtr", "compiler delegate-construction metadata for cached local lambdas; native loading remains separately forbidden"),
        new("System.Linq.IOrderedEnumerable`1", "ordered in-memory LINQ result surface"),
        new("System.Nullable`1", "optional value metadata in parsing/control-flow signatures"),
        new("System.ParamArrayAttribute", "metadata of framework params-parameter signatures"),
        new("System.ReadOnlySpan`1", "read-only span decoding surface"),
        new("System.Span`1", "mutable span decoding surface over caller-owned in-memory arrays"),
        new("System.Reflection.MemberInfo", "passive base surface behind Type.Name diagnostics; member lookup/invocation remains separately forbidden", MemberControlled: true),
        new("System.Runtime.CompilerServices.AsyncStateMachineAttribute", "compiler async metadata"),
        new("System.Runtime.CompilerServices.DefaultInterpolatedStringHandler", "compiler-generated bounded diagnostic string interpolation"),
        new("System.Runtime.CompilerServices.RuntimeHelpers", "compiler-generated static array initialization", MemberControlled: true),
        new("System.RuntimeFieldHandle", "compiler ldtoken metadata for static bytes and typeof surface"),
        new("System.RuntimeTypeHandle", "compiler typeof metadata surface"),
        new("System.Collections.Generic.List`1/Enumerator", "compiler foreach enumerator struct over in-memory lists"),
        new("System.Diagnostics.DebuggerStepThroughAttribute", "compiler debugging metadata"),
        // Production-contract entries are internal when the production assembly itself is scanned.
        // They are listed here so compiled single-type probes in the test assembly can use the same
        // gateway-only adapter shape without treating the test/producer assembly boundary as a loophole.
        new("Fondslupe.Web.Adapters.IIssuerEgressGateway", "gateway-only egress contract boundary"),
        new("Fondslupe.Web.Adapters.IssuerEgressResponse", "passive gateway response value"),
    };

    private static readonly HashSet<string> PositiveExternalTypeNames = new(
        PositiveExternalTypes.Select(surface => surface.FullName),
        StringComparer.Ordinal);

    internal static IReadOnlyList<string> PositiveExternalInventoryNames
        => PositiveExternalTypes.Select(surface => surface.FullName).OrderBy(name => name, StringComparer.Ordinal).ToArray();

    // These compiler-generated debugging annotations are part of the positive union inventory, but
    // the C# compiler emits them only in Debug metadata. They are the single explicit configuration
    // delta; every other positive entry must be observed in whichever configuration is under test.
    private static readonly HashSet<string> ConfigurationDependentPositiveTypeNames = new(StringComparer.Ordinal)
    {
        "System.Diagnostics.DebuggerBrowsableAttribute",
        "System.Diagnostics.DebuggerBrowsableState",
        "System.Diagnostics.DebuggerStepThroughAttribute",
    };

    internal static IReadOnlyList<string> ConfigurationDependentPositiveInventoryNames
        => ConfigurationDependentPositiveTypeNames.OrderBy(name => name, StringComparer.Ordinal).ToArray();

    internal static IReadOnlyList<string> MemberControlledPositiveTypeNames
        => PositiveExternalTypes.Where(surface => surface.MemberControlled).Select(surface => surface.FullName).OrderBy(name => name, StringComparer.Ordinal).ToArray();

    internal static IReadOnlyList<string> PositiveControlledMemberTypeNames
        => PositiveControlledMembers.Keys.OrderBy(name => name, StringComparer.Ordinal).ToArray();

    // Member control is SIGNATURE-based, not name-based: a member key is the member name followed
    // by the exact parameter type list. Name-only control silently widened every curated entry to
    // all same-named overloads — including SHA256.HashData(Stream), which turned the in-memory
    // hashing review rationale into a general stream-IO facade (examiner finding, round 5). The
    // signature keys below are the exact reviewed overloads; anything else on these types violates.
    private static readonly IReadOnlyDictionary<string, HashSet<string>> PositiveControlledMembers =
        new Dictionary<string, HashSet<string>>(StringComparer.Ordinal)
        {
            ["System.Array"] = new(StringComparer.Ordinal) { "Empty`1() -> !!0[]", "Resize`1(!!0[]&,System.Int32) -> System.Void" },
            ["System.Type"] = new(StringComparer.Ordinal)
            {
                "GetTypeFromHandle(System.RuntimeTypeHandle) -> System.Type",
                "op_Equality(System.Type,System.Type) -> System.Boolean",
                "op_Inequality(System.Type,System.Type) -> System.Boolean",
            },
            ["System.Reflection.MemberInfo"] = new(StringComparer.Ordinal) { "get_Name() -> System.String" },
            ["System.Uri"] = new(StringComparer.Ordinal) { ".ctor(System.String) -> System.Void", "get_AbsoluteUri() -> System.String" },
            ["System.Convert"] = new(StringComparer.Ordinal) { "ToHexString(System.Byte[]) -> System.String" },
            ["System.TimeProvider"] = new(StringComparer.Ordinal) { ".ctor() -> System.Void", "GetUtcNow() -> System.DateTimeOffset" },
            ["System.IO.MemoryStream"] = new(StringComparer.Ordinal)
            {
                ".ctor() -> System.Void",
                ".ctor(System.Byte[],System.Boolean) -> System.Void",
                "Write(System.Byte[],System.Int32,System.Int32) -> System.Void",
                "Write(System.ReadOnlySpan`1<System.Byte>) -> System.Void",
                "ToArray() -> System.Byte[]",
                "get_Length() -> System.Int64",
            },
            ["System.Buffers.Binary.BinaryPrimitives"] = new(StringComparer.Ordinal)
            {
                "ReadUInt16LittleEndian(System.ReadOnlySpan`1<System.Byte>) -> System.UInt16",
                "ReadUInt32LittleEndian(System.ReadOnlySpan`1<System.Byte>) -> System.UInt32",
                "ReadUInt64LittleEndian(System.ReadOnlySpan`1<System.Byte>) -> System.UInt64",
            },
            // Encoding registration is a process-global mutation hook and therefore NOT part of the
            // adapter surface: the code-page provider is registered once by the composition root
            // (Program) and by the test harness, never by parsing code. GetString is admitted only
            // in its bounded managed-array overload; the pointer overload remains excluded even if
            // unsafe compilation were ever enabled.
            ["System.Text.Encoding"] = new(StringComparer.Ordinal) { "get_Unicode() -> System.Text.Encoding", "GetString(System.Byte[],System.Int32,System.Int32) -> System.String" },
            ["System.Globalization.CultureInfo"] = new(StringComparer.Ordinal) { "get_InvariantCulture() -> System.Globalization.CultureInfo" },
            // HashData is admitted only for already-materialized in-memory bytes. The Stream
            // overload is deliberately excluded: the adapter never legitimately hashes a stream —
            // the workbook is fully bounded in memory before parsing — and a stream-consuming hash
            // API is an IO facade whose safety depends entirely on the delivered object.
            ["System.Security.Cryptography.SHA256"] = new(StringComparer.Ordinal) { "HashData(System.Byte[]) -> System.Byte[]" },
            ["System.Runtime.CompilerServices.RuntimeHelpers"] = new(StringComparer.Ordinal)
            {
                "InitializeArray(System.Array,System.RuntimeFieldHandle) -> System.Void",
                "EnsureSufficientExecutionStack() -> System.Void",
            },
            // Task`1 is the async SPI result surface, but it is not a passive type: ContinueWith
            // continuations compile fire-and-forget execution that never surfaces in the awaited
            // SPI contract. Only the compiler-required awaiter access is admitted.
            ["System.Threading.Tasks.Task`1"] = new(StringComparer.Ordinal) { "GetAwaiter() -> System.Runtime.CompilerServices.TaskAwaiter`1<!0>", "ConfigureAwait(System.Boolean) -> System.Runtime.CompilerServices.ConfiguredTaskAwaitable`1<!0>" },
            ["ExcelDataReader.ExcelReaderFactory"] = new(StringComparer.Ordinal)
            {
                "CreateBinaryReader(System.IO.Stream) -> ExcelDataReader.IExcelDataReader",
                "CreateBinaryReader(System.IO.Stream,ExcelDataReader.ExcelReaderConfiguration) -> ExcelDataReader.IExcelDataReader",
            },
        };

    private enum ScanMode
    {
        AdapterStrict,
        AssemblyWide,
    }

    /// <summary>
    /// Scans one compiled assembly with the owner-decided default-deny adapter boundary. The roots
    /// are the concrete implementations of the adapter SPI in <paramref name="adapterNamespacePrefix"/>;
    /// from there every production-assembly type reachable through any metadata reference is part of
    /// the transitive hull, including compiler-generated closures and state machines and helper types
    /// outside the adapter namespace. Every external framework/library reference in that hull must be
    /// in the curated positive inventory; everything else is forbidden even when it carries no
    /// System.Net metadata (the XmlUrlResolver lesson). The gateway implementation is deliberately
    /// outside this hull because adapters reference only its interface.
    /// </summary>
    public static IReadOnlyList<string> FindAdapterViolations(
        string assemblyPath,
        string adapterNamespacePrefix,
        params string[] sanctionedTypeFullNames)
    {
        using var scanTarget = ReadAssemblyHermetically(assemblyPath);
        var assembly = scanTarget.Assembly;
        var violations = new SortedSet<string>(StringComparer.Ordinal);
        var adapterSpiName = adapterNamespacePrefix + ".IIssuerHoldingsAdapter";
        var ownTypes = EnumerateAllTypes(assembly.MainModule.Types).ToDictionary(type => type.FullName, StringComparer.Ordinal);
        var roots = SelectAdapterRoots(ownTypes.Values, adapterSpiName, assembly.MainModule, ownTypes).ToArray();
        if (roots.Length == 0)
        {
            violations.Add($"No concrete implementation of adapter SPI {adapterSpiName} was found; a vacuous positive scan proves nothing.");
            return violations.ToArray();
        }

        foreach (var type in BuildTransitiveHull(assembly.MainModule, roots))
        {
            if (IsSanctioned(type, sanctionedTypeFullNames))
            {
                continue;
            }

            foreach (var violation in ScanType(type, sanctionedTypeFullNames, ScanMode.AdapterStrict))
            {
                violations.Add($"{type.FullName}: {violation}");
            }
        }

        return violations.ToArray();
    }

    /// <summary>
    /// Assembly-wide backstops, independent of any namespace discipline. Every System.Net*
    /// reference is forbidden outside the single sanctioned gateway except the explicitly
    /// inventoried passive IPAddress/AddressFamily value surface used for loopback/CIDR
    /// validation. This positive-list direction avoids silently missing a client type omitted
    /// from a denylist. Native library loading, process starts and dynamic loading are forbidden
    /// in the whole production assembly; the external updater library is confined to the
    /// explicitly inventoried update boundary; and exactly one implementation of the egress
    /// gateway interface may exist.
    /// </summary>
    public static IReadOnlyList<string> FindAssemblyWideViolations(
        string assemblyPath,
        string gatewayInterfaceFullName,
        string? scannedTypePrefix = null)
    {
        using var scanTarget = ReadAssemblyHermetically(assemblyPath);
        var assembly = scanTarget.Assembly;
        var violations = new List<string>();
        var gatewayImplementations = new List<string>();

        foreach (var type in EnumerateAllTypes(assembly.MainModule.Types))
        {
            if (!type.IsInterface && type.Interfaces.Any(face => face.InterfaceType.FullName == gatewayInterfaceFullName))
            {
                gatewayImplementations.Add(type.FullName);
            }

            if (scannedTypePrefix is not null && !type.FullName.StartsWith(scannedTypePrefix, StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var method in type.Methods)
            {
                if (method.IsPInvokeImpl)
                {
                    violations.Add($"{type.FullName}.{method.Name}: P/Invoke declaration in the production assembly");
                }
            }

            foreach (var violation in ScanType(type, Array.Empty<string>(), ScanMode.AssemblyWide))
            {
                violations.Add($"{type.FullName}: {violation}");
            }
        }

        if (scannedTypePrefix is null)
        {
            var expectedGatewayBoundary = new[] { ProductionGatewayType, ProductionGatewayProxyType };
            var actualGatewayBoundary = gatewayImplementations.OrderBy(name => name, StringComparer.Ordinal).ToArray();
            if (!actualGatewayBoundary.SequenceEqual(expectedGatewayBoundary.OrderBy(name => name, StringComparer.Ordinal)))
            {
                violations.Add(
                    $"Expected the egress gateway boundary to consist exactly of the network implementation {ProductionGatewayType} and its non-disposable adapter-facing proxy {ProductionGatewayProxyType}; found {gatewayImplementations.Count}: {string.Join(", ", gatewayImplementations)}");
            }
        }

        return violations;
    }

    /// <summary>Detects whether one compiled probe type and its transitive own-assembly hull violate the strict adapter boundary.</summary>
    public static IReadOnlyList<string> ScanSingleType(string assemblyPath, string typeFullName, params string[] sanctionedTypeFullNames)
    {
        using var scanTarget = ReadAssemblyHermetically(assemblyPath);
        var assembly = scanTarget.Assembly;
        var type = EnumerateAllTypes(assembly.MainModule.Types).FirstOrDefault(candidate => candidate.FullName == typeFullName);
        Assert.NotNull(type);
        return BuildTransitiveHull(assembly.MainModule, new[] { type })
            .Where(candidate => !IsSanctioned(candidate, sanctionedTypeFullNames))
            .SelectMany(candidate => ScanType(candidate, sanctionedTypeFullNames, ScanMode.AdapterStrict)
                .Select(violation => $"{candidate.FullName}: {violation}"))
            .ToArray();
    }

    /// <summary>
    /// Enumerates the concrete adapter roots the scan recognizes. This is a deliberately narrow,
    /// independently assertable surface: compiled probe fixtures of every inheritance shape can
    /// force recognition of their exact root set without sharing any hull/inventory logic, which
    /// is what breaks the circularity of inventory-only exactness checks.
    /// </summary>
    public static IReadOnlyList<string> FindAdapterRoots(string assemblyPath, string adapterNamespacePrefix)
    {
        using var scanTarget = ReadAssemblyHermetically(assemblyPath);
        var assembly = scanTarget.Assembly;
        var adapterSpiName = adapterNamespacePrefix + ".IIssuerHoldingsAdapter";
        var ownTypes = EnumerateAllTypes(assembly.MainModule.Types).ToDictionary(type => type.FullName, StringComparer.Ordinal);
        return SelectAdapterRoots(ownTypes.Values, adapterSpiName, assembly.MainModule, ownTypes)
            .Select(type => type.FullName)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>Inventories the distinct external type references of the production adapter hull.</summary>
    public static IReadOnlyList<string> InventoryAdapterExternalTypes(string assemblyPath, string adapterNamespacePrefix)
    {
        using var scanTarget = ReadAssemblyHermetically(assemblyPath);
        var assembly = scanTarget.Assembly;
        var adapterSpiName = adapterNamespacePrefix + ".IIssuerHoldingsAdapter";
        var ownTypes = EnumerateAllTypes(assembly.MainModule.Types).ToDictionary(type => type.FullName, StringComparer.Ordinal);
        var roots = SelectAdapterRoots(ownTypes.Values, adapterSpiName, assembly.MainModule, ownTypes);
        return InventoryExternalTypes(assembly.MainModule, BuildTransitiveHull(assembly.MainModule, roots));
    }

    /// <summary>
    /// Root selection is the scan's trust anchor and therefore deliberately strict about the
    /// documented "concrete implementations" claim: only instantiable class types count. Abstract
    /// base types are never roots — they cannot execute without a concrete derivative, every real
    /// derivative is itself selected as a root, and the derivative's base-type metadata edge pulls
    /// the abstract base into the scanned hull anyway. Likewise open generic type definitions are
    /// not instantiable; their closed derivatives are roots and carry the definition into the hull.
    /// Accepting abstract types as roots used to let a clean abstract base fake scan coverage while
    /// the dangerous concrete derivative went unrecognized.
    /// </summary>
    private static IEnumerable<TypeDefinition> SelectAdapterRoots(
        IEnumerable<TypeDefinition> candidateTypes,
        string adapterSpiName,
        ModuleDefinition module,
        IReadOnlyDictionary<string, TypeDefinition> ownTypes)
        => candidateTypes.Where(type =>
            !type.IsInterface
            && !type.IsAbstract
            && !type.HasGenericParameters
            && ImplementsInterfaceTransitively(type, adapterSpiName, module, ownTypes));

    /// <summary>Inventories the distinct external type references of one probe type's transitive hull.</summary>
    public static IReadOnlyList<string> InventorySingleTypeExternalTypes(string assemblyPath, string typeFullName)
    {
        using var scanTarget = ReadAssemblyHermetically(assemblyPath);
        var assembly = scanTarget.Assembly;
        var type = EnumerateAllTypes(assembly.MainModule.Types).First(candidate => candidate.FullName == typeFullName);
        return InventoryExternalTypes(assembly.MainModule, BuildTransitiveHull(assembly.MainModule, new[] { type }));
    }

    private static IReadOnlyList<string> InventoryExternalTypes(ModuleDefinition module, IEnumerable<TypeDefinition> hull)
    {
        var names = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var type in hull)
        {
            foreach (var reference in EnumerateTypeReferences(type))
            {
                foreach (var part in ExpandTypeReference(reference))
                {
                    if (part is not TypeSpecification and not GenericParameter && !IsOwnAssemblyReference(part, module))
                    {
                        names.Add(part.GetElementType().FullName);
                    }
                }
            }
        }

        return names.ToArray();
    }

    /// <summary>
    /// Determines SPI implementation through the complete own-assembly inheritance/interface chain.
    /// Metadata records only directly declared interfaces on a type; a derived interface or an
    /// intermediate adapter base class must therefore not make a concrete adapter invisible to the
    /// root selection.
    /// </summary>
    private static bool ImplementsInterfaceTransitively(
        TypeDefinition type,
        string interfaceFullName,
        ModuleDefinition module,
        IReadOnlyDictionary<string, TypeDefinition> ownTypes)
    {
        var visited = new HashSet<string>(StringComparer.Ordinal);

        bool Visit(TypeDefinition candidate)
        {
            if (!visited.Add(candidate.FullName))
            {
                return false;
            }

            foreach (var implemented in candidate.Interfaces)
            {
                if (implemented.InterfaceType.FullName == interfaceFullName)
                {
                    return true;
                }

                if (ResolveInheritanceType(implemented.InterfaceType, module, ownTypes) is { } interfaceDefinition
                    && Visit(interfaceDefinition))
                {
                    return true;
                }
            }

            return candidate.BaseType is not null
                && ResolveInheritanceType(candidate.BaseType, module, ownTypes) is { } baseTypeDefinition
                && Visit(baseTypeDefinition);
        }

        return Visit(type);
    }


    /// <summary>
    /// Resolves inheritance-chain types even when an intermediate generic base or interface lives in
    /// another assembly. Hull scanning still covers only own-assembly types; this resolution exists
    /// solely so an external base cannot hide the fact that a concrete own type implements the SPI.
    /// </summary>
    private static TypeDefinition? ResolveInheritanceType(
        TypeReference reference,
        ModuleDefinition module,
        IReadOnlyDictionary<string, TypeDefinition> ownTypes)
    {
        if (ResolveOwnType(reference, module, ownTypes) is { } ownType)
        {
            return ownType;
        }

        if (reference is GenericParameter || reference.GetElementType() is GenericParameter)
        {
            return null;
        }

        // Fail-closed resolution: an inheritance-chain reference that cannot be resolved means
        // the scan cannot decide whether a concrete type implements the adapter SPI through that
        // chain. Silently dropping the edge used to make external adapter bases invisible whenever
        // the harness working directory happened to differ from the artifact directory (independent
        // end-round finding). The scan must therefore STOP with a clear error — never scan on with
        // a silently truncated chain. Legitimate framework references resolve through the shared
        // frameworks of the running runtime (see ReadAssemblyHermetically); legitimate third-party
        // and own dependencies resolve because they ship beside the scanned assembly. Anything
        // still unresolvable after that is a broken or incomplete scan target, not a clean scan.
        TypeDefinition? resolved;
        try
        {
            resolved = reference.GetElementType().Resolve();
        }
        catch (AssemblyResolutionException exception)
        {
            throw new AdapterScanResolutionException(
                $"Fail-closed scan error: the inheritance-chain reference '{reference.GetElementType().FullName}' "
                + $"(scope '{reference.GetElementType().Scope}') could not be resolved to its defining assembly. "
                + "The scan cannot prove or exclude adapter-SPI implementation through this chain; "
                + "the dependency must sit beside the scanned assembly or in the runtime's shared frameworks.",
                exception);
        }

        return resolved ?? throw new AdapterScanResolutionException(
            $"Fail-closed scan error: the inheritance-chain reference '{reference.GetElementType().FullName}' "
            + $"(scope '{reference.GetElementType().Scope}') resolved to no type definition. "
            + "The scan cannot prove or exclude adapter-SPI implementation through this chain.");
    }

    /// <summary>
    /// Reads the scan target with a deliberate, hermetic resolution context: the scanned assembly's
    /// own directory plus the shared-framework directories of the running runtime (the scan target
    /// is framework-dependent, so framework references legitimately live there). Crucially the
    /// working directory of whatever harness executes the scan is NOT a resolution input — the same
    /// artifact must scan identically from every working directory.
    /// </summary>
    private static HermeticScanTarget ReadAssemblyHermetically(string assemblyPath)
    {
        var searchDirectories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void AddSearchDirectory(string? directory)
        {
            if (!string.IsNullOrEmpty(directory))
            {
                searchDirectories.Add(directory);
            }
        }

        AddSearchDirectory(Path.GetDirectoryName(Path.GetFullPath(assemblyPath)));
        // The trusted-platform-assembly list is the exact inventory of the shared frameworks, but
        // it also contains the executing harness's OWN application directory. That directory must
        // be excluded: resolution of the scan target's own/third-party dependencies from the
        // harness directory would reintroduce exactly the environment-dependent non-hermetic
        // behavior this design removes (a stripped copy of the scan target must fail closed).
        static string NormalizeDirectory(string directory)
            => Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var harnessDirectory = NormalizeDirectory(AppContext.BaseDirectory);
        if (AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") is string trustedPlatformAssemblies)
        {
            foreach (var frameworkAssemblyPath in trustedPlatformAssemblies.Split(Path.PathSeparator))
            {
                var directory = Path.GetDirectoryName(frameworkAssemblyPath);
                if (!string.IsNullOrEmpty(directory)
                    && !string.Equals(NormalizeDirectory(directory), harnessDirectory, StringComparison.OrdinalIgnoreCase))
                {
                    AddSearchDirectory(directory);
                }
            }
        }

        // A fully custom resolver is required: Mono.Cecil's stock BaseAssemblyResolver falls back
        // to the executing harness's complete trusted-platform-assembly list — including every
        // harness application assembly — and to the process working directory. Both channels made
        // resolution depend on the harness instead of the scanned artifact (the independent
        // end-round harness demonstrated exactly that). This resolver knows only the explicitly
        // computed search directories: the scan target's own directory and the shared frameworks.
        var resolver = new HermeticAssemblyResolver(searchDirectories);
        return new HermeticScanTarget(
            AssemblyDefinition.ReadAssembly(assemblyPath, new ReaderParameters { AssemblyResolver = resolver }),
            resolver);
    }

    /// <summary>
    /// Hermetic resolver over an explicit directory inventory and nothing else: no working
    /// directory, no trusted-platform-assembly fallback, no GAC. A reference absent from the
    /// inventory is unresolvable — and therefore a fail-closed scan error at the scan layer.
    /// </summary>
    private sealed class HermeticAssemblyResolver : IAssemblyResolver
    {
        private readonly Dictionary<string, AssemblyDefinition> _cache = new(StringComparer.Ordinal);
        private readonly string[] _searchDirectories;

        internal HermeticAssemblyResolver(IEnumerable<string> searchDirectories)
        {
            _searchDirectories = searchDirectories.ToArray();
        }

        public AssemblyDefinition Resolve(AssemblyNameReference name)
            => Resolve(name, new ReaderParameters());

        public AssemblyDefinition Resolve(AssemblyNameReference name, ReaderParameters parameters)
        {
            ArgumentNullException.ThrowIfNull(name);
            if (_cache.TryGetValue(name.FullName, out var cached))
            {
                return cached;
            }

            parameters.AssemblyResolver ??= this;
            foreach (var directory in _searchDirectories)
            {
                var candidate = Path.Combine(directory, name.Name + ".dll");
                if (!File.Exists(candidate))
                {
                    continue;
                }

                var assembly = ModuleDefinition.ReadModule(candidate, parameters).Assembly;
                _cache[name.FullName] = assembly;
                return assembly;
            }

            throw new AssemblyResolutionException(name);
        }

        public void Dispose()
        {
            foreach (var assembly in _cache.Values)
            {
                assembly.Dispose();
            }

            _cache.Clear();
        }
    }

    /// <summary>
    /// Lifetime bundle of one scan target and its resolver: the resolver caches every dependency
    /// assembly it resolved, and those cached reads hold the underlying files open. Disposing both
    /// together keeps repeated scans free of file locks.
    /// </summary>
    private sealed class HermeticScanTarget : IDisposable
    {
        internal HermeticScanTarget(AssemblyDefinition assembly, IAssemblyResolver resolver)
        {
            Assembly = assembly;
            _resolver = resolver;
        }

        internal AssemblyDefinition Assembly { get; }

        private readonly IAssemblyResolver _resolver;

        public void Dispose()
        {
            Assembly.Dispose();
            _resolver.Dispose();
        }
    }

    /// <summary>
    /// Builds the transitive own-assembly hull from the adapter roots. The traversal deliberately
    /// follows the same broad metadata surface as the scanner itself: signatures, fields,
    /// attributes, generic arguments, local variables and IL operands. Interfaces and value-only
    /// production contracts are included because their external signatures are part of the adapter
    /// surface; the concrete gateway is not included because no adapter-reachable metadata edge
    /// points to it. Nested types of a reached type are included unconditionally so compiler-generated
    /// closures/state machines cannot depend on whether their construction happens to remain visible
    /// in one particular IL shape.
    /// </summary>
    private static IReadOnlyList<TypeDefinition> BuildTransitiveHull(ModuleDefinition module, IEnumerable<TypeDefinition> roots)
    {
        var ownTypes = EnumerateAllTypes(module.Types).ToDictionary(type => type.FullName, StringComparer.Ordinal);
        var hull = new Dictionary<string, TypeDefinition>(StringComparer.Ordinal);
        var queue = new Queue<TypeDefinition>();

        void Enqueue(TypeDefinition type)
        {
            if (hull.TryAdd(type.FullName, type))
            {
                queue.Enqueue(type);
            }
        }

        foreach (var root in roots)
        {
            Enqueue(root);
        }

        while (queue.Count > 0)
        {
            var type = queue.Dequeue();
            foreach (var nested in type.NestedTypes)
            {
                Enqueue(nested);
            }

            foreach (var reference in EnumerateTypeReferences(type))
            {
                foreach (var part in ExpandTypeReference(reference))
                {
                    if (ResolveOwnType(part, module, ownTypes) is { } ownType)
                    {
                        Enqueue(ownType);
                    }
                }
            }
        }

        return hull.Values.ToArray();
    }

    private static TypeDefinition? ResolveOwnType(
        TypeReference reference,
        ModuleDefinition module,
        IReadOnlyDictionary<string, TypeDefinition> ownTypes)
    {
        if (reference is GenericParameter)
        {
            return null;
        }

        // Generic instance inheritance (class Adapter : Base<object>) compiles the base type to a
        // GenericInstanceType — a TypeSpecification whose ELEMENT type is the own generic type
        // definition. Rejecting specifications here used to sever the inheritance chain exactly at
        // that point and made the concrete adapter invisible to root selection (examiner probe,
        // round 5). The element type is the correct resolution target for inheritance and hull
        // membership; the generic arguments remain scan surface through ExpandTypeReference.
        var element = reference.GetElementType();
        var scopeName = element.Scope switch
        {
            AssemblyNameReference assemblyName => assemblyName.Name,
            ModuleDefinition moduleDefinition => moduleDefinition.Assembly.Name.Name,
            _ => element.Module == module ? module.Assembly.Name.Name : null,
        };
        if (scopeName != module.Assembly.Name.Name)
        {
            return null;
        }

        return ownTypes.TryGetValue(element.FullName, out var type) ? type : null;
    }

    /// <summary>
    /// Enumerates metadata references for reachability. This intentionally mirrors the scan surface;
    /// a reference that is security-relevant enough to scan is also security-relevant enough to make
    /// an own type part of the adapter hull.
    /// </summary>
    private static IEnumerable<TypeReference> EnumerateTypeReferences(TypeDefinition type)
    {
        static IEnumerable<TypeReference> MethodReferences(MethodReference methodReference)
        {
            yield return methodReference.DeclaringType;
            yield return methodReference.ReturnType;
            foreach (var parameter in methodReference.Parameters)
            {
                yield return parameter.ParameterType;
            }

            if (methodReference is GenericInstanceMethod genericInstance)
            {
                foreach (var argument in genericInstance.GenericArguments)
                {
                    yield return argument;
                }
            }

            foreach (var genericParameter in methodReference.GenericParameters)
            {
                yield return genericParameter;
            }
        }

        static IEnumerable<TypeReference> AttributeArgumentReferences(CustomAttributeArgument argument)
        {
            yield return argument.Type;
            switch (argument.Value)
            {
                case TypeReference typeReference:
                    yield return typeReference;
                    break;
                case CustomAttributeArgument nestedArgument:
                    foreach (var nested in AttributeArgumentReferences(nestedArgument))
                    {
                        yield return nested;
                    }

                    break;
                case CustomAttributeArgument[] arrayArguments:
                    foreach (var arrayArgument in arrayArguments)
                    {
                        foreach (var nested in AttributeArgumentReferences(arrayArgument))
                        {
                            yield return nested;
                        }
                    }

                    break;
            }
        }

        static IEnumerable<TypeReference> AttributeReferences(ICustomAttributeProvider provider)
        {
            if (!provider.HasCustomAttributes)
            {
                yield break;
            }

            foreach (var attribute in provider.CustomAttributes)
            {
                yield return attribute.AttributeType;
                foreach (var reference in MethodReferences(attribute.Constructor))
                {
                    yield return reference;
                }

                foreach (var argument in attribute.ConstructorArguments)
                {
                    foreach (var reference in AttributeArgumentReferences(argument))
                    {
                        yield return reference;
                    }
                }

                foreach (var namedArgument in attribute.Properties.Concat(attribute.Fields))
                {
                    foreach (var reference in AttributeArgumentReferences(namedArgument.Argument))
                    {
                        yield return reference;
                    }
                }
            }
        }

        if (type.BaseType is not null)
        {
            yield return type.BaseType;
        }

        foreach (var reference in AttributeReferences(type))
        {
            yield return reference;
        }

        foreach (var implemented in type.Interfaces)
        {
            yield return implemented.InterfaceType;
            foreach (var reference in AttributeReferences(implemented))
            {
                yield return reference;
            }
        }

        foreach (var genericParameter in type.GenericParameters)
        {
            foreach (var constraint in genericParameter.Constraints)
            {
                yield return constraint.ConstraintType;
                foreach (var reference in AttributeReferences(constraint))
                {
                    yield return reference;
                }
            }

            foreach (var reference in AttributeReferences(genericParameter))
            {
                yield return reference;
            }
        }

        foreach (var property in type.Properties)
        {
            yield return property.PropertyType;
            foreach (var reference in AttributeReferences(property))
            {
                yield return reference;
            }
        }

        foreach (var eventDefinition in type.Events)
        {
            yield return eventDefinition.EventType;
            foreach (var reference in AttributeReferences(eventDefinition))
            {
                yield return reference;
            }
        }

        foreach (var field in type.Fields)
        {
            yield return field.FieldType;
            foreach (var reference in AttributeReferences(field))
            {
                yield return reference;
            }
        }

        foreach (var method in type.Methods)
        {
            foreach (var reference in AttributeReferences(method))
            {
                yield return reference;
            }

            yield return method.ReturnType;
            foreach (var reference in AttributeReferences(method.MethodReturnType))
            {
                yield return reference;
            }

            foreach (var genericParameter in method.GenericParameters)
            {
                foreach (var constraint in genericParameter.Constraints)
                {
                    yield return constraint.ConstraintType;
                    foreach (var reference in AttributeReferences(constraint))
                    {
                        yield return reference;
                    }
                }

                foreach (var reference in AttributeReferences(genericParameter))
                {
                    yield return reference;
                }
            }

            foreach (var parameter in method.Parameters)
            {
                yield return parameter.ParameterType;
                foreach (var reference in AttributeReferences(parameter))
                {
                    yield return reference;
                }
            }

            foreach (var overrideReference in method.Overrides)
            {
                foreach (var reference in MethodReferences(overrideReference))
                {
                    yield return reference;
                }
            }

            if (!method.HasBody)
            {
                continue;
            }

            foreach (var variable in method.Body.Variables)
            {
                yield return variable.VariableType;
            }

            foreach (var exceptionHandler in method.Body.ExceptionHandlers)
            {
                if (exceptionHandler.CatchType is not null)
                {
                    yield return exceptionHandler.CatchType;
                }
            }

            foreach (var instruction in method.Body.Instructions)
            {
                switch (instruction.Operand)
                {
                    case MethodReference methodReference:
                        foreach (var reference in MethodReferences(methodReference))
                        {
                            yield return reference;
                        }

                        break;
                    case FieldReference fieldReference:
                        yield return fieldReference.DeclaringType;
                        yield return fieldReference.FieldType;
                        break;
                    case TypeReference typeReference:
                        yield return typeReference;
                        break;
                }
            }
        }
    }

    private static bool IsSanctioned(TypeDefinition type, IReadOnlyCollection<string> sanctionedTypeFullNames)
        => sanctionedTypeFullNames.Contains(type.FullName, StringComparer.Ordinal);

    /// <summary>
    /// Boundary ownership for non-network composition/updater rules. This deliberately does NOT
    /// trust the forgeable CompilerGenerated attribute: only unspeakable angle-bracket metadata
    /// names - which hand-written C# cannot declare - are treated as compiler lowering of the
    /// logical boundary type. Every such type is still scanned; most importantly the network
    /// rule never inherits this ownership and applies to the exact gateway type only.
    /// </summary>
    private static bool IsWithinSanctionedCompilerLowering(TypeDefinition type, IReadOnlyCollection<string> sanctionedTypeFullNames)
    {
        if (IsSanctioned(type, sanctionedTypeFullNames))
        {
            return true;
        }

        for (var nested = type; nested.DeclaringType is not null; nested = nested.DeclaringType)
        {
            if (!nested.Name.Contains('<', StringComparison.Ordinal))
            {
                return false;
            }

            if (sanctionedTypeFullNames.Contains(nested.DeclaringType.FullName, StringComparer.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static IEnumerable<string> ScanType(TypeDefinition type, string[] sanctionedTypeFullNames, ScanMode mode)
    {
        var violations = new SortedSet<string>(StringComparer.Ordinal);

        void Check(TypeReference? reference, string surface)
        {
            if (reference is null)
            {
                return;
            }

            foreach (var part in ExpandTypeReference(reference))
            {
                var description = mode == ScanMode.AdapterStrict
                    ? DescribeForbiddenAdapterReference(part, sanctionedTypeFullNames)
                    : DescribeForbiddenAssemblyWideReference(part, type);
                if (description is not null)
                {
                    violations.Add($"{surface}: {description}");
                }

                if (mode == ScanMode.AdapterStrict
                    && DescribeNonPositiveAdapterReference(part, type.Module) is { } nonPositive)
                {
                    violations.Add($"{surface}: {nonPositive}");
                }
            }
        }

        void CheckMethodReference(MethodReference methodReference, string surface)
        {
            Check(methodReference.DeclaringType, surface);
            Check(methodReference.ReturnType, surface);
            foreach (var parameter in methodReference.Parameters)
            {
                Check(parameter.ParameterType, surface);
            }

            if (methodReference is GenericInstanceMethod genericInstance)
            {
                foreach (var argument in genericInstance.GenericArguments)
                {
                    Check(argument, surface);
                }
            }

            foreach (var genericParameter in methodReference.GenericParameters)
            {
                Check(genericParameter, surface);
            }

            var forbiddenMethod = DescribeForbiddenMethod(methodReference);
            if (forbiddenMethod is not null)
            {
                violations.Add($"{surface}: {forbiddenMethod}");
            }

            if (mode == ScanMode.AdapterStrict
                && DescribeNonPositiveControlledMember(methodReference, type.Module) is { } nonPositiveMember)
            {
                violations.Add($"{surface}: {nonPositiveMember}");
            }
        }

        void CheckFieldReference(FieldReference fieldReference, string surface)
        {
            Check(fieldReference.DeclaringType, surface);
            Check(fieldReference.FieldType, surface);
            if (mode == ScanMode.AdapterStrict
                && DescribeNonPositiveControlledMember(fieldReference, type.Module) is { } nonPositiveMember)
            {
                violations.Add($"{surface}: {nonPositiveMember}");
            }
        }

        void CheckCustomAttributeArgument(CustomAttributeArgument argument, string surface)
        {
            Check(argument.Type, surface);
            switch (argument.Value)
            {
                case TypeReference typeReference:
                    Check(typeReference, surface);
                    break;
                case CustomAttributeArgument nestedArgument:
                    CheckCustomAttributeArgument(nestedArgument, surface);
                    break;
                case CustomAttributeArgument[] arrayArguments:
                    foreach (var arrayArgument in arrayArguments)
                    {
                        CheckCustomAttributeArgument(arrayArgument, surface);
                    }

                    break;
            }
        }

        void CheckCustomAttributes(ICustomAttributeProvider provider, string surface)
        {
            if (!provider.HasCustomAttributes)
            {
                return;
            }

            foreach (var attribute in provider.CustomAttributes)
            {
                Check(attribute.AttributeType, surface);
                CheckMethodReference(attribute.Constructor, surface);
                foreach (var argument in attribute.ConstructorArguments)
                {
                    CheckCustomAttributeArgument(argument, surface);
                }

                foreach (var namedArgument in attribute.Properties)
                {
                    CheckCustomAttributeArgument(namedArgument.Argument, surface);
                }

                foreach (var namedArgument in attribute.Fields)
                {
                    CheckCustomAttributeArgument(namedArgument.Argument, surface);
                }
            }
        }

        Check(type.BaseType, "base type");
        CheckCustomAttributes(type, "type attribute");
        foreach (var implemented in type.Interfaces)
        {
            Check(implemented.InterfaceType, "implemented interface");
            CheckCustomAttributes(implemented, "implemented interface attribute");
        }

        foreach (var genericParameter in type.GenericParameters)
        {
            Check(genericParameter, "generic type parameter/constraint");
            CheckCustomAttributes(genericParameter, "generic type parameter attribute");
            foreach (var constraint in genericParameter.Constraints)
            {
                CheckCustomAttributes(constraint, "generic type constraint attribute");
            }
        }

        foreach (var property in type.Properties)
        {
            Check(property.PropertyType, $"property '{property.Name}' type");
            CheckCustomAttributes(property, $"property '{property.Name}' attribute");
        }

        foreach (var eventDefinition in type.Events)
        {
            Check(eventDefinition.EventType, $"event '{eventDefinition.Name}' type");
            CheckCustomAttributes(eventDefinition, $"event '{eventDefinition.Name}' attribute");
        }

        foreach (var field in type.Fields)
        {
            Check(field.FieldType, $"field '{field.Name}'");
            CheckCustomAttributes(field, $"field '{field.Name}' attribute");
        }

        foreach (var method in type.Methods)
        {
            if (method.IsPInvokeImpl)
            {
                violations.Add($"method '{method.Name}': P/Invoke declaration (native interop bypass)");
            }

            CheckCustomAttributes(method, $"method '{method.Name}' attribute");
            Check(method.ReturnType, $"method '{method.Name}' return type");
            CheckCustomAttributes(method.MethodReturnType, $"method '{method.Name}' return attribute");
            foreach (var genericParameter in method.GenericParameters)
            {
                Check(genericParameter, $"method '{method.Name}' generic parameter/constraint");
                CheckCustomAttributes(genericParameter, $"method '{method.Name}' generic parameter attribute");
                foreach (var constraint in genericParameter.Constraints)
                {
                    CheckCustomAttributes(constraint, $"method '{method.Name}' generic constraint attribute");
                }
            }

            foreach (var parameter in method.Parameters)
            {
                Check(parameter.ParameterType, $"method '{method.Name}' parameter");
                CheckCustomAttributes(parameter, $"method '{method.Name}' parameter attribute");
            }

            foreach (var overrideReference in method.Overrides)
            {
                CheckMethodReference(overrideReference, $"method '{method.Name}' explicit override");
            }

            if (!method.HasBody)
            {
                continue;
            }

            foreach (var variable in method.Body.Variables)
            {
                Check(variable.VariableType, $"method '{method.Name}' local variable");
            }

            foreach (var exceptionHandler in method.Body.ExceptionHandlers)
            {
                Check(exceptionHandler.CatchType, $"method '{method.Name}' exception handler");
            }

            foreach (var instruction in method.Body.Instructions)
            {
                switch (instruction.Operand)
                {
                    case MethodReference methodReference:
                        CheckMethodReference(methodReference, $"method '{method.Name}' IL {instruction.Offset:x4}");
                        break;
                    case FieldReference fieldReference:
                        CheckFieldReference(fieldReference, $"method '{method.Name}' IL {instruction.Offset:x4}");
                        break;
                    case TypeReference typeReference:
                        Check(typeReference, $"method '{method.Name}' IL {instruction.Offset:x4}");
                        break;
                }

                // Optional defense-in-depth backstop, not the security boundary: adapters receive
                // the non-disposable IssuerEgressGatewayProxy, so no direct, pattern-based or
                // generically laundered cast can reach ownership of the real gateway at runtime.
                // IDisposable itself remains positive because in-memory parsing resources and the
                // workbook reader contract legitimately require disposal. This IL rule merely keeps
                // the older direct cast form red as a second line of defense; it is deliberately not
                // extended into an endless IL-pattern arms race against generic type erasure.
                if (mode == ScanMode.AdapterStrict
                    && (instruction.OpCode == OpCodes.Castclass || instruction.OpCode == OpCodes.Isinst)
                    && instruction.Operand is TypeReference castTarget
                    && castTarget.GetElementType().FullName == "System.IDisposable")
                {
                    violations.Add($"method '{method.Name}' IL {instruction.Offset:x4}: cast to System.IDisposable — adapters never retype received objects into ownership they do not have (gateway-disposal hardening)");
                }
            }
        }

        return violations.ToArray();
    }

    private static IEnumerable<TypeReference> ExpandTypeReference(TypeReference reference)
    {
        var visited = new HashSet<string>(StringComparer.Ordinal);
        return ExpandTypeReference(reference, visited);
    }

    private static IEnumerable<TypeReference> ExpandTypeReference(TypeReference reference, HashSet<string> visited)
    {
        // Generic constraints can be recursively self-referential (T : IComparable<T>). The key
        // intentionally collapses repetitions; duplicate findings are already deduplicated by the
        // sorted violation set, while the first occurrence still proves the reference.
        var key = reference.GetType().Name + "|" + reference.FullName;
        if (!visited.Add(key))
        {
            yield break;
        }

        yield return reference;

        if (reference is GenericInstanceType genericInstance)
        {
            foreach (var nested in ExpandTypeReference(genericInstance.ElementType, visited))
            {
                yield return nested;
            }

            foreach (var argument in genericInstance.GenericArguments)
            {
                foreach (var nested in ExpandTypeReference(argument, visited))
                {
                    yield return nested;
                }
            }

            yield break;
        }

        if (reference is RequiredModifierType requiredModifier)
        {
            foreach (var nested in ExpandTypeReference(requiredModifier.ModifierType, visited))
            {
                yield return nested;
            }
        }

        if (reference is OptionalModifierType optionalModifier)
        {
            foreach (var nested in ExpandTypeReference(optionalModifier.ModifierType, visited))
            {
                yield return nested;
            }
        }

        if (reference is FunctionPointerType functionPointer)
        {
            foreach (var nested in ExpandTypeReference(functionPointer.ReturnType, visited))
            {
                yield return nested;
            }

            foreach (var parameter in functionPointer.Parameters)
            {
                foreach (var nested in ExpandTypeReference(parameter.ParameterType, visited))
                {
                    yield return nested;
                }
            }
        }

        if (reference is TypeSpecification specification)
        {
            foreach (var nested in ExpandTypeReference(specification.ElementType, visited))
            {
                yield return nested;
            }

            yield break;
        }

        if (reference is GenericParameter genericParameter)
        {
            foreach (var constraint in genericParameter.Constraints)
            {
                foreach (var nested in ExpandTypeReference(constraint.ConstraintType, visited))
                {
                    yield return nested;
                }
            }
        }
    }

    /// <summary>
    /// Default-deny classification of one external type reference. Type specifications are skipped
    /// because <see cref="ExpandTypeReference(TypeReference)"/> independently yields their element
    /// type and every generic argument; validating the wrapper as well would only duplicate findings.
    /// Own-assembly references are not positive-list entries: they are either part of the transitive
    /// hull and scanned themselves, or absent from it and therefore unreachable from adapter roots.
    /// </summary>
    private static string? DescribeNonPositiveAdapterReference(TypeReference reference, ModuleDefinition module)
    {
        if (reference is TypeSpecification or GenericParameter || IsOwnAssemblyReference(reference, module))
        {
            return null;
        }

        var element = reference.GetElementType();
        var typeName = element.FullName;
        return PositiveExternalTypeNames.Contains(typeName)
            ? null
            : $"non-positive-list external reference '{typeName}' — adapter-reachable code is default-deny and every framework/library type must be explicitly reviewed";
    }

    private static bool IsOwnAssemblyReference(TypeReference reference, ModuleDefinition module)
    {
        if (reference is TypeDefinition definition && definition.Module == module)
        {
            return true;
        }

        return reference.Scope switch
        {
            ModuleDefinition scopeModule => scopeModule == module,
            AssemblyNameReference assemblyName => assemblyName.Name == module.Assembly.Name.Name,
            _ => false,
        };
    }

    /// <summary>
    /// Signature key of a member reference: the member name followed by the exact parameter type
    /// list. Name-only comparison would silently admit every same-named overload — the round-5
    /// examiner finding, where SHA256.HashData(Stream) passed although only the in-memory byte
    /// overload was reviewed. Fields carry no parameters and are keyed by name alone.
    /// </summary>
    private static string ControlledMemberKey(MemberReference member)
    {
        if (member is MethodReference method)
        {
            // CLR member identity is the definition signature: name, generic arity, parameter
            // types AND return type. The element method is deliberate - a GenericInstanceMethod
            // otherwise hides the definition arity behind its instantiation.
            var definition = method.GetElementMethod();
            var arity = definition.GenericParameters.Count == 0 ? string.Empty : "`" + definition.GenericParameters.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return definition.Name
                + arity
                + "(" + string.Join(",", definition.Parameters.Select(parameter => parameter.ParameterType.FullName)) + ")"
                + " -> " + definition.ReturnType.FullName;
        }

        if (member is FieldReference field)
        {
            return field.Name + " -> " + field.FieldType.FullName;
        }

        return member.Name;
    }

    private static string? DescribeNonPositiveControlledMember(MemberReference member, ModuleDefinition module)
    {
        var declaringType = member.DeclaringType?.GetElementType();
        if (declaringType is null || IsOwnAssemblyReference(declaringType, module))
        {
            return null;
        }

        var typeName = declaringType.FullName;
        if (!PositiveControlledMembers.TryGetValue(typeName, out var allowedMembers))
        {
            return null;
        }

        var key = ControlledMemberKey(member);
        return allowedMembers.Contains(key)
            ? null
            : $"non-positive-list member '{typeName}.{key}' — this type is member-controlled and only the curated signature subset may be used";
    }

    private static string? DescribeForbiddenAdapterReference(TypeReference reference, string[] sanctionedTypeFullNames)
    {
        var element = reference.GetElementType();
        var typeName = element.FullName;
        var typeNamespace = element.Namespace ?? string.Empty;

        if (typeNamespace == "System.Net" || typeNamespace.StartsWith("System.Net.", StringComparison.Ordinal))
        {
            return $"network namespace reference '{typeName}' — adapters receive the egress gateway interface and never touch System.Net";
        }

        if (typeName == "System.Diagnostics.Process" || typeName == "System.Diagnostics.ProcessStartInfo")
        {
            return $"process-boundary reference '{typeName}' — process egress has no place in issuer adapters";
        }

        if (DescribeReflectionIndirectionReference(element) is { } reflectionIndirection)
        {
            return reflectionIndirection;
        }

        // Dynamic LOADING surface only — not ordinary type introspection: typeof() and
        // instance.GetType() are ordinary C# (also used in error messages) and load nothing,
        // while the compile-time type they inspect would itself be caught above. The loading
        // surface is the Assembly type, Reflection.Emit and the assembly-load context.
        if (typeName == "System.Reflection.Assembly"
            || typeName == "System.Reflection.Module"
            || typeName == "System.Reflection.DispatchProxy"
            || typeNamespace == "System.Reflection.Emit"
            || typeNamespace.StartsWith("System.Reflection.Emit.", StringComparison.Ordinal)
            || typeNamespace == "System.Runtime.Loader")
        {
            return $"reflection/dynamic-loading reference '{typeName}'";
        }

        if (typeName == "System.Runtime.InteropServices.NativeLibrary")
        {
            return "native-library loading reference 'System.Runtime.InteropServices.NativeLibrary' — managed dynamic loading bypasses the P/Invoke attribute scan";
        }

        if (typeNamespace == "Microsoft.CSharp.RuntimeBinder"
            || typeName == "System.Runtime.CompilerServices.CallSite"
            || typeName.StartsWith("System.Runtime.CompilerServices.CallSite`", StringComparison.Ordinal))
        {
            return $"dynamic-runtime reference '{typeName}' — dynamic dispatch hides member references from analysis";
        }

        if (sanctionedTypeFullNames.Length > 0
            && typeName.EndsWith("HttpIssuerEgressGateway", StringComparison.Ordinal)
            && !typeName.EndsWith("Contracts", StringComparison.Ordinal))
        {
            return "reference to the concrete gateway implementation — adapters receive the interface only";
        }

        return null;
    }

    private static string? DescribeForbiddenAssemblyWideReference(TypeReference reference, TypeDefinition scannedType)
    {
        var element = reference.GetElementType();
        var typeName = element.FullName;
        var typeNamespace = element.Namespace ?? string.Empty;

        if (IsNetworkReferenceOutsidePassiveInventory(element) && !NetworkEgressSanctionedTypes.Contains(scannedType.FullName, StringComparer.Ordinal))
        {
            return $"network reference '{typeName}' outside the single sanctioned gateway and the passive positive inventory";
        }

        if ((typeNamespace == "msTools.Updater" || typeNamespace.StartsWith("msTools.Updater.", StringComparison.Ordinal))
            && !IsWithinSanctionedCompilerLowering(scannedType, UpdaterBoundarySanctionedTypes))
        {
            return $"updater-library reference '{typeName}' outside the inventoried update orchestration boundary";
        }

        if (typeName == ProductionGatewayType && !IsWithinSanctionedCompilerLowering(scannedType, ConcreteGatewayReferenceSanctionedTypes))
        {
            return "reference to the concrete gateway implementation outside the composition root";
        }

        if (typeName == "System.Runtime.InteropServices.NativeLibrary")
        {
            return "native-library loading reference 'System.Runtime.InteropServices.NativeLibrary' in the production assembly";
        }

        if (DescribeReflectionIndirectionReference(element) is { } reflectionIndirection)
        {
            return reflectionIndirection + " in the production assembly";
        }

        if (typeName == "System.Diagnostics.ProcessStartInfo")
        {
            return "process-start description reference 'System.Diagnostics.ProcessStartInfo' in the production assembly";
        }

        if (typeName == "System.Reflection.DispatchProxy"
            || typeNamespace == "System.Reflection.Emit"
            || typeNamespace.StartsWith("System.Reflection.Emit.", StringComparison.Ordinal)
            || typeNamespace == "System.Runtime.Loader")
        {
            return $"dynamic-loading reference '{typeName}' in the production assembly";
        }

        if (typeNamespace == "Microsoft.CSharp.RuntimeBinder"
            || typeName == "System.Runtime.CompilerServices.CallSite"
            || typeName.StartsWith("System.Runtime.CompilerServices.CallSite`", StringComparison.Ordinal))
        {
            return $"dynamic-runtime reference '{typeName}' in the production assembly";
        }

        return null;
    }

    /// <summary>
    /// Reflection and runtime-code-generation surface that can erase the compile-time target of
    /// an egress call. Ordinary typeof()/instance.GetType() remain legal, but member lookup,
    /// cached member objects, expression-tree compilation, unsafe memory reinterpretation and
    /// dynamic call-site machinery are not part of the production inventory. Banning the member
    /// metadata types themselves matters because a compiled probe can otherwise carry only
    /// FieldInfo/MethodInfo/Expression references and never name System.Net at all.
    /// </summary>
    private static string? DescribeReflectionIndirectionReference(TypeReference element)
    {
        var typeName = element.FullName;
        var typeNamespace = element.Namespace ?? string.Empty;

        if (typeName is "System.Reflection.MethodBase"
            or "System.Reflection.FieldInfo"
            or "System.Reflection.MethodInfo"
            or "System.Reflection.ConstructorInfo"
            or "System.Reflection.PropertyInfo"
            or "System.Reflection.EventInfo"
            or "System.Reflection.TypeInfo"
            or "System.Reflection.BindingFlags"
            or "System.Reflection.RuntimeReflectionExtensions"
            or "System.Reflection.TypeExtensions"
            or "System.Reflection.IntrospectionExtensions")
        {
            return $"reflection member-access reference '{typeName}' — late-bound metadata access hides the real call target";
        }

        if (typeNamespace == "System.Linq.Expressions" || typeNamespace.StartsWith("System.Linq.Expressions.", StringComparison.Ordinal))
        {
            return $"expression-tree reference '{typeName}' — compiled expression trees hide the real call target";
        }

        if (typeName is "System.Runtime.CompilerServices.Unsafe"
            or "System.Runtime.CompilerServices.UnsafeAccessorAttribute"
            or "System.Runtime.InteropServices.Marshal"
            or "System.Runtime.InteropServices.MemoryMarshal"
            or "System.Runtime.InteropServices.CollectionsMarshal"
            or "System.Runtime.InteropServices.NativeMemory"
            or "System.Runtime.InteropServices.GCHandle")
        {
            return $"unsafe/memory reinterpretation reference '{typeName}' — raw object reinterpretation bypasses type-level evidence";
        }

        if (typeName == "System.Runtime.CompilerServices.CallSiteBinder")
        {
            return "dynamic call-site binder reference 'System.Runtime.CompilerServices.CallSiteBinder' — dynamic dispatch hides member references";
        }

        return null;
    }

    private static bool IsNetworkReferenceOutsidePassiveInventory(TypeReference element)
    {
        var typeNamespace = element.Namespace ?? string.Empty;
        if (typeNamespace != "System.Net" && !typeNamespace.StartsWith("System.Net.", StringComparison.Ordinal))
        {
            return false;
        }

        return !PassiveNetworkValueTypes.Contains(element.FullName, StringComparer.Ordinal);
    }

    private static string? DescribeForbiddenMethod(MethodReference method)
    {
        var declaring = method.DeclaringType?.GetElementType().FullName ?? string.Empty;
        if (declaring == "System.Type" && method.Name == "GetType")
        {
            return "Type.GetType — runtime-composed type resolution";
        }

        if (declaring == "System.Type"
            && (method.Name.StartsWith("GetMethod", StringComparison.Ordinal)
                || method.Name.StartsWith("GetField", StringComparison.Ordinal)
                || method.Name.StartsWith("GetProperty", StringComparison.Ordinal)
                || method.Name.StartsWith("GetConstructor", StringComparison.Ordinal)
                || method.Name.StartsWith("GetEvent", StringComparison.Ordinal)
                || method.Name.StartsWith("GetMember", StringComparison.Ordinal)
                || method.Name.StartsWith("GetNestedType", StringComparison.Ordinal)
                || method.Name == "GetDefaultMembers"
                || method.Name == "InvokeMember"))
        {
            return $"Type.{method.Name} — reflection member lookup hiding the eventual call target";
        }

        if (declaring == "System.Reflection.FieldInfo" && method.Name is "GetValue" or "SetValue")
        {
            return $"FieldInfo.{method.Name} — reflection-based field access hiding the actual object capability";
        }

        if (declaring == "System.Reflection.PropertyInfo" && method.Name is "GetValue" or "SetValue")
        {
            return $"PropertyInfo.{method.Name} — reflection-based property access hiding the actual object capability";
        }

        if (declaring == "System.Reflection.ConstructorInfo" && method.Name == "Invoke")
        {
            return "ConstructorInfo.Invoke — reflection-based activation hiding the constructed type";
        }

        if (declaring == "System.Delegate" && method.Name is "CreateDelegate" or "DynamicInvoke")
        {
            return $"Delegate.{method.Name} — late-bound delegate construction or invocation hiding the call target";
        }

        if ((declaring == "System.Linq.Expressions.Expression" || declaring.StartsWith("System.Linq.Expressions.Expression`", StringComparison.Ordinal))
            && method.Name is "Call" or "Compile")
        {
            return $"Expression.{method.Name} — expression-tree construction or compilation hiding the call target";
        }

        if (declaring == "System.Linq.Expressions.LambdaExpression" && method.Name == "Compile")
        {
            return "LambdaExpression.Compile — runtime code generation hiding the call target";
        }

        if (declaring == "System.Runtime.InteropServices.Marshal")
        {
            return $"Marshal.{method.Name} — unmanaged memory/interop indirection bypassing type-level evidence";
        }

        if (declaring == "System.Runtime.CompilerServices.Unsafe")
        {
            return $"Unsafe.{method.Name} — raw memory reinterpretation bypassing type-level evidence";
        }

        if (declaring == "System.Activator" && method.Name.StartsWith("CreateInstance", StringComparison.Ordinal))
        {
            return "Activator.CreateInstance — dynamic activation";
        }

        if (declaring.StartsWith("System.Reflection.Assembly", StringComparison.Ordinal)
            && (method.Name.StartsWith("Load", StringComparison.Ordinal)
                || method.Name.StartsWith("CreateInstance", StringComparison.Ordinal)
                || method.Name.StartsWith("GetType", StringComparison.Ordinal)
                || method.Name == "GetTypes"
                || method.Name == "GetExportedTypes"))
        {
            return $"Assembly.{method.Name} — dynamic assembly loading, type resolution or activation";
        }

        if (declaring == "System.Reflection.Module"
            && (method.Name.StartsWith("GetType", StringComparison.Ordinal) || method.Name == "GetTypes"))
        {
            return $"Module.{method.Name} — reflection type resolution";
        }

        if (declaring is "System.Reflection.MethodBase" or "System.Reflection.MethodInfo"
            && method.Name == "Invoke")
        {
            return "MethodInfo.Invoke — reflection-based invocation hiding the call target";
        }

        if (declaring == "System.Runtime.InteropServices.NativeLibrary")
        {
            return $"NativeLibrary.{method.Name} — managed native-library loading without a P/Invoke declaration";
        }

        if (declaring == "System.Diagnostics.Process" && method.Name == "Start")
        {
            return "Process.Start — process-boundary egress or command execution";
        }

        return null;
    }

    private static IEnumerable<TypeDefinition> EnumerateAllTypes(IEnumerable<TypeDefinition> types)
    {
        foreach (var type in types)
        {
            yield return type;
            foreach (var nested in EnumerateAllTypes(type.NestedTypes))
            {
                yield return nested;
            }
        }
    }
}
