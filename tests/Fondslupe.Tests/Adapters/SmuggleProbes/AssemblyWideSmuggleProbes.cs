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
