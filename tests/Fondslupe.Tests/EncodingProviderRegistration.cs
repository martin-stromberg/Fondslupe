using System.Runtime.CompilerServices;
using System.Text;

namespace Fondslupe.Tests;

/// <summary>
/// Registers the legacy code-page provider once for the test process. Production registers it in
/// the composition root (Program); the adapter itself must never hold that process-global hook,
/// which the adapter metadata scan enforces. Tests construct parsing components directly and
/// therefore perform the same one-time registration here.
/// </summary>
internal static class EncodingProviderRegistration
{
    [ModuleInitializer]
    internal static void Register()
        => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
}
