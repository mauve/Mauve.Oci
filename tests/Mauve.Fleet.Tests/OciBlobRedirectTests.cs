using Mauve.Oci;

namespace Mauve.Fleet.Tests;

public sealed class OciBlobRedirectTests
{
    private static readonly Uri Request = new("https://registry.example/v2/team/app/blobs/sha256:abc");
    private static readonly Uri Registry = new("https://registry.example/");

    [FeatureFact("FEAT-07", "FEAT-07-001")]
    public void Redirects_resolve_relative_paths_and_confine_bearer_credentials_to_registry_origin()
    {
        var sameOrigin = OciBlobRedirect.Resolve(Request, new Uri("/v2/next", UriKind.Relative), Registry);
        Assert.Equal("https://registry.example/v2/next", sameOrigin.Target.AbsoluteUri);
        Assert.True(sameOrigin.AllowRegistryBearer);

        var crossOrigin = OciBlobRedirect.Resolve(Request, new Uri("https://cdn.example/blob?signature=opaque"), Registry);
        Assert.Equal("cdn.example", crossOrigin.Target.Host);
        Assert.False(crossOrigin.AllowRegistryBearer);
    }

    [FeatureTheory("FEAT-07", "FEAT-07-001")]
    [InlineData("http://cdn.example/blob")]
    [InlineData("file:///tmp/blob")]
    [InlineData("https://user@cdn.example/blob")]
    [InlineData("https://cdn.example/blob#fragment")]
    [InlineData("https://cdn.example:8443/blob")]
    [InlineData("https://localhost/blob")]
    [InlineData("https://127.0.0.1/blob")]
    [InlineData("https://[::1]/blob")]
    public void Unsafe_redirect_targets_are_rejected(string target) =>
        _ = Assert.Throws<InvalidDataException>(() =>
            OciBlobRedirect.Resolve(Request, new Uri(target), Registry));

    [FeatureFact("FEAT-07", "FEAT-07-001")]
    public void Missing_redirect_target_is_rejected() =>
        _ = Assert.Throws<InvalidDataException>(() => OciBlobRedirect.Resolve(Request, null, Registry));
}
