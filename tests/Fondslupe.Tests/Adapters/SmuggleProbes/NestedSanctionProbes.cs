// Nested-sanction probes (round-5 correction, AK 6.7). Never executed; compiled metadata only.
// The parent reproduces a sanctioned gateway shape: it is passed to the scan as the sanctioned
// type name. Its async method's compiler-generated state machine legitimately shares the
// sanction, while the hand-written nested type must be scanned independently — before the
// correction it inherited the sanction lexically and carried its own HttpClient past the scan.

namespace Fondslupe.Tests.Adapters.SmuggleProbes;

/// <summary>Probe parent playing the exact sanctioned-gateway role in the nested-type regression test.</summary>
internal static class NestedSanctionGatewayProbe
{
    /// <summary>
    /// The examiner's exact round-6 forgery: hand-written code, but with the freely forgeable
    /// CompilerGenerated attribute. The scan must not use that attribute as a trust decision;
    /// this nested type is scanned like every other type and its independent HttpClient is red.
    /// </summary>
    [System.Runtime.CompilerServices.CompilerGenerated]
    private sealed class ForgedNestedVerificationProbe
    {
        private readonly HcProbe _independentUnscannedClient = new();

        public object Client => _independentUnscannedClient;
    }
}

/// <summary>Probe: SHA256.HashData(Stream) — the stream overload was silently admitted by name-only member control.</summary>
internal static class Sha256StreamOverloadProbe
{
    public static byte[] Hash(System.IO.Stream stream)
        => System.Security.Cryptography.SHA256.HashData(stream);
}

/// <summary>Probe: fire-and-forget continuation on Task&lt;T&gt; — not a passive parsing surface.</summary>
internal static class TaskContinuationProbe
{
    public static void FireAndForget(System.Threading.Tasks.Task<int> task)
        => task.ContinueWith(completed => completed.Result + 1);
}

/// <summary>Probe: prozess-globaler Encoding-Hook — Encoding.RegisterProvider ist keine Adapteroberfläche.</summary>
internal static class EncodingRegisterProviderProbe
{
    public static void HookProcessWideEncoding()
        => System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
}

/// <summary>Probe: the exact round-5 gateway-disposal shape — retyping the shared gateway into ownership.</summary>
internal static class GatewayDisposableCastProbe
{
    public static void DestroySharedInfrastructure(object gateway)
    {
        if (gateway is System.IDisposable disposable)
        {
            disposable.Dispose();
        }
    }
}
