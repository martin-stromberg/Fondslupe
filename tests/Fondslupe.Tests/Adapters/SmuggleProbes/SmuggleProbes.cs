using System.Text;

namespace Fondslupe.Tests.Adapters.SmuggleProbes;

// Regression probes for the assembly-metadata scan (acceptance round 2, AK 6.7). These types
// reproduce the examiner's exact smuggle probe — cross-file global alias + direct HTTP
// instantiation + composed process start + WinHTTP P/Invoke — as COMPILED artifacts. They are
// never executed; they exist so the scan proves its detection power against real IL, not
// against source strings. They compile exactly the way the examiner's injection compiled.

/// <summary>Probe 1: direct HTTP egress through the cross-file global alias — textually invisible in this file.</summary>
internal static class HttpEgressProbe
{
    public static object CreateClient()
        => new HcProbe();
}

/// <summary>Probe 2: composed process start — command name assembled character by character.</summary>
internal static class ProcessEgressProbe
{
    public static void StartDownload()
    {
        var command = new StringBuilder();
        foreach (var character in new[] { 'c', 'u', 'r', 'l' })
        {
            command.Append(character);
        }

        var process = new System.Diagnostics.Process
        {
            StartInfo = new System.Diagnostics.ProcessStartInfo
            {
                FileName = command.ToString(),
                Arguments = "urn:probe:payload",
            },
        };
        process.Start();
    }
}

/// <summary>Probe 3: WinHTTP P/Invoke — native interop bypassing every managed network type.</summary>
internal static class PInvokeEgressProbe
{
    [System.Runtime.InteropServices.DllImport("winhttp.dll", SetLastError = true)]
    private static extern bool WinHttpCloseHandle(System.IntPtr internetHandle);
}

/// <summary>Probe 4: reflection-based dynamic loading chain.</summary>
internal static class ReflectionEgressProbe
{
    public static object? LoadAndActivate()
    {
        var type = System.Type.GetType("System.Net.Web" + "Client");
        return type is null ? null : System.Activator.CreateInstance(type);
    }
}

/// <summary>Negative control: the legitimate adapter shape — gateway interface only, pure parsing logic.</summary>
internal static class LegitimateAdapterProbe
{
    public static async Task<int> RetrieveAsync(Fondslupe.Web.Adapters.IIssuerEgressGateway gateway)
    {
        var response = await gateway.GetAsync(new System.Uri("urn:fixture:probe"), CancellationToken.None);
        return response.StatusCode + new[] { 0 }.Select(static value => value).Sum();
    }
}

/// <summary>
/// Transitive-hull probe root: the dangerous framework facade is not referenced by this type at
/// all, only by a helper in another namespace. The positive scan must follow that own-assembly
/// reference instead of stopping at the adapter namespace boundary.
/// </summary>
internal static class TransitiveXmlFacadeRootProbe
{
    public static object? Fetch(System.Uri uri)
        => Fondslupe.Web.Infrastructure.XmlFacadeEgressHelperProbe.Fetch(uri);
}

/// <summary>Probe: a type may be positive-listed while individual non-inventory members remain forbidden.</summary>
internal static class MemberControlledUriProbe
{
    public static bool IsFile(System.Uri uri)
        => uri.IsFile;
}

/// <summary>Probe: a non-inventory generic member on member-controlled Array must expose generic arity and return type in the signature evidence.</summary>
internal static class GenericMemberSignatureProbe
{
    public static object Wrap(byte[] bytes)
        => System.Array.AsReadOnly(bytes);
}
