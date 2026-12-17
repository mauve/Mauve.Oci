using System.Net;
using System.Net.Http.Headers;
using Mauve.Oci;
using Mauve.Oci.TestSupport;
using Mauve.Storage;

namespace Mauve.Oci.Tests;

[TestClass]
public sealed class OciTestRegistryTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-003")]
    public async Task Fake_registry_returns_configured_responses_and_records_requests()
    {
        var digest = Digest.Compute("content"u8).ToString();
        using var registry = new OciTestRegistry(
            "registry.example/team/image",
            new Dictionary<string, byte[]> { [digest] = "content"u8.ToArray() },
            new Dictionary<string, byte[]>());
        var session = registry.CreateSession();

        using var response = await session.GetAsync(digest, OciRegistryRequestKind.Manifest, TestContext.CancellationToken).ConfigureAwait(false);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual("content", await response.Content.ReadAsStringAsync(TestContext.CancellationToken).ConfigureAwait(false));
        var request = Assert.ContainsSingle(registry.Requests);
        Assert.AreEqual(OciRegistryRequestKind.Manifest, request.Kind);
        Assert.AreEqual(digest, request.Digest);
    }

    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-003")]
    public async Task Fake_registry_refuses_unknown_origins_and_never_uses_network()
    {
        using var registry = new OciTestRegistry("registry.example/team/image",
            new Dictionary<string, byte[]>(), new Dictionary<string, byte[]>());
        var digest = Digest.Compute("content"u8).ToString();
        using var response = await registry.CreateSession().GetAsync(digest, OciRegistryRequestKind.Blob,
            TestContext.CancellationToken).ConfigureAwait(false);
        Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode);

        _ = await Assert.ThrowsExactlyAsync<HttpRequestException>(async () =>
            await registry.Transport.GetAsync(new Uri("https://other.example/"),
                OciRegistryRequestKind.Manifest, null, TestContext.CancellationToken).ConfigureAwait(false))
            .ConfigureAwait(false);
    }

    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-003")]
    public async Task Fake_registry_copies_responses_and_rejects_authorization_and_cancellation()
    {
        var digest = Digest.Compute("content"u8).ToString();
        var content = "content"u8.ToArray();
        using var registry = new OciTestRegistry(
            "registry.example/team/image",
            new Dictionary<string, byte[]> { [digest] = content },
            new Dictionary<string, byte[]>());
        content[0] = (byte)'X';
        using var response = await registry.CreateSession().GetAsync(digest, OciRegistryRequestKind.Manifest,
            TestContext.CancellationToken).ConfigureAwait(false);
        Assert.AreEqual("content", await response.Content.ReadAsStringAsync(TestContext.CancellationToken).ConfigureAwait(false));

        var uri = new Uri($"https://registry.example/v2/team/image/manifests/{digest}");
        _ = await Assert.ThrowsExactlyAsync<HttpRequestException>(async () =>
            await registry.Transport.GetAsync(uri, OciRegistryRequestKind.Manifest,
                static () => new AuthenticationHeaderValue("Bearer", "secret"), TestContext.CancellationToken)
                .ConfigureAwait(false)).ConfigureAwait(false);
        _ = await Assert.ThrowsAsync<OperationCanceledException>(async () =>
            await registry.CreateSession().GetAsync(digest, OciRegistryRequestKind.Manifest,
                new CancellationToken(canceled: true)).ConfigureAwait(false)).ConfigureAwait(false);
        _ = Assert.ContainsSingle(registry.Requests);
    }

    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-003")]
    public async Task Fake_registry_rejects_requests_after_history_limit()
    {
        var digest = Digest.Compute("content"u8).ToString();
        using var registry = new OciTestRegistry("registry.example/team/image",
            new Dictionary<string, byte[]>(), new Dictionary<string, byte[]>());
        var session = registry.CreateSession();
        for (var index = 0; index < 4096; index++)
        {
            using var response = await session.GetAsync(digest, OciRegistryRequestKind.Blob,
                TestContext.CancellationToken).ConfigureAwait(false);
            Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode);
        }

        _ = await Assert.ThrowsExactlyAsync<HttpRequestException>(async () =>
            await session.GetAsync(digest, OciRegistryRequestKind.Blob,
                TestContext.CancellationToken).ConfigureAwait(false)).ConfigureAwait(false);
        Assert.HasCount(4096, registry.Requests);
    }
}
