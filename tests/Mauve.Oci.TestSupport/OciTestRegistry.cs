using System.Collections.Concurrent;
using System.Net;

namespace Mauve.Oci.TestSupport;

/// <summary>In-memory registry responses for offline OCI protocol tests. The caller owns this fixture.</summary>
public sealed class OciTestRegistry : IDisposable
{
    private readonly HttpClient _client;
    private readonly Handler _handler;

    public OciTestRegistry(
        string registryAndRepository,
        IReadOnlyDictionary<string, byte[]> manifests,
        IReadOnlyDictionary<string, byte[]> blobs,
        string? stalledDigest = null,
        TimeSpan? metadataTimeout = null,
        TimeSpan? blobTimeout = null)
    {
        ArgumentNullException.ThrowIfNull(manifests);
        ArgumentNullException.ThrowIfNull(blobs);
        if (registryAndRepository is null || registryAndRepository.Length > 512 ||
            !OciImageReference.TryParse(registryAndRepository + "@sha256:" + new string('0', 64), out _))
        {
            throw new ArgumentException("The test registry and repository are invalid.", nameof(registryAndRepository));
        }
        if (stalledDigest is not null)
        {
            OciDigest.Validate(stalledDigest);
        }

        RegistryAndRepository = registryAndRepository;
        MetadataTimeout = metadataTimeout ?? Timeout.InfiniteTimeSpan;
        BlobTimeout = blobTimeout ?? Timeout.InfiniteTimeSpan;
        var slash = registryAndRepository.IndexOf('/', StringComparison.Ordinal);
        var origin = new Uri("https://" + registryAndRepository[..slash] + "/");
        var repository = registryAndRepository[(slash + 1)..];
        _handler = new Handler(origin, repository, manifests, blobs, stalledDigest);
        _client = new HttpClient(_handler, disposeHandler: false);
        Transport = new OciRegistryTransport(_client);
    }

    public OciRegistryTransport Transport { get; }
    public string RegistryAndRepository { get; }
    public TimeSpan MetadataTimeout { get; }
    public TimeSpan BlobTimeout { get; }

    public IReadOnlyList<OciTestRequest> Requests => Array.AsReadOnly(_handler.Requests.ToArray());

    public OciAnonymousPullSession CreateSession() =>
        new(Transport, RegistryAndRepository, static _ => false, OciTokenExchange.MaximumResponseBytes,
            Timeout.InfiniteTimeSpan, MetadataTimeout);

    public void Dispose()
    {
        try
        {
            Transport.Dispose();
            _client.Dispose();
        }
        finally
        {
            _handler.Dispose();
        }
    }

    private sealed class Handler(
        Uri origin,
        string repository,
        IReadOnlyDictionary<string, byte[]> manifests,
        IReadOnlyDictionary<string, byte[]> blobs,
        string? stalledDigest) : HttpMessageHandler
    {
        private const int MaximumRequests = 4096;
        private readonly Uri _origin = origin;
        private readonly string _prefix = "/v2/" + repository + "/";
        private readonly Dictionary<string, byte[]> _manifests = Copy(manifests);
        private readonly Dictionary<string, byte[]> _blobs = Copy(blobs);
        private int _requestCount;

        public ConcurrentQueue<OciTestRequest> Requests { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var uri = request.RequestUri;
            if (request.Method != HttpMethod.Get || uri is null ||
                uri.Scheme != _origin.Scheme || uri.Authority != _origin.Authority ||
                uri.Query.Length != 0 || !uri.AbsolutePath.StartsWith(_prefix, StringComparison.Ordinal) ||
                request.Headers.Authorization is not null)
            {
                throw new HttpRequestException("The offline test registry rejected the request.");
            }

            var path = uri.AbsolutePath[_prefix.Length..];
            var kind = path.StartsWith("manifests/", StringComparison.Ordinal)
                ? OciRegistryRequestKind.Manifest
                : path.StartsWith("blobs/", StringComparison.Ordinal)
                    ? OciRegistryRequestKind.Blob
                    : OciRegistryRequestKind.Token;
            if (kind == OciRegistryRequestKind.Token)
            {
                throw new HttpRequestException("The offline test registry rejected the request.");
            }

            var digest = path[(path.IndexOf('/', StringComparison.Ordinal) + 1)..];
            OciDigest.Validate(digest);
            while (true)
            {
                var count = Volatile.Read(ref _requestCount);
                if (count >= MaximumRequests)
                {
                    throw new HttpRequestException("The offline test registry request limit was exceeded.");
                }

                if (Interlocked.CompareExchange(ref _requestCount, count + 1, count) == count)
                {
                    break;
                }
            }

            Requests.Enqueue(new OciTestRequest(kind, digest));
            var values = kind == OciRegistryRequestKind.Manifest ? _manifests : _blobs;
            return Task.FromResult(values.TryGetValue(digest, out var bytes)
                ? new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = digest == stalledDigest
                        ? new StreamContent(new CancellationWaitingStream())
                        : new ByteArrayContent(bytes)
                }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
        }

        private static Dictionary<string, byte[]> Copy(IReadOnlyDictionary<string, byte[]> values)
        {
            var copy = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (var (digest, content) in values)
            {
                OciDigest.Validate(digest);
                copy.Add(digest, [.. content]);
            }

            return copy;
        }

        private sealed class CancellationWaitingStream : Stream
        {
            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override void Flush() => throw new NotSupportedException();
            public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
                return 0;
            }
        }
    }
}
