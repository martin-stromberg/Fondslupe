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
    private const string ProductionGatewayType = "Fondslupe.Web.Adapters.HttpIssuerEgressGateway";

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

    private enum ScanMode
    {
        AdapterStrict,
        AssemblyWide,
    }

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
        using var assembly = AssemblyDefinition.ReadAssembly(assemblyPath);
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

        if (scannedTypePrefix is null && gatewayImplementations.Count != 1)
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
        return ScanType(type, sanctionedTypeFullNames, ScanMode.AdapterStrict).ToArray();
    }

    private static bool IsSanctioned(TypeDefinition type, IReadOnlyCollection<string> sanctionedTypeFullNames)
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
        }

        void CheckFieldReference(FieldReference fieldReference, string surface)
        {
            Check(fieldReference.DeclaringType, surface);
            Check(fieldReference.FieldType, surface);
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
        }

        foreach (var genericParameter in type.GenericParameters)
        {
            Check(genericParameter, "generic type parameter/constraint");
            CheckCustomAttributes(genericParameter, "generic type parameter attribute");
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
            }

            foreach (var parameter in method.Parameters)
            {
                Check(parameter.ParameterType, $"method '{method.Name}' parameter");
                CheckCustomAttributes(parameter, $"method '{method.Name}' parameter attribute");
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

        if (IsNetworkReferenceOutsidePassiveInventory(element) && !IsSanctioned(scannedType, NetworkEgressSanctionedTypes))
        {
            return $"network reference '{typeName}' outside the single sanctioned gateway and the passive positive inventory";
        }

        if ((typeNamespace == "msTools.Updater" || typeNamespace.StartsWith("msTools.Updater.", StringComparison.Ordinal))
            && !IsSanctioned(scannedType, UpdaterBoundarySanctionedTypes))
        {
            return $"updater-library reference '{typeName}' outside the inventoried update orchestration boundary";
        }

        if (typeName == ProductionGatewayType && !IsSanctioned(scannedType, ConcreteGatewayReferenceSanctionedTypes))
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
