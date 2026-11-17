using System.Net;
using System.Net.Http.Headers;

namespace Mauve.Oci;

/// <summary>Anonymous, repository-scoped registry requests with a single Bearer challenge exchange.</summary>
public sealed class OciAnonymousPullSession
{
    private const int MaximumRedirects = 3;
    private const string OciImageConfigMediaType = "application/vnd.oci.image.config.v1+json";
    private const string DockerImageConfigMediaType = "application/vnd.docker.container.image.v1+json";
    private readonly OciRegistryTransport _transport;
    private readonly Uri _registryOrigin;
    private readonly string _repository;
    private readonly Func<Uri, bool> _isTrustedRealm;
    private readonly int _maximumTokenResponseBytes;
    private readonly TimeSpan _tokenTimeout;
    private readonly TimeSpan _metadataTimeout;

    /// <summary>
    /// Creates a session for a validated registry and repository. The transport must apply
    /// the caller's connection address policy. The realm predicate must authorize token
    /// services for this registry; the caller must also impose request and body deadlines.
    /// </summary>
    public OciAnonymousPullSession(
        OciRegistryTransport transport,
        string registryAndRepository,
        Func<Uri, bool> isTrustedRealm)
        : this(transport, registryAndRepository, isTrustedRealm, OciTokenExchange.MaximumResponseBytes)
    {
    }

    /// <summary>
    /// Creates a session with a caller-selected token response bound, not exceeding the
    /// maximum supported by <see cref="OciTokenExchange"/>. The caller must enforce
    /// realm and address policy and deadlines as for the other constructor.
    /// </summary>
    public OciAnonymousPullSession(
        OciRegistryTransport transport,
        string registryAndRepository,
        Func<Uri, bool> isTrustedRealm,
        int maximumTokenResponseBytes)
        : this(transport, registryAndRepository, isTrustedRealm, maximumTokenResponseBytes, Timeout.InfiniteTimeSpan)
    {
    }

    /// <summary>
    /// Creates a session with a bounded token exchange, including reading its response.
    /// The caller still enforces the registry and address policies and other request deadlines.
    /// </summary>
    public OciAnonymousPullSession(
        OciRegistryTransport transport,
        string registryAndRepository,
        Func<Uri, bool> isTrustedRealm,
        int maximumTokenResponseBytes,
        TimeSpan tokenTimeout)
        : this(transport, registryAndRepository, isTrustedRealm, maximumTokenResponseBytes, tokenTimeout,
            Timeout.InfiniteTimeSpan)
    {
    }

    /// <summary>
    /// Creates a session with separate token and per-metadata-request deadlines.
    /// Metadata deadlines cover headers and body reads, including authentication.
    /// The caller still enforces a deadline for each raw blob transfer.
    /// </summary>
    public OciAnonymousPullSession(
        OciRegistryTransport transport,
        string registryAndRepository,
        Func<Uri, bool> isTrustedRealm,
        int maximumTokenResponseBytes,
        TimeSpan tokenTimeout,
        TimeSpan metadataTimeout)
    {
        ArgumentNullException.ThrowIfNull(transport);
        ArgumentNullException.ThrowIfNull(isTrustedRealm);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumTokenResponseBytes);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maximumTokenResponseBytes, OciTokenExchange.MaximumResponseBytes);
        if (tokenTimeout != Timeout.InfiniteTimeSpan && (tokenTimeout <= TimeSpan.Zero || tokenTimeout > TimeSpan.FromDays(1)))
        {
            throw new ArgumentOutOfRangeException(nameof(tokenTimeout));
        }
        if (metadataTimeout != Timeout.InfiniteTimeSpan && (metadataTimeout <= TimeSpan.Zero || metadataTimeout > TimeSpan.FromDays(1)))
        {
            throw new ArgumentOutOfRangeException(nameof(metadataTimeout));
        }
        if (registryAndRepository is null || registryAndRepository.Length > 512 ||
            !OciImageReference.TryParse(registryAndRepository + "@sha256:" + new string('0', 64), out _))
        {
            throw new ArgumentException("OCI registry and repository were invalid.", nameof(registryAndRepository));
        }

        var slash = registryAndRepository.IndexOf('/', StringComparison.Ordinal);
        _registryOrigin = new Uri("https://" + registryAndRepository[..slash] + "/");
        _repository = registryAndRepository[(slash + 1)..];
        _transport = transport;
        _isTrustedRealm = isTrustedRealm;
        _maximumTokenResponseBytes = maximumTokenResponseBytes;
        _tokenTimeout = tokenTimeout;
        _metadataTimeout = metadataTimeout;
    }

    /// <summary>
    /// Requests one manifest or blob by digest. Responses are owned by the caller, which
    /// must validate status, size and digest before use or publication. Tokens are not cached;
    /// each request can perform at most one anonymous challenge exchange.
    /// </summary>
    public async ValueTask<HttpResponseMessage> GetAsync(
        string digest,
        OciRegistryRequestKind kind,
        CancellationToken cancellationToken = default)
    {
        OciDigest.Validate(digest);
        var resource = kind switch
        {
            OciRegistryRequestKind.Manifest => "manifests",
            OciRegistryRequestKind.Blob => "blobs",
            OciRegistryRequestKind.Token => throw new ArgumentOutOfRangeException(nameof(kind)),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        cancellationToken.ThrowIfCancellationRequested();
        var uri = new Uri(_registryOrigin, $"v2/{_repository}/{resource}/{digest}");
        HttpResponseMessage? response = null;
        char[]? token = null;
        try
        {
            response = await _transport.GetAsync(uri, kind, null, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                var challenge = ReadChallenge(response);
                response.Dispose();
                response = null;
                token = await ExchangeTokenAsync(challenge, cancellationToken).ConfigureAwait(false);
                response = await SendBearerAsync(uri, kind, token, cancellationToken).ConfigureAwait(false);
            }

            var redirects = 0;
            while (IsRedirect(response.StatusCode))
            {
                if (kind == OciRegistryRequestKind.Manifest || redirects++ >= MaximumRedirects)
                {
                    throw new InvalidDataException("OCI redirect was prohibited or exceeded its limit.");
                }

                var redirect = OciBlobRedirect.Resolve(uri, response.Headers.Location, _registryOrigin);
                response.Dispose();
                response = null;
                uri = redirect.Target;
                response = redirect.AllowRegistryBearer && token is not null
                    ? await SendBearerAsync(uri, kind, token, cancellationToken).ConfigureAwait(false)
                    : await _transport.GetAsync(uri, kind, null, cancellationToken).ConfigureAwait(false);
            }

            var result = response;
            response = null;
            return result;
        }
        finally
        {
            response?.Dispose();
            if (token is not null)
            {
                Array.Clear(token);
            }
        }
    }

    private async ValueTask<char[]> ExchangeTokenAsync(OciBearerChallenge challenge, CancellationToken cancellationToken)
    {
        using var deadline = _tokenTimeout == Timeout.InfiniteTimeSpan
            ? null : CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline?.CancelAfter(_tokenTimeout);
        try
        {
            return await OciTokenExchange.ExchangeAsync(
                _transport,
                challenge,
                new OciTokenExchangePolicy(_registryOrigin, _repository, _isTrustedRealm, _maximumTokenResponseBytes),
                null,
                static () => DateTimeOffset.UtcNow,
                static (value, _) => value.ToArray(),
                deadline?.Token ?? cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException exception) when (deadline?.IsCancellationRequested == true &&
                                                            !cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException("The OCI token exchange exceeded its deadline.", exception);
        }
    }

    /// <summary>
    /// Fetches and resolves a digest-pinned manifest without publishing it. The caller
    /// must apply an overall deadline and enforce the session's connection and realm policies.
    /// Configuration and layer downloads are not performed.
    /// </summary>
    public ValueTask<OciResolvedManifest> ResolveManifestAsync(
        string rootDigest, OciPlatform platform, CancellationToken cancellationToken = default) =>
        OciManifestResolver.ResolveAsync(rootDigest, platform, FetchManifestAsync, cancellationToken);

    /// <summary>
    /// Resolves and verifies manifest and configuration metadata without publishing
    /// content or downloading layers. Runtime configuration mapping is not provided.
    /// The caller must enforce connection and realm policies and an overall deadline.
    /// </summary>
    public async ValueTask<(OciResolvedManifest Manifest, OciImageConfig Configuration)> ResolveImageMetadataAsync(
        string rootDigest, OciPlatform platform, CancellationToken cancellationToken = default)
    {
        var manifest = await ResolveManifestAsync(rootDigest, platform, cancellationToken).ConfigureAwait(false);
        var descriptor = manifest.Config;
        if (descriptor.MediaType is not (OciImageConfigMediaType or DockerImageConfigMediaType) ||
            descriptor.Size is <= 0 or > OciImageConfig.MaximumBytes ||
            manifest.Layers.Count > OciImageConfig.MaximumLayers)
        {
            throw new InvalidDataException("OCI image configuration descriptor or layer count was unsupported.");
        }

        var bytes = await ReadMetadataAsync(descriptor.Digest, OciRegistryRequestKind.Blob,
            descriptor.Size, OciImageConfig.MaximumBytes, cancellationToken).ConfigureAwait(false);
        OciDigest.Verify(bytes, descriptor.Digest);
        cancellationToken.ThrowIfCancellationRequested();
        var configuration = OciImageConfig.Parse(bytes, platform, manifest.Layers.Count);
        cancellationToken.ThrowIfCancellationRequested();
        return (manifest, configuration);
    }

    private async ValueTask<byte[]> FetchManifestAsync(string digest, long? expectedSize, CancellationToken cancellationToken)
        => await ReadMetadataAsync(digest, OciRegistryRequestKind.Manifest, expectedSize,
            OciManifest.MaximumBytes, cancellationToken).ConfigureAwait(false);

    private async ValueTask<byte[]> ReadMetadataAsync(
        string digest, OciRegistryRequestKind kind, long? expectedSize, int maximumBytes, CancellationToken cancellationToken)
    {
        using var deadline = _metadataTimeout == Timeout.InfiniteTimeSpan
            ? null : CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline?.CancelAfter(_metadataTimeout);
        var token = deadline?.Token ?? cancellationToken;
        try
        {
            using var response = await GetAsync(digest, kind, token).ConfigureAwait(false);
            return await ReadBoundedAsync(response, expectedSize, maximumBytes, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException exception) when (deadline?.IsCancellationRequested == true &&
                                                            !cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException("The OCI metadata request exceeded its deadline.", exception);
        }
    }

    private static async ValueTask<byte[]> ReadBoundedAsync(
        HttpResponseMessage response, long? expectedSize, int maximumBytes, CancellationToken cancellationToken)
    {
        _ = response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength is { } length &&
            (length > maximumBytes || (expectedSize is { } declaredSize && length != declaredSize)))
        {
            throw new InvalidDataException("OCI response size did not match its descriptor or exceeded the limit.");
        }

        var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using var streamScope = stream.ConfigureAwait(false);
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        while (true)
        {
            var read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (expectedSize is { } finalSize && buffer.Length != finalSize)
                {
                    throw new InvalidDataException("OCI response size did not match its descriptor.");
                }

                return buffer.ToArray();
            }

            if (buffer.Length + read > maximumBytes ||
                (expectedSize is { } maximumSize && buffer.Length + read > maximumSize))
            {
                throw new InvalidDataException("OCI response exceeded its descriptor or size limit.");
            }

            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
        }
    }

    private ValueTask<HttpResponseMessage> SendBearerAsync(
        Uri uri, OciRegistryRequestKind kind, char[] token, CancellationToken cancellationToken) =>
        _transport.GetAsync(uri, kind,
            () => new AuthenticationHeaderValue("Bearer", new string(token)), cancellationToken);

    private static OciBearerChallenge ReadChallenge(HttpResponseMessage response)
    {
        if (!response.Headers.TryGetValues("WWW-Authenticate", out var headers))
        {
            throw new InvalidDataException("OCI registry omitted its authentication challenge.");
        }

        var values = headers.Take(2).ToArray();
        if (values.Length != 1)
        {
            throw new InvalidDataException("OCI registry returned an ambiguous authentication challenge.");
        }

        return OciBearerChallenge.Parse(values[0]);
    }

    private static bool IsRedirect(HttpStatusCode status) =>
        status is HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.SeeOther or
            HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect;
}
