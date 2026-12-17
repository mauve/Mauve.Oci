using System.Formats.Tar;
using System.Net;
using System.Text;
using Mauve.Oci;
using Mauve.Oci.Storage;
using Mauve.Storage;
using Mauve.Storage.Oci;

namespace Mauve.Oci.Tests;

[TestClass]
public sealed class OciAnonymousImagePullerTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-005")]
    public async Task Verified_image_is_unpacked_and_warm_pull_reuses_blob_and_chain()
    {
        var fixture = CreateFixture("app/hello", "valid", userId: 4321, groupId: 2345);
        var store = await OciTestStore.CreateAsync().ConfigureAwait(false);
        await using var storeScope = store.ConfigureAwait(false);
        var layerRequests = 0;
        using var http = new HttpClient(new DelegateHttpHandler(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith(fixture.LayerDigest, StringComparison.Ordinal))
            {
                layerRequests++;
                return Response(fixture.Layer);
            }

            return Response(path.EndsWith(fixture.RootDigest, StringComparison.Ordinal) ? fixture.Manifest : fixture.Config);
        }));
        using var transport = new OciRegistryTransport(http);
        var session = new OciAnonymousPullSession(transport, "registry.example/team/app", static _ => false);

        var first = await OciAnonymousImagePuller.PullAsync(session, fixture.RootDigest, OciPlatform.LinuxArm64,
            store.Layers, store.Lease, TestContext.CancellationToken).ConfigureAwait(false);
        var second = await OciAnonymousImagePuller.PullAsync(session, fixture.RootDigest, OciPlatform.LinuxArm64,
            store.Layers, store.Lease, TestContext.CancellationToken).ConfigureAwait(false);

        Assert.IsFalse(Assert.ContainsSingle(first.Image.Layers).Reused);
        Assert.IsTrue(Assert.ContainsSingle(second.Image.Layers).Reused);
        Assert.AreEqual(first.Image.SnapshotKey, second.Image.SnapshotKey);
        Assert.AreEqual(1, layerRequests);
        Assert.AreSequenceEqual(["PATH=/bin"], first.Configuration.Environment);
        Assert.AreEqual("/app", first.Configuration.WorkingDirectory);
        var reader = await store.Store.Snapshots.OpenReaderAsync(first.Image.SnapshotKey, TestContext.CancellationToken).ConfigureAwait(false);
        await using var readerScope = reader.ConfigureAwait(false);
        Assert.AreSequenceEqual("valid"u8.ToArray(), reader.ReadFile("app/hello", 5));
        var parent = reader.Stat("app")!;
        var file = reader.Stat("app/hello")!;
        Assert.AreEqual((parent.UserId, parent.GroupId), (file.UserId, file.GroupId));
    }

    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-005")]
    [DataRow("digest", 1)]
    [DataRow("diffid", 1)]
    [DataRow("unsafe", 1)]
    [DataRow("media", 0)]
    [DataRow("oversized", 0)]
    public async Task Invalid_image_layer_fails_without_a_committed_snapshot(string failure, int expectedLayerRequests)
    {
        var fixture = CreateFixture(failure == "unsafe" ? "unsafe:name" : "app/hello", "valid", failure);
        var store = await OciTestStore.CreateAsync().ConfigureAwait(false);
        await using var storeScope = store.ConfigureAwait(false);
        var layerRequests = 0;
        using var http = new HttpClient(new DelegateHttpHandler(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith(fixture.RootDigest, StringComparison.Ordinal))
            {
                return Response(fixture.Manifest);
            }

            if (path.EndsWith(fixture.ConfigDigest, StringComparison.Ordinal))
            {
                return Response(fixture.Config);
            }

            layerRequests++;
            return Response(fixture.Layer);
        }));
        using var transport = new OciRegistryTransport(http);
        var session = new OciAnonymousPullSession(transport, "registry.example/team/app", static _ => false);

        var error = await Assert.ThrowsAsync<Exception>(async () =>
            await OciAnonymousImagePuller.PullAsync(session, fixture.RootDigest, OciPlatform.LinuxArm64,
                store.Layers, store.Lease, TestContext.CancellationToken).ConfigureAwait(false)).ConfigureAwait(false);
        if (failure is "media" or "oversized")
        {
            _ = Assert.IsExactInstanceOfType<InvalidDataException>(error);
        }
        else
        {
            var storageError = Assert.IsExactInstanceOfType<StorageException>(error);
            Assert.AreEqual(failure == "unsafe" ? StorageErrorCodes.LayerRejected : StorageErrorCodes.DigestMismatch, storageError.Code);
        }

        Assert.AreEqual(expectedLayerRequests, layerRequests);
        var snapshots = new List<SnapshotInfo>();
        await foreach (var snapshot in store.Store.Snapshots.ListAsync(TestContext.CancellationToken).ConfigureAwait(false))
        {
            snapshots.Add(snapshot);
        }

        Assert.IsEmpty(snapshots);
        Assert.IsEmpty(Directory.EnumerateFiles(Path.Combine(store.RootPath, "ingest")));
        if (failure == "digest")
        {
            Assert.IsNull(await store.Blobs.TryGetAsync(Digest.Parse(fixture.LayerDigest), cancellationToken: TestContext.CancellationToken).ConfigureAwait(false));
        }
    }

    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-005")]
    public async Task Cancellation_before_pull_does_not_request_or_publish_content()
    {
        var fixture = CreateFixture("app/hello", "valid");
        var store = await OciTestStore.CreateAsync().ConfigureAwait(false);
        await using var storeScope = store.ConfigureAwait(false);
        var requests = 0;
        using var http = new HttpClient(new DelegateHttpHandler(_ =>
        {
            requests++;
            return Response(fixture.Manifest);
        }));
        using var transport = new OciRegistryTransport(http);
        var session = new OciAnonymousPullSession(transport, "registry.example/team/app", static _ => false);

        _ = await Assert.ThrowsAsync<OperationCanceledException>(async () =>
            await OciAnonymousImagePuller.PullAsync(session, fixture.RootDigest, OciPlatform.LinuxArm64,
                store.Layers, store.Lease, new CancellationToken(canceled: true)).ConfigureAwait(false)).ConfigureAwait(false);

        Assert.AreEqual(0, requests);
        Assert.IsNull(await store.Blobs.TryGetAsync(Digest.Parse(fixture.LayerDigest), cancellationToken: TestContext.CancellationToken).ConfigureAwait(false));
    }

    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-005")]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Stalled_layer_body_is_cancelled_without_publishing_a_blob_or_snapshot(bool cancelCaller)
    {
        var fixture = CreateFixture("app/hello", "valid");
        var store = await OciTestStore.CreateAsync().ConfigureAwait(false);
        await using var storeScope = store.ConfigureAwait(false);
        using var body = new CancellationWaitingStream();
        using var http = new HttpClient(new DelegateHttpHandler(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith(fixture.LayerDigest, StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(body) };
            }

            return Response(path.EndsWith(fixture.RootDigest, StringComparison.Ordinal) ? fixture.Manifest : fixture.Config);
        }));
        using var transport = new OciRegistryTransport(http);
        var session = new OciAnonymousPullSession(transport, "registry.example/team/app", static _ => false);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        var operation = OciAnonymousImagePuller.PullAsync(session, fixture.RootDigest, OciPlatform.LinuxArm64,
            store.Layers, store.Lease, cancelCaller ? TimeSpan.FromSeconds(10) : TimeSpan.FromMilliseconds(100),
            cancellation.Token).AsTask();
        await body.Started.Task.WaitAsync(TestContext.CancellationToken).ConfigureAwait(false);
        if (cancelCaller)
        {
            await cancellation.CancelAsync().ConfigureAwait(false);
            _ = await Assert.ThrowsAsync<OperationCanceledException>(() => operation).ConfigureAwait(false);
        }
        else
        {
            _ = await Assert.ThrowsExactlyAsync<TimeoutException>(() => operation).ConfigureAwait(false);
        }

        Assert.IsFalse(body.CanRead);
        Assert.IsNull(await store.Blobs.TryGetAsync(Digest.Parse(fixture.LayerDigest), cancellationToken: TestContext.CancellationToken).ConfigureAwait(false));
        Assert.IsEmpty(Directory.EnumerateFiles(Path.Combine(store.RootPath, "ingest")));
        var snapshots = new List<SnapshotInfo>();
        await foreach (var snapshot in store.Store.Snapshots.ListAsync(TestContext.CancellationToken).ConfigureAwait(false))
        {
            snapshots.Add(snapshot);
        }

        Assert.IsEmpty(snapshots);
    }

    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-005")]
    [DataRow(0)]
    [DataRow(-2)]
    [DataRow(86401)]
    public async Task Invalid_layer_deadline_is_rejected_before_any_registry_request(int seconds)
    {
        var fixture = CreateFixture("app/hello", "valid");
        var store = await OciTestStore.CreateAsync().ConfigureAwait(false);
        await using var storeScope = store.ConfigureAwait(false);
        var requests = 0;
        using var http = new HttpClient(new DelegateHttpHandler(_ =>
        {
            requests++;
            return Response(fixture.Manifest);
        }));
        using var transport = new OciRegistryTransport(http);
        var session = new OciAnonymousPullSession(transport, "registry.example/team/app", static _ => false);

        _ = await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(async () =>
            await OciAnonymousImagePuller.PullAsync(session, fixture.RootDigest, OciPlatform.LinuxArm64,
                store.Layers, store.Lease, TimeSpan.FromSeconds(seconds),
                TestContext.CancellationToken).ConfigureAwait(false)).ConfigureAwait(false);
        Assert.AreEqual(0, requests);
    }

    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-006")]
    [DataRow(0U, 0U)]
    [DataRow(uint.MaxValue, 1U)]
    [DataRow(uint.MaxValue - 1U, 2U)]
    public async Task Invalid_ownership_shift_is_rejected_before_any_registry_request(uint hostBase, uint count)
    {
        var fixture = CreateFixture("app/hello", "valid");
        var store = await OciTestStore.CreateAsync().ConfigureAwait(false);
        await using var storeScope = store.ConfigureAwait(false);
        var requests = 0;
        using var http = new HttpClient(new DelegateHttpHandler(_ =>
        {
            requests++;
            return Response(fixture.Manifest);
        }));
        using var transport = new OciRegistryTransport(http);
        var session = new OciAnonymousPullSession(transport, "registry.example/team/app", static _ => false);

        _ = await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(async () =>
            await OciAnonymousImagePuller.PullAsync(session, fixture.RootDigest, OciPlatform.LinuxArm64,
                store.Layers, store.Lease, TimeSpan.FromSeconds(10), new OciIdShift(hostBase, count),
                TestContext.CancellationToken).ConfigureAwait(false)).ConfigureAwait(false);

        Assert.AreEqual(0, requests);
        var snapshots = new List<SnapshotInfo>();
        await foreach (var snapshot in store.Store.Snapshots.ListAsync(TestContext.CancellationToken).ConfigureAwait(false))
        {
            snapshots.Add(snapshot);
        }

        Assert.IsEmpty(snapshots);
    }

    private static Fixture CreateFixture(
        string path, string content, string? failure = null, int userId = 0, int groupId = 0)
    {
        using var tarStream = new MemoryStream();
        using (var writer = new TarWriter(tarStream, TarEntryFormat.Pax, leaveOpen: true))
        {
            writer.WriteEntry(new PaxTarEntry(TarEntryType.Directory, "app/"));
            writer.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, path)
            {
                DataStream = new MemoryStream(Encoding.UTF8.GetBytes(content)),
                Uid = userId,
                Gid = groupId,
            });
        }

        var layer = tarStream.ToArray();
        var layerDigest = failure == "digest" ? Digest.Compute("different"u8).ToString() : Digest.Compute(layer).ToString();
        var diffId = failure == "diffid" ? Digest.Compute("different"u8).ToString() : Digest.Compute(layer).ToString();
        var prefixDiffId = failure is "media" or "oversized" ? $"\"{diffId}\"," : "";
        var config = Encoding.UTF8.GetBytes(
            /*lang=json,strict*/ $$$"""
            {"os":"linux","architecture":"arm64","rootfs":{"type":"layers","diff_ids":[{{{prefixDiffId}}}"{{{diffId}}}"]},"config":{"Env":["PATH=/bin"],"WorkingDir":"/app"}}
            """);
        var configDigest = Digest.Compute(config).ToString();
        var mediaType = failure == "media" ? "unsupported" : OciMediaTypes.Layer;
        var size = failure == "oversized" ? OciUnpackPolicy.Strict.Limits.MaximumCompressedBytes + 1 : layer.Length;
        var prefixLayer = failure is "media" or "oversized"
            ? $$"""{"mediaType":"{{OciMediaTypes.Layer}}","digest":"{{layerDigest}}","size":{{layer.Length}}},"""
            : "";
        var manifest = Encoding.UTF8.GetBytes(
            /*lang=json,strict*/ $$$"""
            {"schemaVersion":2,"mediaType":"application/vnd.oci.image.manifest.v1+json",
             "config":{"mediaType":"application/vnd.oci.image.config.v1+json","digest":"{{{configDigest}}}","size":{{{config.Length}}}},
             "layers":[{{{prefixLayer}}}{"mediaType":"{{{mediaType}}}","digest":"{{{layerDigest}}}","size":{{{size}}}}]}
            """);
        return new Fixture(manifest, config, layer, Digest.Compute(manifest).ToString(), configDigest, layerDigest);
    }

    private static HttpResponseMessage Response(byte[] content) =>
        new(HttpStatusCode.OK) { Content = new ByteArrayContent(content) };

    private sealed class CancellationWaitingStream : MemoryStream
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override bool CanSeek => false;

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            _ = Started.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
            return 0;
        }
    }

    private sealed record Fixture(byte[] Manifest, byte[] Config, byte[] Layer, string RootDigest, string ConfigDigest, string LayerDigest);
}
