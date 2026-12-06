using Mauve.Storage;
using Mauve.Storage.Oci;

namespace Mauve.Oci.Storage;

/// <summary>Verified image metadata and the leased strict-unpack snapshot.</summary>
public sealed record OciPulledImage(
    OciResolvedManifest Manifest,
    OciImageConfig Configuration,
    UnpackedImage Image);

/// <summary>Pulls digest-pinned anonymous image content into a shared store.</summary>
public static class OciAnonymousImagePuller
{
    /// <summary>
    /// Resolves image metadata, downloads verified layers, and unpacks them with
    /// the strict policy. The returned snapshots and blobs remain protected only
    /// while the caller retains the lease. Runtime configuration mapping, retries,
    /// registry trust and network deadlines are the caller's responsibility.
    /// </summary>
    public static ValueTask<OciPulledImage> PullAsync(
        OciAnonymousPullSession session,
        string rootDigest,
        OciPlatform platform,
        OciLayerStore layers,
        Lease lease,
        CancellationToken cancellationToken = default) =>
        PullAsync(session, rootDigest, platform, layers, lease, Timeout.InfiniteTimeSpan, cancellationToken);

    /// <summary>
    /// Pulls an image with a separate deadline for each blob transfer, including
    /// response body ingestion and stored-content verification.
    /// </summary>
    public static ValueTask<OciPulledImage> PullAsync(
        OciAnonymousPullSession session,
        string rootDigest,
        OciPlatform platform,
        OciLayerStore layers,
        Lease lease,
        TimeSpan blobTimeout,
        CancellationToken cancellationToken = default) =>
        PullCoreAsync(session, rootDigest, platform, layers, lease, blobTimeout, OciUnpackPolicy.Strict, cancellationToken);

    /// <summary>
    /// Pulls with strict archive controls while preserving ownership through the specified bounded ID shift.
    /// The caller must ensure the target store can represent every mapped ID. An existing chain unpacked
    /// under a different policy is not reusable and causes a storage error rather than replacement.
    /// </summary>
    public static ValueTask<OciPulledImage> PullAsync(
        OciAnonymousPullSession session,
        string rootDigest,
        OciPlatform platform,
        OciLayerStore layers,
        Lease lease,
        TimeSpan blobTimeout,
        OciIdShift ownershipShift,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ownershipShift);
        if (ownershipShift.Count == 0 || (ulong)ownershipShift.HostBase + ownershipShift.Count > uint.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(ownershipShift), "The ownership shift must be nonempty and exclude the reserved ID.");
        }

        var policy = OciUnpackPolicy.Strict with { Ownership = OwnershipMode.Preserve, IdShift = ownershipShift };
        return PullCoreAsync(session, rootDigest, platform, layers, lease, blobTimeout, policy, cancellationToken);
    }

    private static async ValueTask<OciPulledImage> PullCoreAsync(
        OciAnonymousPullSession session,
        string rootDigest,
        OciPlatform platform,
        OciLayerStore layers,
        Lease lease,
        TimeSpan blobTimeout,
        OciUnpackPolicy policy,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(layers);
        ArgumentNullException.ThrowIfNull(lease);
        if (blobTimeout != Timeout.InfiniteTimeSpan && (blobTimeout <= TimeSpan.Zero || blobTimeout > TimeSpan.FromDays(1)))
        {
            throw new ArgumentOutOfRangeException(nameof(blobTimeout));
        }

        cancellationToken.ThrowIfCancellationRequested();
        var (manifest, configuration) = await session.ResolveImageMetadataAsync(rootDigest, platform, cancellationToken)
            .ConfigureAwait(false);
        var descriptors = new OciLayerDescriptor[manifest.Layers.Count];
        var maximumBytes = policy.Limits.MaximumCompressedBytes;
        for (var index = 0; index < descriptors.Length; index++)
        {
            var layer = manifest.Layers[index];
            if (!OciMediaTypes.TryGetCompression(layer.MediaType, out _) ||
                layer.Size < 0 || layer.Size > maximumBytes)
            {
                throw new InvalidDataException("OCI layer media type or size was unsupported.");
            }

            descriptors[index] = new OciLayerDescriptor(layer.MediaType, Digest.Parse(layer.Digest), layer.Size)
            {
                DiffId = DiffId.Parse(configuration.DiffIds[index])
            };
        }

        foreach (var descriptor in manifest.Layers)
        {
            using var deadline = blobTimeout == Timeout.InfiniteTimeSpan
                ? null : CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline?.CancelAfter(blobTimeout);
            try
            {
                _ = await OciBlobStorePuller.PullAsync(session, descriptor, layers.Store.Blobs, lease,
                    maximumBytes, deadline?.Token ?? cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException exception) when (deadline?.IsCancellationRequested == true &&
                                                                !cancellationToken.IsCancellationRequested)
            {
                throw new TimeoutException("The OCI blob transfer exceeded its deadline.", exception);
            }
        }

        var image = await layers.UnpackAsync(descriptors, new OciUnpackOptions { Policy = policy },
            lease, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        return new OciPulledImage(manifest, configuration, image);
    }
}
