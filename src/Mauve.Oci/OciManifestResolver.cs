namespace Mauve.Oci;

/// <summary>Verified image manifest identity and descriptors.</summary>
public sealed class OciResolvedManifest
{
    internal OciResolvedManifest(string manifestDigest, OciDescriptor config, IReadOnlyList<OciDescriptor> layers)
    {
        ManifestDigest = manifestDigest;
        Config = config;
        Layers = layers;
    }

    /// <summary>The digest of the resolved image manifest.</summary>
    public string ManifestDigest { get; }

    /// <summary>The image configuration descriptor.</summary>
    public OciDescriptor Config { get; }

    /// <summary>The ordered layer descriptors.</summary>
    public IReadOnlyList<OciDescriptor> Layers { get; }
}

/// <summary>Resolves a digest-pinned image or a single-platform manifest index.</summary>
public static class OciManifestResolver
{
    /// <summary>
    /// Fetches and independently verifies each manifest's digest and any descriptor size.
    /// The fetch callback must bound response bodies, enforce network and authorization
    /// policy, and honor cancellation; its optional size is the selected descriptor size.
    /// The callback must not publish bytes it has not itself verified.
    /// </summary>
    public static async ValueTask<OciResolvedManifest> ResolveAsync(
        string rootDigest,
        OciPlatform platform,
        Func<string, long?, CancellationToken, ValueTask<byte[]>> fetch,
        CancellationToken cancellationToken = default)
    {
        OciDigest.Validate(rootDigest);
        ArgumentNullException.ThrowIfNull(fetch);
        if (platform is not (OciPlatform.LinuxAmd64 or OciPlatform.LinuxArm64))
        {
            throw new ArgumentOutOfRangeException(nameof(platform));
        }

        var root = await FetchVerifiedAsync(rootDigest, null, fetch, cancellationToken).ConfigureAwait(false);
        var manifest = OciManifest.Parse(root);
        var manifestDigest = rootDigest;
        if (manifest.IsIndex)
        {
            var descriptor = manifest.SelectPlatform(platform);
            if (descriptor.MediaType is not (OciManifest.ImageManifestMediaType or OciManifest.DockerManifestMediaType))
            {
                throw new InvalidDataException("OCI platform descriptor media type was unsupported.");
            }

            manifestDigest = descriptor.Digest;
            var bytes = await FetchVerifiedAsync(
                descriptor.Digest, descriptor.Size, fetch, cancellationToken).ConfigureAwait(false);
            manifest = OciManifest.Parse(bytes);
            if (manifest.MediaType != descriptor.MediaType)
            {
                throw new InvalidDataException("OCI platform manifest media type did not match its descriptor.");
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        var (config, layers) = manifest.GetImageDescriptors();
        return new OciResolvedManifest(manifestDigest, config, layers);
    }

    private static async ValueTask<byte[]> FetchVerifiedAsync(
        string digest,
        long? expectedSize,
        Func<string, long?, CancellationToken, ValueTask<byte[]>> fetch,
        CancellationToken cancellationToken)
    {
        if (expectedSize is < 0 or > OciManifest.MaximumBytes)
        {
            throw new InvalidDataException("OCI manifest descriptor size exceeded the limit.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        var fetched = await fetch(digest, expectedSize, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (fetched is null || fetched.Length is 0 or > OciManifest.MaximumBytes ||
            (expectedSize is { } size && fetched.LongLength != size))
        {
            throw new InvalidDataException("OCI manifest size did not match its descriptor or exceeded the limit.");
        }

        var bytes = fetched.ToArray();
        OciDigest.Verify(bytes, digest);
        return bytes;
    }
}
