using Mauve.Oci;

namespace Mauve.Oci.Tests;

[TestClass]
public sealed class OciBlobRedirectTests
{
    private static readonly Uri Request = new("https://registry.example/v2/team/app/blobs/sha256:abc");
    private static readonly Uri Registry = new("https://registry.example/");

    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-001")]
    public void Redirects_resolve_relative_paths_and_confine_bearer_credentials_to_registry_origin()
    {
        var sameOrigin = OciBlobRedirect.Resolve(Request, new Uri("/v2/next", UriKind.Relative), Registry);
        Assert.AreEqual("https://registry.example/v2/next", sameOrigin.Target.AbsoluteUri);
        Assert.IsTrue(sameOrigin.AllowRegistryBearer);

        var crossOrigin = OciBlobRedirect.Resolve(Request, new Uri("https://cdn.example/blob?signature=opaque"), Registry);
        Assert.AreEqual("cdn.example", crossOrigin.Target.Host);
        Assert.IsFalse(crossOrigin.AllowRegistryBearer);
    }

    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-001")]
    [DataRow("http://cdn.example/blob")]
    [DataRow("file:///tmp/blob")]
    [DataRow("https://user@cdn.example/blob")]
    [DataRow("https://cdn.example/blob#fragment")]
    [DataRow("https://cdn.example:8443/blob")]
    [DataRow("https://localhost/blob")]
    [DataRow("https://127.0.0.1/blob")]
    [DataRow("https://[::1]/blob")]
    public void Unsafe_redirect_targets_are_rejected(string target) =>
        _ = Assert.ThrowsExactly<InvalidDataException>(() =>
            OciBlobRedirect.Resolve(Request, new Uri(target), Registry));

    [TestMethod]
    [TestProperty(Metadata.Requirement, "FEAT-22/FEAT-22-001")]
    public void Missing_redirect_target_is_rejected() =>
        _ = Assert.ThrowsExactly<InvalidDataException>(() => OciBlobRedirect.Resolve(Request, null, Registry));
}
