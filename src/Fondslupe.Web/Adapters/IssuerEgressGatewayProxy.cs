namespace Fondslupe.Web.Adapters;

/// <summary>
/// Non-disposable delegation boundary handed to issuer adapters. The production HTTP gateway owns
/// network resources and remains owned by the dependency-injection container; adapters receive only
/// this proxy. Because the proxy itself implements no ownership or disposal contract, no cast —
/// direct, pattern-based or through generic type erasure — can turn the object an adapter receives
/// into <see cref="IDisposable" /> and destroy the shared infrastructure.
/// </summary>
public sealed class IssuerEgressGatewayProxy : IIssuerEgressGateway
{
    private readonly IIssuerEgressGateway _inner;

    /// <summary>Initializes the non-disposable delegation boundary around the container-owned gateway.</summary>
    public IssuerEgressGatewayProxy(IIssuerEgressGateway inner)
    {
        ArgumentNullException.ThrowIfNull(inner);
        _inner = inner;
    }

    /// <inheritdoc />
    public Task<IssuerEgressResponse> GetAsync(Uri url, CancellationToken cancellationToken = default)
        => _inner.GetAsync(url, cancellationToken);
}
