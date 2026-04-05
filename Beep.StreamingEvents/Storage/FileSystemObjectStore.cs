using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.ObjectStore;

namespace TheTechIdea.Beep.StreamandEvents.Storage;

/// <summary>
/// Built-in <see cref="IBlobObjectStore"/> implementation that stores objects as files on the local filesystem.
/// Useful for warm-tier archival on the same machine or a network-attached volume.
/// </summary>
public sealed class FileSystemObjectStore : IBlobObjectStore
{
    private readonly string _rootPath;

    public string ProviderName => "filesystem";

    /// <summary>
    /// Creates a new <see cref="FileSystemObjectStore"/>.
    /// </summary>
    /// <param name="rootPath">Root directory for all buckets. Each bucket becomes a subdirectory.</param>
    public FileSystemObjectStore(string rootPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);
        _rootPath = Path.GetFullPath(rootPath);
    }

    public Task PutAsync(string bucket, string key, Stream data,
        IDictionary<string, string> metadata, CancellationToken ct = default)
    {
        var filePath = ResolvePath(bucket, key);
        Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);

        using var fs = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        data.CopyTo(fs);

        if (metadata is { Count: > 0 })
        {
            var metaPath = filePath + ".meta.json";
            var json = JsonSerializer.Serialize(metadata);
            File.WriteAllText(metaPath, json);
        }

        return Task.CompletedTask;
    }

    public Task<Stream> GetAsync(string bucket, string key, CancellationToken ct = default)
    {
        var filePath = ResolvePath(bucket, key);
        if (!File.Exists(filePath))
            return Task.FromResult<Stream>(null);

        Stream stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        return Task.FromResult(stream);
    }

    public Task DeleteAsync(string bucket, string key, CancellationToken ct = default)
    {
        var filePath = ResolvePath(bucket, key);
        if (File.Exists(filePath))
            File.Delete(filePath);

        var metaPath = filePath + ".meta.json";
        if (File.Exists(metaPath))
            File.Delete(metaPath);

        return Task.CompletedTask;
    }

    public Task<bool> ExistsAsync(string bucket, string key, CancellationToken ct = default)
    {
        var filePath = ResolvePath(bucket, key);
        return Task.FromResult(File.Exists(filePath));
    }

    public Task<IReadOnlyList<BlobObjectInfo>> ListAsync(string bucket, string prefix, CancellationToken ct = default)
    {
        var bucketPath = Path.Combine(_rootPath, SanitizeBucket(bucket));
        if (!Directory.Exists(bucketPath))
            return Task.FromResult<IReadOnlyList<BlobObjectInfo>>([]);

        var searchDir = string.IsNullOrEmpty(prefix)
            ? bucketPath
            : Path.Combine(bucketPath, prefix.Replace('/', Path.DirectorySeparatorChar));

        if (!Directory.Exists(searchDir))
            searchDir = bucketPath;

        var files = Directory.EnumerateFiles(searchDir, "*", SearchOption.AllDirectories)
            .Where(f => !f.EndsWith(".meta.json", StringComparison.OrdinalIgnoreCase));

        var results = new List<BlobObjectInfo>();
        foreach (var file in files)
        {
            var fi = new FileInfo(file);
            var relativeKey = Path.GetRelativePath(bucketPath, file).Replace(Path.DirectorySeparatorChar, '/');

            if (!string.IsNullOrEmpty(prefix) && !relativeKey.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                continue;

            var metadata = ReadMetadata(file);

            results.Add(ObjectStoreBlobMetadata.CreateBlobObjectInfo(
                relativeKey,
                fi.Length,
                fi.LastWriteTimeUtc,
                metadata));
        }

        return Task.FromResult<IReadOnlyList<BlobObjectInfo>>(results);
    }

    public Task<long?> GetSizeAsync(string bucket, string key, CancellationToken ct = default)
    {
        var filePath = ResolvePath(bucket, key);
        if (!File.Exists(filePath))
            return Task.FromResult<long?>(null);
        return Task.FromResult<long?>(new FileInfo(filePath).Length);
    }

    public Task EnsureBucketAsync(string bucket, CancellationToken ct = default)
    {
        var bucketPath = Path.Combine(_rootPath, SanitizeBucket(bucket));
        Directory.CreateDirectory(bucketPath);
        return Task.CompletedTask;
    }

    // ── Helpers ──────────────────────────────────────────────────────────

    private string ResolvePath(string bucket, string key)
    {
        var safeBucket = SanitizeBucket(bucket);
        var safeKey = key.Replace('/', Path.DirectorySeparatorChar);
        return Path.Combine(_rootPath, safeBucket, safeKey);
    }

    private static string SanitizeBucket(string bucket) =>
        string.Join("_", bucket.Split(Path.GetInvalidFileNameChars()));

    private static IReadOnlyDictionary<string, string> ReadMetadata(string filePath)
    {
        var metaPath = filePath + ".meta.json";
        if (!File.Exists(metaPath))
            return new Dictionary<string, string>();

        try
        {
            var json = File.ReadAllText(metaPath);
            return JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? new Dictionary<string, string>();
        }
        catch
        {
            return new Dictionary<string, string>();
        }
    }
}
