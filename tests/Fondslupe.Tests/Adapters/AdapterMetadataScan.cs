using Mono.Cecil;
using Mono.Cecil.Cil;

namespace Fondslupe.Tests.Adapters;

/// <summary>
/// Assembly-metadata egress scan — the primary evidence of AK 6.7. Unlike any source-text scan
/// this operates on the compiled assembly, where every source-level indirection is already
/// resolved by the compiler: global or local aliases, using-static imports, fully qualified
/// names, whitespace obfuscation and cross-file declarations all compile to the exact same
/// metadata references, so none of them can hide a forbidden API. The scan walks every type
/// (including compiler-generated nested types for lambdas, closures and state machines), every
/// field, every method signature and every IL instruction, and it inspects P/Invoke directly at
/// the method attribute level — native interop has no place in adapter code and is visible in
/// metadata regardless of how the import was declared.
/// </summary>
internal static class AdapterMetadataScan
{
    /// <summary>
    /// Scans one compiled assembly for adapter-scope egress violations. Every type inside
    /// <paramref name="adapterNamespacePrefix"/> except the explicitly sanctioned types must not
    /// reference network, process, dynamic-loading or native-interop surface at all.
    /// </summary>
    public static IReadOnlyList<string> FindAdapterViolations(
        string assemblyPath,
        string adapterNamespacePrefix,
        params string[] sanctionedTypeFullNames)
    {
        using var assembly = AssemblyDefinition.ReadAssembly(assemblyPath);
        var violations = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var type in EnumerateAllTypes(assembly.MainModule.Types))
        {
            // Nested types (lambdas, closures, state machines) carry the declaring type's full
            // name as prefix plus '/', so the namespace-prefix match automatically covers every
            // compiler-generated helper type of an adapter as well.
            if (!type.FullName.StartsWith(adapterNamespacePrefix, StringComparison.Ordinal))
            {
                continue;
            }

            if (IsSanctioned(type, sanctionedTypeFullNames))
            {
                continue;
            }

            foreach (var violation in ScanType(type, sanctionedTypeFullNames))
            {
                violations.Add($"{type.FullName}: {violation}");
            }
        }

        return violations.ToArray();
    }

    /// <summary>
    /// Assembly-wide backstops, independent of any namespace discipline: native interop is
    /// forbidden in the whole production assembly (every legitimate runtime service is reachable
    /// through managed APIs; P/Invoke in application code is a scan-bypass vehicle), and exactly
    /// one implementation of the egress gateway interface may exist — a second implementation
    /// beside the sanctioned single gateway is precisely the bypass AK 6.7 forbids.
    /// </summary>
    public static IReadOnlyList<string> FindAssemblyWideViolations(string assemblyPath, string gatewayInterfaceFullName)
    {
        using var assembly = AssemblyDefinition.ReadAssembly(assemblyPath);
        var violations = new List<string>();
        var gatewayImplementations = new List<string>();

        foreach (var type in EnumerateAllTypes(assembly.MainModule.Types))
        {
            if (!type.IsInterface && type.Interfaces.Any(face => face.InterfaceType.FullName == gatewayInterfaceFullName))
            {
                gatewayImplementations.Add(type.FullName);
            }

            foreach (var method in type.Methods)
            {
                if (method.IsPInvokeImpl)
                {
                    violations.Add($"{type.FullName}.{method.Name}: P/Invoke declaration in the production assembly");
                }
            }
        }

        if (gatewayImplementations.Count != 1)
        {
            violations.Add(
                $"Expected exactly one implementation of {gatewayInterfaceFullName}, found {gatewayImplementations.Count}: {string.Join(", ", gatewayImplementations)}");
        }

        return violations;
    }

    /// <summary>Detects whether one compiled type carries any forbidden reference. Regression-probe entry point.</summary>
    public static IReadOnlyList<string> ScanSingleType(string assemblyPath, string typeFullName, params string[] sanctionedTypeFullNames)
    {
        using var assembly = AssemblyDefinition.ReadAssembly(assemblyPath);
        var type = EnumerateAllTypes(assembly.MainModule.Types).FirstOrDefault(candidate => candidate.FullName == typeFullName);
        Assert.NotNull(type);
        return ScanType(type, sanctionedTypeFullNames).ToArray();
    }

    private static bool IsSanctioned(TypeDefinition type, string[] sanctionedTypeFullNames)
    {
        for (var current = type; current is not null; current = current.DeclaringType)
        {
            if (sanctionedTypeFullNames.Contains(current.FullName, StringComparer.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static IEnumerable<string> ScanType(TypeDefinition type, string[] sanctionedTypeFullNames)
    {
        var violations = new SortedSet<string>(StringComparer.Ordinal);

        void Check(TypeReference? reference, string surface)
        {
            if (reference is null)
            {
                return;
            }

            var description = DescribeForbiddenReference(reference, sanctionedTypeFullNames);
            if (description is not null)
            {
                violations.Add($"{surface}: {description}");
            }
        }

        foreach (var field in type.Fields)
        {
            Check(field.FieldType, $"field '{field.Name}'");
        }

        foreach (var method in type.Methods)
        {
            if (method.IsPInvokeImpl)
            {
                violations.Add($"method '{method.Name}': P/Invoke declaration (native interop bypass)");
            }

            Check(method.ReturnType, $"method '{method.Name}' return type");
            foreach (var parameter in method.Parameters)
            {
                Check(parameter.ParameterType, $"method '{method.Name}' parameter");
            }

            if (!method.HasBody)
            {
                continue;
            }

            foreach (var instruction in method.Body.Instructions)
            {
                switch (instruction.Operand)
                {
                    case MethodReference methodReference:
                        Check(methodReference.DeclaringType, $"method '{method.Name}' IL {instruction.Offset:x4}");
                        Check(methodReference.ReturnType, $"method '{method.Name}' IL {instruction.Offset:x4}");
                        var forbiddenMethod = DescribeForbiddenMethod(methodReference);
                        if (forbiddenMethod is not null)
                        {
                            violations.Add($"method '{method.Name}' IL {instruction.Offset:x4}: {forbiddenMethod}");
                        }

                        break;
                    case FieldReference fieldReference:
                        Check(fieldReference.DeclaringType, $"method '{method.Name}' IL {instruction.Offset:x4}");
                        Check(fieldReference.FieldType, $"method '{method.Name}' IL {instruction.Offset:x4}");
                        break;
                    case TypeReference typeReference:
                        Check(typeReference, $"method '{method.Name}' IL {instruction.Offset:x4}");
                        break;
                }
            }
        }

        return violations.ToArray();
    }

    private static string? DescribeForbiddenReference(TypeReference reference, string[] sanctionedTypeFullNames)
    {
        var typeName = reference.GetElementType().FullName;
        var typeNamespace = reference.GetElementType().Namespace ?? string.Empty;

        if (typeNamespace == "System.Net" || typeNamespace.StartsWith("System.Net.", StringComparison.Ordinal))
        {
            return $"network namespace reference '{typeName}' — adapters receive the egress gateway interface and never touch System.Net";
        }

        if (typeName == "System.Diagnostics.Process" || typeName == "System.Diagnostics.ProcessStartInfo")
        {
            return $"process-boundary reference '{typeName}' — process egress has no place in issuer adapters";
        }

        // Dynamic LOADING surface only — not ordinary type introspection: typeof() and
        // instance.GetType() are ordinary C# (also used in error messages) and load nothing,
        // while the compile-time type they inspect would itself be caught above. The loading
        // surface is the Assembly type, Reflection.Emit and the assembly-load context.
        if (typeName == "System.Reflection.Assembly"
            || typeName == "System.Reflection.Module"
            || typeNamespace == "System.Reflection.Emit"
            || typeNamespace.StartsWith("System.Reflection.Emit.", StringComparison.Ordinal)
            || typeNamespace == "System.Runtime.Loader")
        {
            return $"reflection/dynamic-loading reference '{typeName}'";
        }

        if (typeNamespace == "Microsoft.CSharp.RuntimeBinder" || typeName == "System.Runtime.CompilerServices.CallSite")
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

    private static string? DescribeForbiddenMethod(MethodReference method)
    {
        var declaring = method.DeclaringType?.GetElementType().FullName ?? string.Empty;
        if (declaring == "System.Type" && method.Name == "GetType")
        {
            return "Type.GetType — runtime-composed type resolution";
        }

        if (declaring == "System.Activator" && method.Name.StartsWith("CreateInstance", StringComparison.Ordinal))
        {
            return "Activator.CreateInstance — dynamic activation";
        }

        if (declaring.StartsWith("System.Reflection.Assembly", StringComparison.Ordinal)
            && method.Name.StartsWith("Load", StringComparison.Ordinal))
        {
            return "Assembly.Load — dynamic assembly loading";
        }

        if (declaring is "System.Reflection.MethodBase" or "System.Reflection.MethodInfo"
            && method.Name == "Invoke")
        {
            return "MethodInfo.Invoke — reflection-based invocation hiding the call target";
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
