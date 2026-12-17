using System.Security.Cryptography;
using System.Text;
using Mauve.Oci;

namespace Mauve.Oci.Tests;

[TestClass]
public sealed class OciManifestResolverTests
{
    public TestContext TestContext { get; set; } = null!;

    private const string DescriptorDigest = "sha256:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-001")]
    [DataRow(false, OciPlatform.LinuxAmd64)]
    [DataRow(true, OciPlatform.LinuxArm64)]
    public async Task Verified_resolution_returns_direct_or_selected_image_descriptors(bool indexed, OciPlatform platform)
    {
        var image = Image();
        var imageDigest = Digest(image);
        var root = indexed ? Index(imageDigest, image.Length, "arm64") : image;
        var rootDigest = Digest(root);
        var requests = new List<(string Digest, long? Size)>();

        var result = await OciManifestResolver.ResolveAsync(rootDigest, platform, (digest, size, _) =>
        {
            requests.Add((digest, size));
            return ValueTask.FromResult(digest == rootDigest ? root : image);
        }, TestContext.CancellationToken).ConfigureAwait(false);

        Assert.AreEqual(imageDigest, result.ManifestDigest);
        Assert.AreEqual(DescriptorDigest, result.Config.Digest);
        _ = Assert.ContainsSingle(result.Layers);
        Assert.AreEqual(DescriptorDigest, result.Layers[0].Digest);
        Assert.HasCount(indexed ? 2 : 1, requests);
        Assert.AreEqual(rootDigest, requests[0].Digest);
        Assert.IsNull(requests[0].Size);
        if (indexed)
        {
            Assert.AreEqual(imageDigest, requests[1].Digest);
            Assert.AreEqual(image.Length, requests[1].Size);
        }

        var layers = Assert.IsInstanceOfType<IList<OciDescriptor>>(result.Layers);
        _ = Assert.ThrowsExactly<NotSupportedException>(() => layers[0] = result.Config);
    }

    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-001")]
    public async Task Invalid_root_digest_fails_before_any_child_fetch()
    {
        var image = Image();
        var index = Index(Digest(image), image.Length, "arm64");
        var requests = 0;
        _ = await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            OciManifestResolver.ResolveAsync(DescriptorDigest, OciPlatform.LinuxArm64, (_, _, _) =>
            {
                requests++;
                return ValueTask.FromResult(index);
            }, TestContext.CancellationToken).AsTask()).ConfigureAwait(false);
        Assert.AreEqual(1, requests);
    }

    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-001")]
    [DataRow(true)]
    [DataRow(false)]
    public async Task Invalid_selected_manifest_size_or_digest_fails_without_a_result(bool badSize)
    {
        var image = Image();
        var index = Index(badSize ? Digest(image) : DescriptorDigest, image.Length + (badSize ? 1 : 0), "arm64");
        var rootDigest = Digest(index);
        var requests = 0;
        _ = await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            OciManifestResolver.ResolveAsync(rootDigest, OciPlatform.LinuxArm64, (digest, _, _) =>
            {
                requests++;
                return ValueTask.FromResult(digest == rootDigest ? index : image);
            }, TestContext.CancellationToken).AsTask()).ConfigureAwait(false);
        Assert.AreEqual(2, requests);
    }

    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-001")]
    public async Task Invalid_platform_and_cancellation_fail_before_fetch()
    {
        var requests = 0;
        ValueTask<byte[]> Fetch(string _, long? __, CancellationToken ___)
        {
            requests++;
            return ValueTask.FromResult(Image());
        }

        _ = await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() =>
            OciManifestResolver.ResolveAsync(DescriptorDigest, (OciPlatform)99, Fetch, TestContext.CancellationToken).AsTask()).ConfigureAwait(false);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync().ConfigureAwait(false);
        _ = await Assert.ThrowsAsync<OperationCanceledException>(() =>
            OciManifestResolver.ResolveAsync(DescriptorDigest, OciPlatform.LinuxAmd64, Fetch, cancellation.Token).AsTask()).ConfigureAwait(false);
        Assert.AreEqual(0, requests);
    }

    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-001")]
    public async Task Oversized_platform_descriptor_is_rejected_before_fetching_it()
    {
        var index = Index(DescriptorDigest, OciManifest.MaximumBytes + 1, "arm64");
        var requests = 0;
        _ = await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            OciManifestResolver.ResolveAsync(Digest(index), OciPlatform.LinuxArm64, (_, _, _) =>
            {
                requests++;
                return ValueTask.FromResult(index);
            }, TestContext.CancellationToken).AsTask()).ConfigureAwait(false);
        Assert.AreEqual(1, requests);
    }

    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-001")]
    public async Task Platform_manifest_media_type_must_match_its_descriptor()
    {
        var image = Image();
        var index = Index(Digest(image), image.Length, "arm64", OciManifest.DockerManifestMediaType);
        var rootDigest = Digest(index);
        _ = await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            OciManifestResolver.ResolveAsync(rootDigest, OciPlatform.LinuxArm64,
                (digest, _, _) => ValueTask.FromResult(digest == rootDigest ? index : image),
                TestContext.CancellationToken).AsTask()).ConfigureAwait(false);
    }

    private static byte[] Image() => Encoding.UTF8.GetBytes(
        /*lang=json,strict*/ $$$"""
        {"schemaVersion":2,"mediaType":"application/vnd.oci.image.manifest.v1+json",
         "config":{"mediaType":"config","digest":"{{{DescriptorDigest}}}","size":1},
         "layers":[{"mediaType":"layer","digest":"{{{DescriptorDigest}}}","size":2}]}
        """);

    private static byte[] Index(string digest, int size, string architecture,
        string mediaType = OciManifest.ImageManifestMediaType) => Encoding.UTF8.GetBytes(
        /*lang=json,strict*/ $$$"""
        {"schemaVersion":2,"mediaType":"application/vnd.oci.image.index.v1+json",
         "manifests":[{"mediaType":"{{{mediaType}}}",
         "digest":"{{{digest}}}","size":{{{size}}},"platform":{"architecture":"{{{architecture}}}","os":"linux"}}]}
        """);

    private static string Digest(byte[] bytes) => "sha256:" + Convert.ToHexStringLower(SHA256.HashData(bytes));
}
