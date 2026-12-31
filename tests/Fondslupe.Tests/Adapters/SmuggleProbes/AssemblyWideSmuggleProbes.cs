// Final-round regression probes (acceptance round 3, AK 6.7). Their namespace deliberately
// reproduces the examiner's helper-type location outside Fondslupe.Web.Adapters. The types live
// in the test assembly only and are never executed; they prove that the assembly-wide metadata
// scan no longer depends on adapter-namespace discipline.

namespace Fondslupe.Web.Infrastructure;

/// <summary>Probe: executable managed HTTP egress hidden in an Infrastructure helper type through the cross-file global alias.</summary>
internal static class AssemblyWideHttpHelperProbe
{
    public static object CreateClient()
        => new HcProbe();
}

/// <summary>Probe: native library loading through the managed NativeLibrary surface, without any DllImport attribute.</summary>
internal static class AssemblyWideNativeLibraryProbe
{
    public static bool TryLoadComposedNativeLibrary()
    {
        var libraryName = new string(new[] { 'c', 'u', 'r', 'l' });
        if (!System.Runtime.InteropServices.NativeLibrary.TryLoad(libraryName, out var library))
        {
            return false;
        }

        var export = System.Runtime.InteropServices.NativeLibrary.GetExport(library, "curl_easy_init");
        System.Runtime.InteropServices.NativeLibrary.Free(library);
        return export != System.IntPtr.Zero;
    }
}

/// <summary>
/// Exact final-verification probe shape: no direct System.Net metadata reference exists here.
/// The private gateway client is reached through FieldInfo.GetValue and GetAsync is invoked through
/// a compiled expression tree. The probe is intentionally never executed; its compiled metadata is
/// the scan surface being proven.
/// </summary>
internal static class AssemblyWideReflectionExpressionProbe
{
    public static object BuildHiddenGetAsyncInvoker(object gateway)
    {
        var clientField = gateway.GetType().GetField(
            "_client",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        var client = clientField!.GetValue(gateway);
        var getAsync = client!.GetType().GetMethod("GetAsync", new[] { typeof(System.Uri) });
        var headersProperty = client.GetType().GetProperty("DefaultRequestHeaders");
        _ = headersProperty!.GetValue(client);
        _ = getAsync!.Invoke(client, new object?[] { null });
        var instance = System.Linq.Expressions.Expression.Parameter(typeof(object), "client");
        var uri = System.Linq.Expressions.Expression.Parameter(typeof(System.Uri), "uri");
        var call = System.Linq.Expressions.Expression.Call(
            System.Linq.Expressions.Expression.Convert(instance, getAsync!.DeclaringType!),
            getAsync,
            uri);
        var lambda = System.Linq.Expressions.Expression.Lambda<System.Func<object, System.Uri, object>>(
            System.Linq.Expressions.Expression.Convert(call, typeof(object)),
            instance,
            uri);
        return lambda.Compile();
    }
}

/// <summary>Probe: raw reinterpretation and unmanaged-memory indirection without any network type reference.</summary>
internal static class AssemblyWideUnsafeMarshalProbe
{
    public static object ReinterpretObject(object value)
        => System.Runtime.CompilerServices.Unsafe.As<object, byte[]>(ref value)!;

    public static System.IntPtr AllocateUnmanagedMemory()
        => System.Runtime.InteropServices.Marshal.AllocHGlobal(1);

    public static int ReinterpretBytes(byte[] bytes)
        => System.Runtime.InteropServices.MemoryMarshal.Cast<byte, int>(bytes)[0];

    public static object CreateHandle(object value)
        => System.Runtime.InteropServices.GCHandle.Alloc(value);
}

/// <summary>Probe: non-HTTP egress capability must not depend on an enumerable client-type denylist.</summary>
internal static class AssemblyWidePingProbe
{
    public static object CreatePing()
        => new System.Net.NetworkInformation.Ping();
}

/// <summary>Probe shell whose dangerous capability exists only in a generic argument.</summary>
internal sealed class AssemblyWideGenericShell<T>
{
    public T? HiddenCapability { get; set; }
}

/// <summary>Probe: HttpClient carried solely as the generic argument of an otherwise neutral shell type.</summary>
internal static class AssemblyWideGenericInstantiationProbe
{
    private static readonly AssemblyWideGenericShell<System.Net.Http.HttpClient> Shell = new();

    public static object? HiddenClient => Shell.HiddenCapability;
}

/// <summary>Attribute used only to carry a type reference in custom-attribute metadata.</summary>
internal sealed class AssemblyWideTypeCarrierAttribute : System.Attribute
{
    /// <summary>Gets the type carried solely as attribute metadata.</summary>
    public System.Type? Type { get; init; }
}

/// <summary>Probe: HttpClient exists only inside a typeof() custom-attribute named argument.</summary>
[AssemblyWideTypeCarrier(Type = typeof(System.Net.Http.HttpClient))]
internal static class AssemblyWideAttributeTypeProbe
{
}

/// <summary>
/// Owner-decided final probe: framework-mediated HTTP egress without any System.Net metadata.
/// The type is never executed; its compiled metadata proves that the adapter positive list rejects
/// XmlUrlResolver even though the forbidden-surface scan sees no network namespace here.
/// </summary>
internal static class XmlFacadeEgressHelperProbe
{
    public static object? Fetch(System.Uri uri)
        => new System.Xml.XmlUrlResolver().GetEntity(uri, null, typeof(System.IO.Stream));
}
