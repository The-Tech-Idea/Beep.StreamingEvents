using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.ObjectStore;

namespace TheTechIdea.Beep.StreamandEvents.Storage;

/// <summary>
/// Adapts the richer <see cref="IBeepObjectStore"/> API to the provider-oriented
/// <see cref="IBlobObjectStore"/> contract used by tiered storage.
/// </summary>
public sealed class BeepObjectStoreBlobAdapter : IBlobObjectStore
{
    private readonly Func<string, IBeepObjectStore> _storeFactory;

    public string ProviderName { get; }

    public BeepObjectStoreBlobAdapter(
        Func<string, IBeepObjectStore> storeFactory,
        string providerName = "beep-object-store")
    {
        _storeFactory = storeFactory ?? throw new ArgumentNullException(nameof(storeFactory));
        ProviderName = string.IsNullOrWhiteSpace(providerName)
            ? "beep-object-store"
            : providerName;
    }

    public async Task PutAsync(
        string bucket,
        string key,
        Stream data,
        IDictionary<string, string> metadata,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bucket);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(data);

        await using var store = CreateStore(bucket);
        await store.PutAsync(key, data, ObjectStoreBlobMetadata.ToObjectMeta(metadata), ct).ConfigureAwait(false);
    }

    public async Task<Stream> GetAsync(string bucket, string key, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bucket);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        await using var store = CreateStore(bucket);
        var result = await store.GetAsync(key, ct).ConfigureAwait(false);
        return result?.Data;
    }

    public async Task DeleteAsync(string bucket, string key, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bucket);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        await using var store = CreateStore(bucket);
        await store.DeleteAsync(key, ct).ConfigureAwait(false);
    }

    public async Task<bool> ExistsAsync(string bucket, string key, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bucket);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        await using var store = CreateStore(bucket);
        var info = await store.InfoAsync(key, ct).ConfigureAwait(false);
        return info is not null;
    }

    public async Task<IReadOnlyList<BlobObjectInfo>> ListAsync(
        string bucket,
        string prefix,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bucket);

        await using var store = CreateStore(bucket);
        var items = await store.ListAsync(prefix, ct).ConfigureAwait(false);
        return items
            .Select(ObjectStoreBlobMetadata.ToBlobObjectInfo)
            .ToList();
    }

    public async Task<long?> GetSizeAsync(string bucket, string key, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bucket);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        await using var store = CreateStore(bucket);
        var info = await store.InfoAsync(key, ct).ConfigureAwait(false);
        return info?.SizeBytes;
    }

    public async Task EnsureBucketAsync(string bucket, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bucket);

        await using var store = CreateStore(bucket);
        await store.StatusAsync(ct).ConfigureAwait(false);
    }

    private IBeepObjectStore CreateStore(string bucket) =>
        _storeFactory(bucket) ?? throw new InvalidOperationException(
            $"The object-store factory returned null for bucket '{bucket}'.");
}