using Mauve.Storage;

namespace Mauve.Oci.Storage;

/// <summary>Downloads digest-addressed blobs into a verified, leased content store.</summary>
public static class OciBlobStorePuller
{
    /// <summary>The maximum accepted blob size in bytes.</summary>
    public const long MaximumBlobBytes = 8L * 1024 * 1024 * 1024;

    /// <summary>
    /// Reuses a protected, reverified blob or streams a response to non-addressable
    /// storage until its size and digest are verified. The caller owns the session,
    /// store and lease, and must keep them alive until the operation completes.
    /// The caller supplies network and realm policies and an overall deadline.
    /// </summary>
    public static async ValueTask<BlobInfo> PullAsync(
        OciAnonymousPullSession session,
        OciDescriptor descriptor,
        BlobStore blobs,
        Lease lease,
        long maximumBytes = MaximumBlobBytes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(descriptor);
        ArgumentNullException.ThrowIfNull(blobs);
        ArgumentNullException.ThrowIfNull(lease);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumBytes);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maximumBytes, MaximumBlobBytes);
        OciDigest.Validate(descriptor.Digest);
        if (descriptor.Size < 0 || descriptor.Size > maximumBytes)
        {
            throw new InvalidDataException("OCI blob descriptor size was outside the configured limit.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        var digest = Digest.Parse(descriptor.Digest);
        if (await blobs.TryProtectAsync(digest, lease, cancellationToken).ConfigureAwait(false) is not null)
        {
            return await VerifyStoredAsync(blobs, digest, descriptor.Size, cancellationToken).ConfigureAwait(false);
        }

        using var response = await session.GetAsync(descriptor.Digest, OciRegistryRequestKind.Blob, cancellationToken)
            .ConfigureAwait(false);
        _ = response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength is { } contentLength && contentLength != descriptor.Size)
        {
            throw new InvalidDataException("OCI blob response length did not match its descriptor.");
        }

        var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using var streamScope = stream.ConfigureAwait(false);
        _ = await blobs.IngestAsync(digest, descriptor.Size, stream, lease, cancellationToken).ConfigureAwait(false);
        return await VerifyStoredAsync(blobs, digest, descriptor.Size, cancellationToken).ConfigureAwait(false);
    }

    private static async ValueTask<BlobInfo> VerifyStoredAsync(
        BlobStore blobs, Digest digest, long expectedSize, CancellationToken cancellationToken)
    {
        var info = await blobs.TryGetAsync(digest, verify: true, cancellationToken).ConfigureAwait(false);
        if (info is null || info.Size != expectedSize)
        {
            throw new InvalidDataException("Protected OCI blob was missing or had an unexpected size.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        return info;
    }
}
