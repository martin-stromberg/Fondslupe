// Assembly-wide round-6 regression fixture. The full type name deliberately equals the production
// gateway name: the test assembly can therefore reproduce the examiner's exact injection position.
// The hand-written nested type carries the freely forgeable CompilerGenerated attribute; the
// network backstop must scan it instead of inheriting the exact gateway's network permission.

namespace Fondslupe.Web.Adapters;

/// <summary>Compiled stand-in at the exact production gateway metadata position; never executed.</summary>
public sealed class HttpIssuerEgressGateway
{
    /// <summary>Exact examiner forgery shape: hand-written nested type plus forgeable compiler attribute plus independent HttpClient.</summary>
    [System.Runtime.CompilerServices.CompilerGenerated]
    private sealed class ForgedNestedVerificationProbe
    {
        private readonly System.Net.Http.HttpClient _independentUnscannedClient = new();

        public object Client => _independentUnscannedClient;
    }
}
