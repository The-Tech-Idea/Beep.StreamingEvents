using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// File-based <see cref="IPayloadStore"/> for the claim-check pattern.
    /// Layout: <c>{dataDir}/payloads/{claimId}.json</c> (metadata) + <c>{claimId}.bin</c> (payload bytes).
    /// </summary>
    public sealed class FilePayloadStore : IPayloadStore
    {
        private const int PayloadBufferSize = 16 * 1024;
        private readonly string _dir;
        private static readonly JsonSerializerOptions s_json = new() { WriteIndented = false };
        private readonly ILogger<FilePayloadStore>? _logger;

        public FilePayloadStore(BeepStreamConfigFile config, ILogger<FilePayloadStore>? logger = null)
        {
            var root = config?.GetString("storage.file.data.dir", "./data") ?? "./data";
            _dir = Path.Combine(root, "payloads");
            _logger = logger;
            Directory.CreateDirectory(_dir);
        }

        public FilePayloadStore(string dataDir, ILogger<FilePayloadStore>? logger = null)
        {
            _dir = Path.Combine(dataDir ?? throw new ArgumentNullException(nameof(dataDir)), "payloads");
            _logger = logger;
            Directory.CreateDirectory(_dir);
        }

        // ── IPayloadStore ─────────────────────────────────────────────────────

        public Task<PayloadStoreEntry> StoreAsync(
            ReadOnlyMemory<byte> payload,
            string contentType,
            TimeSpan? ttl = null,
            CancellationToken ct = default)
        {
            var bytes = payload.ToArray();
            var checksum = ComputeChecksum(bytes);
            var entry = new PayloadStoreEntry
            {
                ContentType = contentType,
                SizeBytes = bytes.Length,
                Checksum = checksum,
                ExpiresAt = ttl.HasValue ? DateTimeOffset.UtcNow.Add(ttl.Value) : null
            };

            // Write payload binary file
            var binPath = GetBinPath(entry.ClaimId);
            AtomicWriteBytes(binPath, bytes);

            // Write metadata JSON
            var doc = new PayloadMetaDoc
            {
                ClaimId = entry.ClaimId,
                ContentType = entry.ContentType ?? string.Empty,
                SizeBytes = entry.SizeBytes,
                Checksum = entry.Checksum,
                StoredAt = entry.StoredAt,
                ExpiresAt = entry.ExpiresAt,
                Metadata = entry.Metadata is { Count: > 0 }
                    ? new Dictionary<string, string>(entry.Metadata)
                    : null
            };
            var metaPath = GetMetaPath(entry.ClaimId);
            AtomicWrite(metaPath, doc);

            return Task.FromResult(entry);
        }

        public async Task<ReadOnlyMemory<byte>?> RetrieveAsync(string claimId, CancellationToken ct = default)
        {
            var metaPath = GetMetaPath(claimId);
            if (!File.Exists(metaPath)) return null;

            var doc = await TryLoadMetaAsync(metaPath, ct, "retrieve payload").ConfigureAwait(false);
            if (doc is null) return null;
            if (IsExpired(doc))
            {
                DeleteFiles(claimId);
                return null;
            }

            var binPath = GetBinPath(claimId);
            if (!File.Exists(binPath)) return null;

            return await ReadBytesAsync(binPath, ct).ConfigureAwait(false);
        }

        public async Task<PayloadStoreEntry?> RetrieveMetadataAsync(string claimId, CancellationToken ct = default)
        {
            var metaPath = GetMetaPath(claimId);
            if (!File.Exists(metaPath)) return null;

            var doc = await TryLoadMetaAsync(metaPath, ct, "retrieve metadata").ConfigureAwait(false);
            if (doc is null) return null;
            if (IsExpired(doc))
            {
                DeleteFiles(claimId);
                return null;
            }

            return ToEntry(doc);
        }

        public Task DeleteAsync(string claimId, CancellationToken ct = default)
        {
            DeleteFiles(claimId);
            return Task.CompletedTask;
        }

        public async Task<bool> ExistsAsync(string claimId, CancellationToken ct = default)
        {
            var metaPath = GetMetaPath(claimId);
            if (!File.Exists(metaPath)) return false;

            var doc = await TryLoadMetaAsync(metaPath, ct, "check exists").ConfigureAwait(false);
            if (doc is null) return false;
            if (IsExpired(doc))
            {
                DeleteFiles(claimId);
                return false;
            }

            return true;
        }

        public async IAsyncEnumerable<PayloadStoreEntry> ListExpiredAsync(
            [EnumeratorCancellation] CancellationToken ct = default)
        {
            foreach (var metaFile in Directory.GetFiles(_dir, "*.json"))
            {
                ct.ThrowIfCancellationRequested();
                var doc = await TryLoadMetaAsync(metaFile, ct, "list expired").ConfigureAwait(false);
                if (doc is null) continue;
                if (IsExpired(doc))
                    yield return ToEntry(doc);
            }
            await Task.CompletedTask;
        }

        public async Task<int> PurgeExpiredAsync(CancellationToken ct = default)
        {
            int count = 0;
            foreach (var metaFile in Directory.GetFiles(_dir, "*.json"))
            {
                ct.ThrowIfCancellationRequested();
                var doc = await TryLoadMetaAsync(metaFile, ct, "purge expired").ConfigureAwait(false);
                if (doc is null) continue;
                if (IsExpired(doc))
                {
                    DeleteFiles(doc.ClaimId ?? Path.GetFileNameWithoutExtension(metaFile));
                    count++;
                }
            }
            return count;
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private string GetMetaPath(string claimId)
            => Path.Combine(_dir, CrossPlatformPath.SanitizeName(claimId) + ".json");

        private string GetBinPath(string claimId)
            => Path.Combine(_dir, CrossPlatformPath.SanitizeName(claimId) + ".bin");

        private void DeleteFiles(string claimId)
        {
            var meta = GetMetaPath(claimId);
            var bin = GetBinPath(claimId);
            if (File.Exists(meta)) File.Delete(meta);
            if (File.Exists(bin)) File.Delete(bin);
        }

        private static bool IsExpired(PayloadMetaDoc doc)
            => doc.ExpiresAt.HasValue && doc.ExpiresAt.Value <= DateTimeOffset.UtcNow;

        private async Task<PayloadMetaDoc?> TryLoadMetaAsync(string path, CancellationToken cancellationToken, string operation)
        {
            try
            {
                return await FileJsonDocumentStore.ReadAsync<PayloadMetaDoc>(path, s_json, cancellationToken).ConfigureAwait(false)
                       ?? throw new InvalidOperationException($"Failed to deserialize {path}");
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex,
                    "Payload store {Operation} skipped corrupt metadata at {MetadataPath}",
                    operation,
                    path);
                return null;
            }
        }

        private static PayloadStoreEntry ToEntry(PayloadMetaDoc doc)
        {
            return new PayloadStoreEntry
            {
                ClaimId = doc.ClaimId ?? string.Empty,
                ContentType = doc.ContentType ?? string.Empty,
                SizeBytes = doc.SizeBytes,
                Checksum = doc.Checksum ?? string.Empty,
                StoredAt = doc.StoredAt,
                ExpiresAt = doc.ExpiresAt,
                Metadata = doc.Metadata ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            };
        }

        private static void AtomicWrite<T>(string path, T doc)
            => FileJsonDocumentStore.WriteAtomic(path, doc, s_json);

        private static void AtomicWriteBytes(string path, byte[] data)
        {
            EnsureDirectory(path);

            var tempPath = GetTempPath(path);
            try
            {
                using (var stream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, PayloadBufferSize, FileOptions.None))
                {
                    stream.Write(data);
                    stream.Flush(flushToDisk: true);
                }

                File.Move(tempPath, path, overwrite: true);
            }
            finally
            {
                TryDeleteTempPath(tempPath);
            }
        }

        private static async Task<byte[]> ReadBytesAsync(string path, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            await using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete,
                PayloadBufferSize,
                FileOptions.Asynchronous | FileOptions.SequentialScan);

            if (stream.Length == 0)
                return Array.Empty<byte>();

            if (stream.Length > int.MaxValue)
                throw new IOException($"Payload file '{path}' exceeds the supported size.");

            var buffer = new byte[checked((int)stream.Length)];
            var offset = 0;
            while (offset < buffer.Length)
            {
                var read = await stream.ReadAsync(buffer.AsMemory(offset), cancellationToken).ConfigureAwait(false);
                if (read == 0)
                    throw new EndOfStreamException($"Unexpected end of payload file '{path}'.");

                offset += read;
            }

            return buffer;
        }

        private static void EnsureDirectory(string path)
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);
        }

        private static string GetTempPath(string path)
        {
            var directory = Path.GetDirectoryName(path) ?? string.Empty;
            var fileName = Path.GetFileName(path);
            return Path.Combine(directory, $".{fileName}.{Guid.NewGuid():N}.tmp");
        }

        private static void TryDeleteTempPath(string path)
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        private static string ComputeChecksum(byte[] data)
        {
            var hash = SHA256.HashData(data);
            return Convert.ToHexString(hash).ToLowerInvariant();
        }

        // ── Inner document ────────────────────────────────────────────────────

        private sealed class PayloadMetaDoc
        {
            public string? ClaimId { get; set; }
            public string? ContentType { get; set; }
            public long SizeBytes { get; set; }
            public string? Checksum { get; set; }
            public DateTimeOffset StoredAt { get; set; }
            public DateTimeOffset? ExpiresAt { get; set; }
            public Dictionary<string, string>? Metadata { get; set; }
        }
    }
}
