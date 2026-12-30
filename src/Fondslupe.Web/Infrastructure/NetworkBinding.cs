using System.Net;

namespace Fondslupe.Web.Infrastructure;

/// <summary>
/// Computes the effective Kestrel bind addresses. The secure default is loopback-only;
/// binding to LAN or wildcard addresses requires an explicit configuration decision and
/// produces a visible startup warning.
/// </summary>
public static class NetworkBinding
{
    /// <summary>Default TCP port when the application is not hosted behind IIS.</summary>
    public const int DefaultPort = 5080;

    /// <summary>Determines whether the process runs under IIS (in-process or behind the ASP.NET Core Module).</summary>
    public static bool IsRunningUnderIIS()
    {
        return !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ASPNETCORE_IIS_PHYSICAL_PATH"))
            || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ASPNETCORE_IIS_HTTPAUTH"))
            || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ASPNETCORE_PORT"));
    }

    /// <summary>
    /// Resolves the bind addresses from configuration. Returns the loopback defaults when
    /// nothing is configured. Never returns a non-loopback address unless it was explicitly configured.
    /// </summary>
    public static IReadOnlyList<string> ResolveBindAddresses(IConfiguration configuration)
    {
        var portValue = configuration["Fondslupe:Port"];
        var port = int.TryParse(portValue, out var parsed) && parsed > 0 && parsed < 65536 ? parsed : DefaultPort;

        var configured = configuration["Fondslupe:BindAddresses"];
        if (string.IsNullOrWhiteSpace(configured))
        {
            return new[]
            {
                $"http://127.0.0.1:{port}",
                $"http://[::1]:{port}",
            };
        }

        return configured
            .Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(NormalizePortInAddress)
            .ToArray();

        string NormalizePortInAddress(string address)
        {
            // Allow operators to write a bare address like "http://0.0.0.0" and fill in the configured port.
            if (Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.Port == -1)
            {
                var builder = new UriBuilder(uri) { Port = port };
                return builder.Uri.ToString().TrimEnd('/');
            }

            return address;
        }
    }

    /// <summary>Determines whether every address in the list binds exclusively to a loopback interface.</summary>
    public static bool IsLoopbackOnly(IEnumerable<string> addresses)
    {
        foreach (var address in addresses)
        {
            if (!Uri.TryCreate(address, UriKind.Absolute, out var uri))
            {
                return false;
            }

            if (uri.Host is "localhost")
            {
                continue;
            }

            if (!IPAddress.TryParse(uri.Host, out var ip) || !IPAddress.IsLoopback(ip))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Builds the operator-facing warning emitted when a non-loopback binding is in effect.</summary>
    public static string BuildNonLoopbackWarning(IEnumerable<string> addresses)
    {
        return "WARNING: Fondslupe is configured to bind to non-loopback addresses: "
            + string.Join(", ", addresses)
            + ". This is only supported as a deliberate, documented operator decision (see docs/installation/installation.md). "
            + "Terminate TLS at a reverse proxy and never expose the service publicly without one.";
    }
}
