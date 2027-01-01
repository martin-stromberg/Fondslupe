using System.Diagnostics;
using System.Net;

namespace Fondslupe.Web.Adapters;

/// <summary>
/// The single production network location for issuer egress. Every adapter retrieval in the
/// application passes through this class. It enforces HTTPS without userinfo, performs no
/// redirects and no retries, bounds the response size, serializes issuer requests process-wide
/// (no parallel mass queries) and logs start, status, byte count and duration of every request.
/// </summary>
public sealed class HttpIssuerEgressGateway : IIssuerEgressGateway, IDisposable
{
    /// <summary>Maximum accepted response size: 32 MiB. Holdings files are far below this bound.</summary>
    internal const int MaxResponseBytes = 32 * 1024 * 1024;

    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(60);

    private readonly HttpClient _client;
    private readonly SemaphoreSlim _serialization = new(1, 1);
    private readonly ILogger<HttpIssuerEgressGateway> _logger;

    /// <summary>Initializes the gateway with its single internally managed HTTP client.</summary>
    public HttpIssuerEgressGateway(ILogger<HttpIssuerEgressGateway> logger)
    {
        _logger = logger;
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = false,
            AutomaticDecompression = DecompressionMethods.None,
        };
        _client = new HttpClient(handler, disposeHandler: true)
        {
            Timeout = RequestTimeout,
        };
    }

    /// <inheritdoc />
    public Task<IssuerEgressResponse> GetAsync(Uri url, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(url);
        if (!string.Equals(url.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            throw new IssuerEgressException("egress-policy-violation", "Issuer egress requires HTTPS.");
        }

        if (!string.IsNullOrEmpty(url.UserInfo))
        {
            throw new IssuerEgressException("egress-policy-violation", "Issuer egress URLs must not carry user information.");
        }

        // Decision record (Schritt-6 end round, owner-confirmed 2026-01): deliberately no
        // async/await implementation. Two options were weighed:
        // (a) async/await: would lower the network implementation into compiler-generated nested
        //     state-machine types. Those types are scanned, but they can only pass by INHERITING
        //     the gateway's network sanction through the unspeakable-name compiler-lowering
        //     mechanism — the exact trust transfer whose hand-written-forgery hardening cost
        //     correction rounds 5-7. Reopening it for the single most security-critical class
        //     buys scalability this design never uses.
        // (b) synchronous Send (chosen): thread occupation is bounded by design — issuer
        //     retrieval is serialized process-wide through this very semaphore, so at most ONE
        //     network request is ever in flight, lasting at most the 60-second timeout with
        //     cancellation checked before every 80 KiB read block. Concurrent callers queue at
        //     the semaphore; issuer retrieval is a low-frequency operation (single-ISIN lazy
        //     retrieval and batch refresh, no mass parallel queries per AK 6.4), so realistically
        //     zero to two threads are ever blocked, and never unboundedly: the threadpool grows
        //     to absorb the rare overlap. There is no sync-over-async deadlock surface because
        //     the implementation is genuinely synchronous end to end — no .Result or
        //     GetAwaiter().GetResult() over async machinery anywhere in the chain.
        // The residual blocking cost is therefore a documented, bounded operating decision,
        // while the async alternative would permanently widen the scan trust surface of the
        // one type whose minimal surface is the core evidence of AK 6.7.
        _serialization.Wait(cancellationToken);
        try
        {
            var stopwatch = Stopwatch.StartNew();
            _logger.LogInformation("Issuer egress started for {EgressHost}{EgressPath}", url.Host, url.AbsolutePath);
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                using var response = _client.Send(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                var body = ReadBounded(response, cancellationToken);
                stopwatch.Stop();
                _logger.LogInformation(
                    "Issuer egress completed for {EgressHost}{EgressPath}: status {EgressStatus}, {EgressBytes} bytes in {EgressDurationMs} ms",
                    url.Host,
                    url.AbsolutePath,
                    (int)response.StatusCode,
                    body.Length,
                    stopwatch.ElapsedMilliseconds);
                return Task.FromResult(new IssuerEgressResponse((int)response.StatusCode, body, response.Content.Headers.ContentType?.MediaType));
            }
            catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
            {
                throw new IssuerEgressException("egress-timeout", "The issuer endpoint did not answer inside the gateway timeout.", exception);
            }
            catch (HttpRequestException exception)
            {
                throw new IssuerEgressException("egress-connection-failed", "The issuer endpoint could not be reached.", exception);
            }
        }
        finally
        {
            _serialization.Release();
        }
    }

    private static byte[] ReadBounded(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        using var stream = response.Content.ReadAsStream();
        using var memory = new MemoryStream();
        var buffer = new byte[81920];
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var read = stream.Read(buffer, 0, buffer.Length);
            if (read == 0)
            {
                break;
            }

            if (memory.Length + read > MaxResponseBytes)
            {
                throw new IssuerEgressException("egress-response-too-large", "The issuer response exceeded the gateway size limit.");
            }

            memory.Write(buffer, 0, read);
        }

        return memory.ToArray();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _client.Dispose();
        _serialization.Dispose();
    }
}
