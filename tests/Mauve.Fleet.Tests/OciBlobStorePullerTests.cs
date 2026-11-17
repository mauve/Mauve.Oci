using System.Net;
using System.Runtime.Versioning;
using System.Text;
using Mauve.Oci;
using Mauve.Oci.Storage;
using Mauve.Storage;

namespace Mauve.Fleet.Tests;

[SupportedOSPlatform("linux")]
public sealed class OciBlobStorePullerTests
{
    private const string Challenge =
        "Bearer realm=\"https://token.example/token\",service=\"registry.example\",scope=\"repository:team/app:pull\"";

    [FeatureFact("FEAT-07", "FEAT-07-008")]
    public async Task Redirected_blob_is_verified_published_and_reused_without_a_new_request()
    {
        var store = await OciTestStore.CreateAsync().ConfigureAwait(false);
        await using var storeScope = store.ConfigureAwait(false);
        var content = "verified image layer"u8.ToArray();
        var digest = Digest.Compute(content);
        var descriptor = new OciDescriptor("layer", digest.ToString(), content.Length);
        var registryRequests = 0;
        var tokenRequests = 0;
        var cdnRequests = 0;
        using var http = new HttpClient(new DelegateHttpHandler(request =>
        {
            if (request.RequestUri!.Host == "token.example")
            {
                tokenRequests++;
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(/*lang=json,strict*/ """{"token":"sentinel"}""")
                };
            }

            if (request.RequestUri.Host == "cdn.example")
            {
                cdnRequests++;
                Assert.Null(request.Headers.Authorization);
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(content) };
            }

            registryRequests++;
            if (request.Headers.Authorization is null)
            {
                var challenge = new HttpResponseMessage(HttpStatusCode.Unauthorized);
                _ = challenge.Headers.TryAddWithoutValidation("WWW-Authenticate", Challenge);
                return challenge;
            }

            Assert.Equal("sentinel", request.Headers.Authorization.Parameter);
            return new HttpResponseMessage(HttpStatusCode.TemporaryRedirect)
            {
                Headers = { Location = new Uri("https://cdn.example/layer") }
            };
        }));
        using var transport = new OciRegistryTransport(http);
        var session = new OciAnonymousPullSession(transport, "registry.example/team/app",
            static realm => realm.Host == "token.example");

        var first = await OciBlobStorePuller.PullAsync(session, descriptor, store.Blobs, store.Lease,
            cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(false);
        var second = await OciBlobStorePuller.PullAsync(session, descriptor, store.Blobs, store.Lease,
            cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(false);

        Assert.Equal(new BlobInfo(digest, content.Length), first);
        Assert.Equal(first, second);
        Assert.Equal(2, registryRequests);
        Assert.Equal(1, tokenRequests);
        Assert.Equal(1, cdnRequests);
        var stream = await store.Blobs.OpenReadAsync(digest).ConfigureAwait(false);
        await using var streamScope = stream.ConfigureAwait(false);
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy, TestContext.Current.CancellationToken).ConfigureAwait(false);
        Assert.Equal(content, copy.ToArray());
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(store.RootPath, "ingest")));
    }

    [FeatureTheory("FEAT-07", "FEAT-07-008")]
    [InlineData("digest")]
    [InlineData("short")]
    [InlineData("long")]
    public async Task Invalid_stream_does_not_publish_or_leave_an_ingest_file(string failure)
    {
        var store = await OciTestStore.CreateAsync().ConfigureAwait(false);
        await using var storeScope = store.ConfigureAwait(false);
        var expected = "expected"u8.ToArray();
        var content = failure switch
        {
            "digest" => "modified"u8.ToArray(),
            "short" => "short"u8.ToArray(),
            _ => "expected extra"u8.ToArray()
        };
        var digest = Digest.Compute(expected);
        var requests = 0;
        using var http = new HttpClient(new DelegateHttpHandler(_ =>
        {
            requests++;
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new NonSeekableStream(content)) };
        }));
        using var transport = new OciRegistryTransport(http);
        var session = new OciAnonymousPullSession(transport, "registry.example/team/app", static _ => false);

        var error = await Assert.ThrowsAsync<StorageException>(() =>
            OciBlobStorePuller.PullAsync(session, new OciDescriptor("layer", digest.ToString(), expected.Length),
                store.Blobs, store.Lease, cancellationToken: TestContext.Current.CancellationToken).AsTask()).ConfigureAwait(false);
        Assert.Equal(StorageErrorCodes.DigestMismatch, error.Code);
        Assert.Equal(1, requests);
        Assert.Null(await store.Blobs.TryGetAsync(digest).ConfigureAwait(false));
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(store.RootPath, "ingest")));
    }

    [FeatureFact("FEAT-07", "FEAT-07-008")]
    public async Task Corrupt_cached_blob_fails_without_contacting_registry()
    {
        var store = await OciTestStore.CreateAsync().ConfigureAwait(false);
        await using var storeScope = store.ConfigureAwait(false);
        var content = "original"u8.ToArray();
        var digest = Digest.Compute(content);
        _ = await store.Blobs.IngestAsync(digest, content.Length, new MemoryStream(content), store.Lease).ConfigureAwait(false);
        var path = Path.Combine(store.RootPath, "blobs", "sha256", digest.Hex);
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        await File.WriteAllBytesAsync(path, "modified"u8.ToArray(), TestContext.Current.CancellationToken).ConfigureAwait(false);
        var requests = 0;
        using var http = new HttpClient(new DelegateHttpHandler(_ =>
        {
            requests++;
            return new HttpResponseMessage(HttpStatusCode.OK);
        }));
        using var transport = new OciRegistryTransport(http);
        var session = new OciAnonymousPullSession(transport, "registry.example/team/app", static _ => false);

        var error = await Assert.ThrowsAsync<StorageException>(() =>
            OciBlobStorePuller.PullAsync(session, new OciDescriptor("layer", digest.ToString(), content.Length),
                store.Blobs, store.Lease, cancellationToken: TestContext.Current.CancellationToken).AsTask()).ConfigureAwait(false);
        Assert.Equal(StorageErrorCodes.DigestMismatch, error.Code);
        Assert.Equal(0, requests);
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(store.RootPath, "ingest")));
    }

    [FeatureFact("FEAT-07", "FEAT-07-008")]
    public async Task Concurrent_corrupt_publisher_is_not_trusted_after_ingestion()
    {
        var store = await OciTestStore.CreateAsync().ConfigureAwait(false);
        await using var storeScope = store.ConfigureAwait(false);
        var content = "original"u8.ToArray();
        var digest = Digest.Compute(content);
        var path = Path.Combine(store.RootPath, "blobs", "sha256", digest.Hex);
        using var http = new HttpClient(new DelegateHttpHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StreamContent(new CallbackStream(content, () =>
                    File.WriteAllBytesAsync(path, "modified"u8.ToArray(), TestContext.Current.CancellationToken)))
            }));
        using var transport = new OciRegistryTransport(http);
        var session = new OciAnonymousPullSession(transport, "registry.example/team/app", static _ => false);

        var error = await Assert.ThrowsAsync<StorageException>(() =>
            OciBlobStorePuller.PullAsync(session, new OciDescriptor("layer", digest.ToString(), content.Length),
                store.Blobs, store.Lease, cancellationToken: TestContext.Current.CancellationToken).AsTask()).ConfigureAwait(false);
        Assert.Equal(StorageErrorCodes.DigestMismatch, error.Code);
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(store.RootPath, "ingest")));
    }

    [FeatureFact("FEAT-07", "FEAT-07-008")]
    public async Task Cancellation_during_streaming_discards_the_incomplete_ingest()
    {
        var store = await OciTestStore.CreateAsync().ConfigureAwait(false);
        await using var storeScope = store.ConfigureAwait(false);
        var content = "original"u8.ToArray();
        var digest = Digest.Compute(content);
        using var cancellation = new CancellationTokenSource();
        using var http = new HttpClient(new DelegateHttpHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StreamContent(new CallbackStream(content, cancellation.CancelAsync))
            }));
        using var transport = new OciRegistryTransport(http);
        var session = new OciAnonymousPullSession(transport, "registry.example/team/app", static _ => false);

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            OciBlobStorePuller.PullAsync(session, new OciDescriptor("layer", digest.ToString(), content.Length),
                store.Blobs, store.Lease, cancellationToken: cancellation.Token).AsTask()).ConfigureAwait(false);
        Assert.Null(await store.Blobs.TryGetAsync(digest).ConfigureAwait(false));
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(store.RootPath, "ingest")));
    }

    [FeatureFact("FEAT-07", "FEAT-07-008")]
    public async Task Invalid_descriptor_precancellation_and_response_length_fail_without_publication()
    {
        var store = await OciTestStore.CreateAsync().ConfigureAwait(false);
        await using var storeScope = store.ConfigureAwait(false);
        var content = Encoding.UTF8.GetBytes("actual");
        var digest = Digest.Compute(content);
        var requests = 0;
        using var http = new HttpClient(new DelegateHttpHandler(_ =>
        {
            requests++;
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(content) };
        }));
        using var transport = new OciRegistryTransport(http);
        var session = new OciAnonymousPullSession(transport, "registry.example/team/app", static _ => false);
        var valid = new OciDescriptor("layer", digest.ToString(), content.Length);

        _ = await Assert.ThrowsAsync<InvalidDataException>(() =>
            OciBlobStorePuller.PullAsync(session, valid with { Digest = "sha256:bad" }, store.Blobs, store.Lease).AsTask())
            .ConfigureAwait(false);
        _ = await Assert.ThrowsAsync<InvalidDataException>(() =>
            OciBlobStorePuller.PullAsync(session, valid, store.Blobs, store.Lease, maximumBytes: 1).AsTask())
            .ConfigureAwait(false);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync().ConfigureAwait(false);
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            OciBlobStorePuller.PullAsync(session, valid, store.Blobs, store.Lease, cancellationToken: cancellation.Token).AsTask())
            .ConfigureAwait(false);
        Assert.Equal(0, requests);
        _ = await Assert.ThrowsAsync<InvalidDataException>(() =>
            OciBlobStorePuller.PullAsync(session, valid with { Size = content.Length + 1 }, store.Blobs, store.Lease).AsTask())
            .ConfigureAwait(false);
        Assert.Equal(1, requests);
        Assert.Null(await store.Blobs.TryGetAsync(digest).ConfigureAwait(false));
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(store.RootPath, "ingest")));
    }

    private sealed class NonSeekableStream(byte[] content) : MemoryStream(content)
    {
        public override bool CanSeek => false;
    }

    private sealed class CallbackStream(byte[] content, Func<Task> callback) : MemoryStream(content)
    {
        private bool _called;

        public override bool CanSeek => false;

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (!_called)
            {
                _called = true;
                await callback().ConfigureAwait(false);
            }

            return await base.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        }
    }
}
