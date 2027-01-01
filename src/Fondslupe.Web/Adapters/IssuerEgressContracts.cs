namespace Fondslupe.Web.Adapters;

/// <summary>Raw response of one issuer egress GET request.</summary>
/// <param name="StatusCode">The HTTP status code returned by the issuer endpoint.</param>
/// <param name="Body">The complete response body, bounded by the gateway size limit.</param>
/// <param name="ContentType">The declared content type, when delivered.</param>
public sealed record IssuerEgressResponse(int StatusCode, byte[] Body, string? ContentType);

/// <summary>Controlled transport-level failure of the egress gateway (timeout, connection failure, policy violation).</summary>
public sealed class IssuerEgressException : Exception
{
    /// <summary>Initializes a controlled egress failure.</summary>
    public IssuerEgressException(string errorCode, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        ErrorCode = errorCode;
    }

    /// <summary>Gets the stable machine-readable error code.</summary>
    public string ErrorCode { get; }
}

/// <summary>
/// The single issuer egress gateway. Every adapter network access must go through this seam;
/// adapters never construct their own network clients. One call performs exactly one HTTP GET.
/// </summary>
public interface IIssuerEgressGateway
{
    /// <summary>Performs exactly one HTTP GET against the issuer URL without retries or redirects.</summary>
    /// <param name="url">The HTTPS issuer URL.</param>
    /// <param name="cancellationToken">Cancellation for the caller.</param>
    /// <returns>The raw response including non-success status codes.</returns>
    Task<IssuerEgressResponse> GetAsync(Uri url, CancellationToken cancellationToken = default);
}
