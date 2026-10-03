using Mauve.Storage;
using Mauve.Storage.Oci;
using Mauve.Storage.Reflink;

namespace Mauve.Fleet.Tests;

/// <summary>
/// A throw-away unprivileged Mauve.Storage store (reflink backend with copy fallback) holding one lease,
/// used to exercise the Fleet pull and unpack paths against real storage.
/// </summary>
internal sealed class OciTestStore : IAsyncDisposable
{
    private readonly TemporaryDirectory _directory;

    private OciTestStore(TemporaryDirectory directory, StorageStore store, Lease lease)
    {
        _directory = directory;
        Store = store;
        Lease = lease;
        Layers = new OciLayerStore(store);
    }

    public StorageStore Store { get; }

    public BlobStore Blobs => Store.Blobs;

    public Lease Lease { get; }

    public OciLayerStore Layers { get; }

    public string RootPath => Path.Combine(_directory.Path, "store");

    public static StorageStoreOptions Options(string root) => new(root)
    {
        Backend = StorageBackendKind.Reflink,
        BackendFactories = [ReflinkBackend.Factory],
        AllowCopyFallback = true,
        Identity = Environment.IsPrivilegedProcess ? StorageIdentity.Root : StorageIdentity.Rootless,
    };

    public static async ValueTask<OciTestStore> CreateAsync()
    {
        TemporaryDirectory? directory = new();
        StorageStore? store = null;
        try
        {
            store = await StorageStore.OpenAsync(Options(Path.Combine(directory.Path, "store"))).ConfigureAwait(false);
            var lease = await store.AcquireLeaseAsync().ConfigureAwait(false);
            var created = new OciTestStore(directory, store, lease);
            store = null;
            directory = null;
            return created;
        }
        finally
        {
            if (store is not null)
            {
                await store.DisposeAsync().ConfigureAwait(false);
            }

            directory?.Dispose();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await Lease.DisposeAsync().ConfigureAwait(false);
        await Store.DisposeAsync().ConfigureAwait(false);
        _directory.Dispose();
    }
}
