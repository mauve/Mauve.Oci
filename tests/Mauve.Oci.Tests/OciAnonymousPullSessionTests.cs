using System.Net;
using System.Security.Cryptography;
using System.Text;
using Mauve.Oci;

namespace Mauve.Oci.Tests;

[TestClass]
public sealed class OciAnonymousPullSessionTests
{
    public TestContext TestContext { get; set; } = null!;

    private const string Digest = "sha256:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string Challenge =
        "Bearer realm=\"https://token.example/token\",service=\"registry.example\",scope=\"repository:team/app:pull\"";

    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-003")]
    [DataRow(true)]
    [DataRow(false)]
    public async Task Caller_token_response_bound_rejects_oversized_tokens_before_authorized_retry(bool knownLength)
    {
        var requests = 0;
        var json = Encoding.UTF8.GetBytes("{\"token\":\"" + new string('x', 80) + "\"}");
        using var body = new NonSeekableStream(json);
        using var http = new HttpClient(new DelegateHttpHandler(request =>
        {
            requests++;
            Assert.IsNull(request.Headers.Authorization);
            return request.RequestUri!.Host == "token.example"
                ? new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = knownLength ? new ByteArrayContent(json) : new StreamContent(body)
                }
                : Unauthorized(Challenge);
        }));
        using var transport = new OciRegistryTransport(http);
        var session = new OciAnonymousPullSession(transport, "registry.example/team/app",
            static realm => realm.Host == "token.example", 64);

        _ = await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            session.GetAsync(Digest, OciRegistryRequestKind.Manifest, TestContext.CancellationToken)
                .AsTask()).ConfigureAwait(false);
        Assert.AreEqual(2, requests);
        if (!knownLength)
        {
            Assert.IsFalse(body.CanRead);
        }
    }

    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-003")]
    [DataRow(0)]
    [DataRow(1048577)]
    public void Token_response_bound_must_be_positive_and_not_exceed_exchange_maximum(int maximumBytes)
    {
        using var http = new HttpClient(new DelegateHttpHandler(_ => throw new InvalidOperationException()));
        using var transport = new OciRegistryTransport(http);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            new OciAnonymousPullSession(transport, "registry.example/team/app", static _ => false, maximumBytes));
    }

    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-003")]
    public async Task Token_deadline_cancels_stalled_response_body_without_authorized_retry()
    {
        var requests = 0;
        using var body = new CancellationWaitingStream();
        using var http = new HttpClient(new DelegateHttpHandler(request =>
        {
            requests++;
            Assert.IsNull(request.Headers.Authorization);
            return request.RequestUri!.Host == "token.example"
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(body) }
                : Unauthorized(Challenge);
        }));
        using var transport = new OciRegistryTransport(http);
        var session = new OciAnonymousPullSession(transport, "registry.example/team/app",
            static realm => realm.Host == "token.example", 64 * 1024, TimeSpan.FromMilliseconds(100));

        _ = await Assert.ThrowsExactlyAsync<TimeoutException>(() =>
            session.GetAsync(Digest, OciRegistryRequestKind.Manifest, TestContext.CancellationToken)
                .AsTask()).ConfigureAwait(false);
        Assert.AreEqual(2, requests);
        Assert.IsFalse(body.CanRead);
    }

    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-003")]
    public async Task Caller_cancellation_during_token_read_is_not_reported_as_timeout()
    {
        var requests = 0;
        using var body = new CancellationWaitingStream();
        using var http = new HttpClient(new DelegateHttpHandler(request =>
        {
            requests++;
            Assert.IsNull(request.Headers.Authorization);
            return request.RequestUri!.Host == "token.example"
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(body) }
                : Unauthorized(Challenge);
        }));
        using var transport = new OciRegistryTransport(http);
        var session = new OciAnonymousPullSession(transport, "registry.example/team/app",
            static realm => realm.Host == "token.example", 64 * 1024, TimeSpan.FromSeconds(10));
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);

        var operation = session.GetAsync(Digest, OciRegistryRequestKind.Manifest, cancellation.Token).AsTask();
        await body.Started.Task.WaitAsync(TestContext.CancellationToken).ConfigureAwait(false);
        await cancellation.CancelAsync().ConfigureAwait(false);

        _ = await Assert.ThrowsAsync<OperationCanceledException>(() => operation).ConfigureAwait(false);
        Assert.AreEqual(2, requests);
        Assert.IsFalse(body.CanRead);
    }

    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-003")]
    [DataRow(true, false)]
    [DataRow(false, false)]
    [DataRow(true, true)]
    [DataRow(false, true)]
    public async Task Metadata_deadline_and_cancellation_stop_stalled_bodies(
        bool manifestStalls, bool cancelCaller)
    {
        var config = Configuration("arm64");
        var configDigest = Hash(config);
        var manifest = Manifest(configDigest, config.Length);
        var rootDigest = Hash(manifest);
        var requests = 0;
        using var body = new CancellationWaitingStream();
        using var http = new HttpClient(new DelegateHttpHandler(request =>
        {
            requests++;
            var isManifest = request.RequestUri!.AbsolutePath.EndsWith(rootDigest, StringComparison.Ordinal);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = isManifest == manifestStalls
                    ? new StreamContent(body)
                    : new ByteArrayContent(manifest)
            };
        }));
        using var transport = new OciRegistryTransport(http);
        var session = new OciAnonymousPullSession(transport, "registry.example/team/app",
            static _ => false, 64 * 1024, TimeSpan.FromSeconds(10),
            cancelCaller ? TimeSpan.FromSeconds(10) : TimeSpan.FromMilliseconds(100));
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);

        var operation = session.ResolveImageMetadataAsync(rootDigest, OciPlatform.LinuxArm64, cancellation.Token).AsTask();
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

        Assert.AreEqual(manifestStalls ? 1 : 2, requests);
        Assert.IsFalse(body.CanRead);
    }

    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-003")]
    [DataRow(0)]
    [DataRow(-2)]
    [DataRow(86401)]
    public void Metadata_deadline_rejects_invalid_values(int seconds)
    {
        using var http = new HttpClient(new DelegateHttpHandler(_ => throw new InvalidOperationException()));
        using var transport = new OciRegistryTransport(http);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            new OciAnonymousPullSession(transport, "registry.example/team/app", static _ => false,
                64 * 1024, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(seconds)));
    }

    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-003")]
    [DataRow(OciRegistryRequestKind.Manifest)]
    [DataRow(OciRegistryRequestKind.Blob)]
    public async Task Anonymous_challenge_exchanges_exact_scope_and_keeps_tokens_off_cross_origin_redirects(
        OciRegistryRequestKind kind)
    {
        var registryRequests = 0;
        var tokenRequests = 0;
        var redirectedRequests = 0;
        using var rejectedBody = new MemoryStream();
        using var redirectedBody = new MemoryStream();
        using var http = new HttpClient(new DelegateHttpHandler(request =>
        {
            if (request.RequestUri!.Host == "token.example")
            {
                tokenRequests++;
                Assert.IsNull(request.Headers.Authorization);
                Assert.Contains("scope=repository%3Ateam%2Fapp%3Apull", request.RequestUri.Query, StringComparison.Ordinal);
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(/*lang=json,strict*/ """{"token":"sentinel","expires_in":300}""")
                };
            }

            if (request.RequestUri.Host == "cdn.example")
            {
                redirectedRequests++;
                Assert.IsNull(request.Headers.Authorization);
                return new HttpResponseMessage(HttpStatusCode.OK);
            }

            registryRequests++;
            if (request.Headers.Authorization is null)
            {
                var response = Unauthorized(Challenge);
                response.Content = new StreamContent(rejectedBody);
                return response;
            }

            Assert.AreEqual("Bearer", request.Headers.Authorization.Scheme);
            Assert.AreEqual("sentinel", request.Headers.Authorization.Parameter);
            return kind == OciRegistryRequestKind.Blob
                ? new HttpResponseMessage(HttpStatusCode.TemporaryRedirect)
                {
                    Headers = { Location = new Uri("https://cdn.example/content") },
                    Content = new StreamContent(redirectedBody)
                }
                : new HttpResponseMessage(HttpStatusCode.OK);
        }));
        using var transport = new OciRegistryTransport(http);
        var session = new OciAnonymousPullSession(transport, "registry.example/team/app",
            static realm => realm.Host == "token.example");

        using var result = await session.GetAsync(Digest, kind, TestContext.CancellationToken).ConfigureAwait(false);
        Assert.AreEqual(HttpStatusCode.OK, result.StatusCode);
        Assert.IsNotNull(result.RequestMessage);
        Assert.IsNull(result.RequestMessage.Headers.Authorization);
        Assert.AreEqual(2, registryRequests);
        Assert.AreEqual(1, tokenRequests);
        Assert.AreEqual(kind == OciRegistryRequestKind.Blob ? 1 : 0, redirectedRequests);
        Assert.IsFalse(rejectedBody.CanRead);
        if (kind == OciRegistryRequestKind.Blob)
        {
            Assert.IsFalse(redirectedBody.CanRead);
        }
    }

    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-003")]
    public async Task Same_origin_blob_redirect_can_receive_the_registry_bearer()
    {
        var requests = 0;
        using var http = new HttpClient(new DelegateHttpHandler(request =>
        {
            requests++;
            if (request.RequestUri!.Host == "token.example")
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(/*lang=json,strict*/ """{"token":"sentinel"}""")
                };
            }

            if (request.Headers.Authorization is null)
            {
                return Unauthorized(Challenge);
            }

            Assert.AreEqual("sentinel", request.Headers.Authorization.Parameter);
            return request.RequestUri.AbsolutePath == "/redirected"
                ? new HttpResponseMessage(HttpStatusCode.OK)
                : new HttpResponseMessage(HttpStatusCode.TemporaryRedirect)
                {
                    Headers = { Location = new Uri("/redirected", UriKind.Relative) }
                };
        }));
        using var transport = new OciRegistryTransport(http);
        var session = new OciAnonymousPullSession(transport, "registry.example/team/app",
            static realm => realm.Host == "token.example");

        using var response = await session.GetAsync(
            Digest, OciRegistryRequestKind.Blob, TestContext.CancellationToken).ConfigureAwait(false);
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.IsNotNull(response.RequestMessage);
        Assert.IsNull(response.RequestMessage.Headers.Authorization);
        Assert.AreEqual(4, requests);
    }

    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-003")]
    public async Task Anonymous_manifest_resolution_verifies_index_and_selected_image_without_blob_requests()
    {
        var image = Encoding.UTF8.GetBytes(
            /*lang=json,strict*/ $$$"""
            {"schemaVersion":2,"mediaType":"application/vnd.oci.image.manifest.v1+json",
             "config":{"mediaType":"config","digest":"{{{Digest}}}","size":1},
             "layers":[{"mediaType":"layer","digest":"{{{Digest}}}","size":2}]}
            """);
        var imageDigest = Hash(image);
        var index = Encoding.UTF8.GetBytes(
            /*lang=json,strict*/ $$$"""
            {"schemaVersion":2,"mediaType":"application/vnd.oci.image.index.v1+json",
             "manifests":[{"mediaType":"application/vnd.oci.image.manifest.v1+json",
             "digest":"{{{imageDigest}}}","size":{{{image.Length}}},
             "platform":{"architecture":"arm64","os":"linux"}}]}
            """);
        var rootDigest = Hash(index);
        var requests = 0;
        using var http = new HttpClient(new DelegateHttpHandler(request =>
        {
            requests++;
            if (request.RequestUri!.Host == "token.example")
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(/*lang=json,strict*/ """{"token":"sentinel"}""")
                };
            }

            Assert.DoesNotContain("/blobs/", request.RequestUri.AbsolutePath, StringComparison.Ordinal);
            if (request.Headers.Authorization is null)
            {
                return Unauthorized(Challenge);
            }

            var bytes = request.RequestUri.AbsolutePath.EndsWith(rootDigest, StringComparison.Ordinal) ? index : image;
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
        }));
        using var transport = new OciRegistryTransport(http);
        var session = new OciAnonymousPullSession(transport, "registry.example/team/app",
            static realm => realm.Host == "token.example");

        var result = await session.ResolveManifestAsync(rootDigest, OciPlatform.LinuxArm64,
            TestContext.CancellationToken).ConfigureAwait(false);
        Assert.AreEqual(imageDigest, result.ManifestDigest);
        Assert.AreEqual(Digest, result.Config.Digest);
        _ = Assert.ContainsSingle(result.Layers);
        Assert.AreEqual(6, requests);
    }

    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-003")]
    [DataRow(true)]
    [DataRow(false)]
    public async Task Oversized_manifest_is_rejected_with_or_without_a_content_length(bool knownLength)
    {
        var requests = 0;
        using var body = new NonSeekableStream(new byte[OciManifest.MaximumBytes + 1]);
        using var http = new HttpClient(new DelegateHttpHandler(_ =>
        {
            requests++;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = knownLength
                    ? new ByteArrayContent(new byte[OciManifest.MaximumBytes + 1])
                    : new StreamContent(body)
            };
        }));
        using var transport = new OciRegistryTransport(http);
        var session = new OciAnonymousPullSession(transport, "registry.example/team/app", static _ => false);

        _ = await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            session.ResolveManifestAsync(Digest, OciPlatform.LinuxArm64, TestContext.CancellationToken)
                .AsTask()).ConfigureAwait(false);
        Assert.AreEqual(1, requests);
        if (!knownLength)
        {
            Assert.IsFalse(body.CanRead);
        }
    }

    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-003")]
    public async Task Unverified_root_manifest_is_rejected_before_fetching_children()
    {
        var index = Encoding.UTF8.GetBytes(
            /*lang=json,strict*/ $$$"""
            {"schemaVersion":2,"mediaType":"application/vnd.oci.image.index.v1+json",
             "manifests":[{"mediaType":"application/vnd.oci.image.manifest.v1+json",
             "digest":"{{{Digest}}}","size":1,
             "platform":{"architecture":"arm64","os":"linux"}}]}
            """);
        var requests = 0;
        using var http = new HttpClient(new DelegateHttpHandler(_ =>
        {
            requests++;
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(index) };
        }));
        using var transport = new OciRegistryTransport(http);
        var session = new OciAnonymousPullSession(transport, "registry.example/team/app", static _ => false);

        _ = await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            session.ResolveManifestAsync(Digest, OciPlatform.LinuxArm64, TestContext.CancellationToken)
                .AsTask()).ConfigureAwait(false);
        Assert.AreEqual(1, requests);
    }

    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-003")]
    [DataRow(true, 1)]
    [DataRow(true, 3)]
    [DataRow(false, 1)]
    [DataRow(false, 3)]
    public async Task Selected_manifest_descriptor_size_mismatch_is_rejected(bool knownLength, int declaredSize)
    {
        var image = Encoding.UTF8.GetBytes("{}");
        var index = Encoding.UTF8.GetBytes(
            /*lang=json,strict*/ $$$"""
            {"schemaVersion":2,"mediaType":"application/vnd.oci.image.index.v1+json",
             "manifests":[{"mediaType":"application/vnd.oci.image.manifest.v1+json",
             "digest":"{{{Hash(image)}}}","size":{{{declaredSize}}},
             "platform":{"architecture":"arm64","os":"linux"}}]}
            """);
        var requests = 0;
        using var body = new NonSeekableStream(image);
        using var http = new HttpClient(new DelegateHttpHandler(_ =>
        {
            requests++;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = requests == 1
                    ? new ByteArrayContent(index)
                    : knownLength ? new ByteArrayContent(image) : new StreamContent(body)
            };
        }));
        using var transport = new OciRegistryTransport(http);
        var session = new OciAnonymousPullSession(transport, "registry.example/team/app", static _ => false);

        _ = await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            session.ResolveManifestAsync(Hash(index), OciPlatform.LinuxArm64, TestContext.CancellationToken)
                .AsTask()).ConfigureAwait(false);
        Assert.AreEqual(2, requests);
        if (!knownLength)
        {
            Assert.IsFalse(body.CanRead);
        }
    }

    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-003")]
    public async Task Image_metadata_resolution_verifies_redirected_config_without_downloading_layers()
    {
        var config = Configuration("arm64");
        var manifest = Manifest(Hash(config), config.Length);
        var configRequests = 0;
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
                Assert.IsNull(request.Headers.Authorization);
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(config) };
            }

            if (request.RequestUri.AbsolutePath.Contains("/manifests/", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(manifest) };
            }

            Assert.EndsWith(Hash(config), request.RequestUri.AbsolutePath, StringComparison.Ordinal);
            configRequests++;
            return request.Headers.Authorization is null
                ? Unauthorized(Challenge)
                : new HttpResponseMessage(HttpStatusCode.TemporaryRedirect)
                {
                    Headers = { Location = new Uri("https://cdn.example/config") }
                };
        }));
        using var transport = new OciRegistryTransport(http);
        var session = new OciAnonymousPullSession(transport, "registry.example/team/app",
            static realm => realm.Host == "token.example");

        var result = await session.ResolveImageMetadataAsync(Hash(manifest), OciPlatform.LinuxArm64,
            TestContext.CancellationToken).ConfigureAwait(false);
        Assert.AreEqual(Hash(manifest), result.Manifest.ManifestDigest);
        Assert.AreEqual(OciPlatform.LinuxArm64, result.Configuration.Platform);
        Assert.AreSequenceEqual([Digest], result.Configuration.DiffIds);
        Assert.AreEqual(2, configRequests);
        Assert.AreEqual(1, tokenRequests);
        Assert.AreEqual(1, cdnRequests);
    }

    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-003")]
    [DataRow("digest", 2)]
    [DataRow("size", 2)]
    [DataRow("architecture", 2)]
    [DataRow("diffids", 2)]
    [DataRow("media", 1)]
    [DataRow("oversized", 1)]
    public async Task Invalid_image_configuration_is_rejected_without_layer_requests(string failure, int expectedRequests)
    {
        var config = Configuration(failure == "architecture" ? "amd64" : "arm64");
        if (failure == "diffids")
        {
            config = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(config).Replace(
                $"\"{Digest}\"", string.Empty, StringComparison.Ordinal));
        }

        var size = failure switch
        {
            "size" => config.Length + 1,
            "oversized" => OciImageConfig.MaximumBytes + 1,
            _ => config.Length
        };
        var manifest = Manifest(failure == "digest" ? Digest : Hash(config), size,
            failure == "media" ? "unsupported" : "application/vnd.oci.image.config.v1+json");
        var requests = 0;
        using var http = new HttpClient(new DelegateHttpHandler(request =>
        {
            requests++;
            Assert.IsTrue(request.RequestUri!.AbsolutePath.EndsWith(Hash(manifest), StringComparison.Ordinal) ||
                request.RequestUri.AbsolutePath.EndsWith(failure == "digest" ? Digest : Hash(config), StringComparison.Ordinal));
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(requests == 1 ? manifest : config)
            };
        }));
        using var transport = new OciRegistryTransport(http);
        var session = new OciAnonymousPullSession(transport, "registry.example/team/app", static _ => false);

        _ = await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            session.ResolveImageMetadataAsync(Hash(manifest), OciPlatform.LinuxArm64, TestContext.CancellationToken)
                .AsTask()).ConfigureAwait(false);
        Assert.AreEqual(expectedRequests, requests);
    }

    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-003")]
    public async Task Too_many_layers_are_rejected_before_fetching_configuration()
    {
        var layer = /*lang=json,strict*/ $$$"""{"mediaType":"layer","digest":"{{{Digest}}}","size":2}""";
        var layers = string.Join(',', Enumerable.Repeat(layer, OciImageConfig.MaximumLayers + 1));
        var manifest = Encoding.UTF8.GetBytes(
            /*lang=json,strict*/ $$$"""
            {"schemaVersion":2,"mediaType":"application/vnd.oci.image.manifest.v1+json",
             "config":{"mediaType":"application/vnd.oci.image.config.v1+json","digest":"{{{Digest}}}","size":1},
             "layers":[{{{layers}}}]}
            """);
        var requests = 0;
        using var http = new HttpClient(new DelegateHttpHandler(_ =>
        {
            requests++;
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(manifest) };
        }));
        using var transport = new OciRegistryTransport(http);
        var session = new OciAnonymousPullSession(transport, "registry.example/team/app", static _ => false);

        _ = await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            session.ResolveImageMetadataAsync(Hash(manifest), OciPlatform.LinuxArm64, TestContext.CancellationToken)
                .AsTask()).ConfigureAwait(false);
        Assert.AreEqual(1, requests);
    }

    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-003")]
    [DataRow(false, Challenge, false)]
    [DataRow(true, "Bearer realm=\"https://token.example/token\",service=\"registry.example\",scope=\"repository:other:push\"", true)]
    [DataRow(true, "Bearer realm=\"https://token.example/token\",service=\"registry.example\",scope=\"repository:other:pull\"", false)]
    public async Task Untrusted_realm_or_wrong_scope_is_rejected_without_token_contact(
        bool trustRealm, string challenge, bool malformed)
    {
        var requests = 0;
        using var http = new HttpClient(new DelegateHttpHandler(_ =>
        {
            requests++;
            return Unauthorized(challenge);
        }));
        using var transport = new OciRegistryTransport(http);
        var session = new OciAnonymousPullSession(transport, "registry.example/team/app", _ => trustRealm);

        var error = await Assert.ThrowsAsync<Exception>(async () =>
            await session.GetAsync(Digest, OciRegistryRequestKind.Manifest, TestContext.CancellationToken)
                .ConfigureAwait(false)).ConfigureAwait(false);
        if (malformed)
        {
            _ = Assert.IsExactInstanceOfType<FormatException>(error);
        }
        else
        {
            _ = Assert.IsExactInstanceOfType<InvalidDataException>(error);
        }

        Assert.AreEqual(1, requests);
    }

    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-003")]
    [DataRow(OciRegistryRequestKind.Manifest, 1)]
    [DataRow(OciRegistryRequestKind.Blob, 4)]
    public async Task Manifest_redirects_and_excessive_blob_redirects_fail_closed(
        OciRegistryRequestKind kind, int expectedRequests)
    {
        var requests = 0;
        using var http = new HttpClient(new DelegateHttpHandler(_ =>
        {
            requests++;
            return new HttpResponseMessage(HttpStatusCode.TemporaryRedirect)
            {
                Headers = { Location = new Uri("https://cdn.example/content") }
            };
        }));
        using var transport = new OciRegistryTransport(http);
        var session = new OciAnonymousPullSession(transport, "registry.example/team/app", static _ => false);

        _ = await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            session.GetAsync(Digest, kind, TestContext.CancellationToken).AsTask()).ConfigureAwait(false);
        Assert.AreEqual(expectedRequests, requests);
    }

    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-003")]
    public async Task Invalid_input_and_precancellation_never_contact_the_registry()
    {
        var requests = 0;
        using var http = new HttpClient(new DelegateHttpHandler(_ =>
        {
            requests++;
            return new HttpResponseMessage(HttpStatusCode.OK);
        }));
        using var transport = new OciRegistryTransport(http);
        _ = Assert.ThrowsExactly<ArgumentException>(() =>
            new OciAnonymousPullSession(transport, "registry.example/team/../app", static _ => true));
        var session = new OciAnonymousPullSession(transport, "registry.example/team/app", static _ => true);
        _ = await Assert.ThrowsExactlyAsync<InvalidDataException>(() =>
            session.GetAsync("sha256:bad", OciRegistryRequestKind.Blob, TestContext.CancellationToken).AsTask()).ConfigureAwait(false);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync().ConfigureAwait(false);
        _ = await Assert.ThrowsAsync<OperationCanceledException>(() =>
            session.GetAsync(Digest, OciRegistryRequestKind.Blob, cancellation.Token).AsTask()).ConfigureAwait(false);
        Assert.AreEqual(0, requests);
    }

    private static HttpResponseMessage Unauthorized(string challenge)
    {
        var response = new HttpResponseMessage(HttpStatusCode.Unauthorized);
        _ = response.Headers.TryAddWithoutValidation("WWW-Authenticate", challenge);
        return response;
    }

    private static string Hash(byte[] bytes) => "sha256:" + Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static byte[] Configuration(string architecture) => Encoding.UTF8.GetBytes(
        /*lang=json,strict*/ $$$"""
        {"os":"linux","architecture":"{{{architecture}}}",
         "rootfs":{"type":"layers","diff_ids":["{{{Digest}}}"]}}
        """);

    private static byte[] Manifest(string configDigest, int size,
        string mediaType = "application/vnd.oci.image.config.v1+json") => Encoding.UTF8.GetBytes(
        /*lang=json,strict*/ $$$"""
        {"schemaVersion":2,"mediaType":"application/vnd.oci.image.manifest.v1+json",
         "config":{"mediaType":"{{{mediaType}}}","digest":"{{{configDigest}}}","size":{{{size}}}},
         "layers":[{"mediaType":"layer","digest":"{{{Digest}}}","size":2}]}
        """);

    private sealed class NonSeekableStream(byte[] content) : MemoryStream(content)
    {
        public override bool CanSeek => false;
    }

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
}
