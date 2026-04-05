using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Storage;

namespace TheTechIdea.Beep.StreamandEvents.ObjectStore;

/// <summary>
/// Adapts the provider-oriented <see cref="IBlobObjectStore"/> contract to the richer
/// <see cref="IBeepObjectStore"/> surface so callers can use one product-facing API
/// regardless of whether the backing store is claim-check based or provider native.
/// </summary>
public sealed class BlobObjectStoreBeepAdapter : IBeepObjectStore
{
    private readonly IBlobObjectStore _blobObjectStore;
    private readonly ObjectBucketConfig _config;

    public BlobObjectStoreBeepAdapter(IBlobObjectStore blobObjectStore, ObjectBucketConfig config)
    {
        _blobObjectStore = blobObjectStore ?? throw new ArgumentNullException(nameof(blobObjectStore));
        _config = config ?? throw new ArgumentNullException(nameof(config));

        if (string.IsNullOrWhiteSpace(config.BucketName))
            throw new ArgumentException("BucketName is required.", nameof(config));
    }

    public string BucketName => _config.BucketName;

    public async Task<ObjectInfo> PutAsync(string name, Stream data, ObjectMeta meta = null, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(data);

        meta ??= new ObjectMeta();

        await _blobObjectStore.EnsureBucketAsync(BucketName, ct).ConfigureAwait(false);

        var existing = await InfoAsync(name, ct).ConfigureAwait(false);
        var now = DateTimeOffset.UtcNow;
        var created = existing?.Created ?? now;

        var stagedUpload = await StageUploadAsync(data, _config.MaxObjectSizeBytes, ct).ConfigureAwait(false);
        try
        {
            await using var uploadStream = new FileStream(
                stagedUpload.FilePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                81920,
                useAsync: true);

            await _blobObjectStore.PutAsync(
                BucketName,
                name,
                uploadStream,
                ObjectStoreBlobMetadata.CreateBlobMetadata(meta, created, stagedUpload.Checksum),
                ct).ConfigureAwait(false);

            return ObjectStoreBlobMetadata.CreateObjectInfo(
                name,
                stagedUpload.SizeBytes,
                stagedUpload.Checksum,
                meta.ContentType,
                ObjectStoreBlobMetadata.CloneUserMetadata(meta.Headers),
                created,
                now);
        }
        finally
        {
            stagedUpload.Dispose();
        }
    }

    public async Task<ObjectResult> GetAsync(string name, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var stream = await _blobObjectStore.GetAsync(BucketName, name, ct).ConfigureAwait(false);
        if (stream is null)
            return null;

        var info = await InfoAsync(name, ct).ConfigureAwait(false)
            ?? ObjectStoreBlobMetadata.CreateObjectInfo(
                name,
                await _blobObjectStore.GetSizeAsync(BucketName, name, ct).ConfigureAwait(false) ?? 0,
                string.Empty,
                "application/octet-stream",
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
                DateTimeOffset.MinValue,
                DateTimeOffset.MinValue);

        return new ObjectResult
        {
            Info = info,
            Data = stream,
        };
    }

    public Task DeleteAsync(string name, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return _blobObjectStore.DeleteAsync(BucketName, name, ct);
    }

    public async Task<IReadOnlyList<ObjectInfo>> ListAsync(string prefix = null, CancellationToken ct = default)
    {
        var items = await _blobObjectStore.ListAsync(BucketName, prefix, ct).ConfigureAwait(false);
        return items
            .Select(ObjectStoreBlobMetadata.ToObjectInfo)
            .OrderBy(item => item.Name, StringComparer.Ordinal)
            .ToList();
    }

    public async Task<ObjectInfo> InfoAsync(string name, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var items = await _blobObjectStore.ListAsync(BucketName, name, ct).ConfigureAwait(false);
        var item = items.FirstOrDefault(candidate => string.Equals(candidate.Key, name, StringComparison.Ordinal));
        return item is null ? null : ObjectStoreBlobMetadata.ToObjectInfo(item);
    }

    public async IAsyncEnumerable<ObjectWatchEvent> WatchAsync([EnumeratorCancellation] CancellationToken ct = default)
    {
        await Task.CompletedTask.ConfigureAwait(false);
        yield break;
    }

    public async Task<ObjectBucketStatus> StatusAsync(CancellationToken ct = default)
    {
        await _blobObjectStore.EnsureBucketAsync(BucketName, ct).ConfigureAwait(false);
        var items = await ListAsync(ct: ct).ConfigureAwait(false);

        return new ObjectBucketStatus
        {
            BucketName = BucketName,
            ObjectCount = items.Count,
            TotalSizeBytes = items.Sum(item => item.SizeBytes),
        };
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static async Task<StagedUpload> StageUploadAsync(Stream data, long? maxObjectSizeBytes, CancellationToken ct)
    {
        string tempFilePath = Path.GetTempFileName();

        try
        {
            long totalBytesRead = 0;
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var tempFile = new FileStream(tempFilePath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                var buffer = new byte[81920];
                while (true)
                {
                    var bytesRead = await data.ReadAsync(buffer.AsMemory(0, buffer.Length), ct).ConfigureAwait(false);
                    if (bytesRead <= 0)
                        break;

                    totalBytesRead += bytesRead;
                    if (maxObjectSizeBytes.HasValue && totalBytesRead > maxObjectSizeBytes.Value)
                        throw new InvalidOperationException($"Object exceeds the configured maximum size of {maxObjectSizeBytes.Value} bytes.");

                    hash.AppendData(buffer.AsSpan(0, bytesRead));
                    await tempFile.WriteAsync(buffer.AsMemory(0, bytesRead), ct).ConfigureAwait(false);
                }

                await tempFile.FlushAsync(ct).ConfigureAwait(false);
            }

            return new StagedUpload(
                tempFilePath,
                totalBytesRead,
                Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant());
        }
        catch
        {
            TryDelete(tempFilePath);
            throw;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                File.Delete(path);
        }
        catch
        {
        }
    }

    private sealed class StagedUpload : IDisposable
    {
        public StagedUpload(string filePath, long sizeBytes, string checksum)
        {
            FilePath = filePath;
            SizeBytes = sizeBytes;
            Checksum = checksum;
        }

        public string FilePath { get; }
        public long SizeBytes { get; }
        public string Checksum { get; }

        public void Dispose() => TryDelete(FilePath);
    }
}