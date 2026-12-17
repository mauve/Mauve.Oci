using System.Net;
using System.Net.Http.Headers;

namespace Mauve.Oci;

/// <summary>Single-attempt HTTPS requests to an OCI registry with automatic redirects disabled.</summary>
public sealed class OciRegistryTransport : IDisposable
{
    private readonly HttpClient _client;
    private readonly bool _ownsClient;

    /// <summary>Creates a transport that owns its HTTP client.</summary>
    public OciRegistryTransport(TimeSpan timeout) : this(timeout, null)
    {
    }

    /// <summary>
    /// Creates a transport with an optional connection callback. Callers using a callback
    /// must enforce their address policy on every connection and honor cancellation.
    /// TLS authentication remains the responsibility of the HTTP handler.
    /// </summary>
    public OciRegistryTransport(
        TimeSpan timeout,
        Func<SocketsHttpConnectionContext, CancellationToken, ValueTask<Stream>>? connectCallback)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(timeout, TimeSpan.Zero);

        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            ConnectTimeout = timeout,
            AutomaticDecompression = DecompressionMethods.None,
            UseCookies = false,
            UseProxy = false,
            ConnectCallback = connectCallback
        };
        try
        {
            _client = new HttpClient(handler, disposeHandler: true)
            {
                Timeout = timeout,
                DefaultRequestVersion = HttpVersion.Version11,
                DefaultVersionPolicy = HttpVersionPolicy.RequestVersionExact
            };
        }
        catch
        {
            handler.Dispose();
            throw;
        }

        _ownsClient = true;
    }

    // The Fleet adapter supplies an already-configured client with redirects disabled.
    internal OciRegistryTransport(HttpClient client)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
    }

    /// <summary>
    /// Sends one request and returns its response without following redirects.
    /// The caller owns the response, validates its status and redirect target, and is
    /// responsible for binding any authorization to a trusted origin and applying a deadline
    /// while reading the response body.
    /// </summary>
    public async ValueTask<HttpResponseMessage> GetAsync(
        Uri uri,
        OciRegistryRequestKind kind,
        Func<AuthenticationHeaderValue?>? authorize,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(uri);
        if (!uri.IsAbsoluteUri || uri.Scheme != Uri.UriSchemeHttps ||
            uri.UserInfo.Length != 0 || uri.Fragment.Length != 0)
        {
            throw new ArgumentException("OCI requests require an absolute HTTPS URI without userinfo or a fragment.", nameof(uri));
        }

        if (kind is not (OciRegistryRequestKind.Manifest or OciRegistryRequestKind.Blob or OciRegistryRequestKind.Token))
        {
            throw new ArgumentOutOfRangeException(nameof(kind));
        }

        cancellationToken.ThrowIfCancellationRequested();
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        if (kind == OciRegistryRequestKind.Manifest)
        {
            request.Headers.Accept.ParseAdd(
                $"{OciManifest.ImageManifestMediaType}, {OciManifest.DockerManifestMediaType}, " +
                $"{OciManifest.ImageIndexMediaType}, {OciManifest.DockerManifestListMediaType}");
        }

        request.Headers.Authorization = authorize?.Invoke();

        var response = await _client.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken).ConfigureAwait(false);
        if (response.RequestMessage is { } originatingRequest)
        {
            originatingRequest.Headers.Authorization = null;
        }

        return response;
    }

    /// <summary>Disposes the underlying HTTP client when this transport owns it.</summary>
    public void Dispose()
    {
        if (_ownsClient)
        {
            _client.Dispose();
        }
    }
}

/// <summary>The kind of registry request being sent.</summary>
public enum OciRegistryRequestKind
{
    /// <summary>A manifest request.</summary>
    Manifest,

    /// <summary>A blob request.</summary>
    Blob,

    /// <summary>A token endpoint request.</summary>
    Token
}
