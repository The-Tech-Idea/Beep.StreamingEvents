using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// File-based <see cref="IPayloadStore"/> for the claim-check pattern.
    /// Layout: <c>{dataDir}/payloads/{claimId}.json</c> (metadata) + <c>{claimId}.bin</c> (payload bytes).
    /// </summary>
    public sealed class FilePayloadStore : IPayloadStore
    {
        private readonly string _dir;
        private static readonly JsonSerializerOptions s_json = new() { WriteIndented = false };

        public FilePayloadStore(BeepStreamConfigFile config)
        {
            var root = config?.GetString("storage.file.data.dir", "./data") ?? "./data";
            _dir = Path.Combine(root, "payloads");
            Directory.CreateDirectory(_dir);
        }

        public FilePayloadStore(string dataDir)
        {
            _dir = Path.Combine(dataDir ?? throw new ArgumentNullException(nameof(dataDir)), "payloads");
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

        public Task<ReadOnlyMemory<byte>?> RetrieveAsync(string claimId, CancellationToken ct = default)
        {
            var metaPath = GetMetaPath(claimId);
            if (!File.Exists(metaPath)) return Task.FromResult<ReadOnlyMemory<byte>?>(null);

            var doc = LoadMeta(metaPath);
            if (IsExpired(doc))
            {
                DeleteFiles(claimId);
                return Task.FromResult<ReadOnlyMemory<byte>?>(null);
            }

            var binPath = GetBinPath(claimId);
            if (!File.Exists(binPath)) return Task.FromResult<ReadOnlyMemory<byte>?>(null);

            return Task.FromResult<ReadOnlyMemory<byte>?>(File.ReadAllBytes(binPath));
        }

        public Task<PayloadStoreEntry?> RetrieveMetadataAsync(string claimId, CancellationToken ct = default)
        {
            var metaPath = GetMetaPath(claimId);
            if (!File.Exists(metaPath)) return Task.FromResult<PayloadStoreEntry?>(null);

            var doc = LoadMeta(metaPath);
            if (IsExpired(doc))
            {
                DeleteFiles(claimId);
                return Task.FromResult<PayloadStoreEntry?>(null);
            }

            return Task.FromResult<PayloadStoreEntry?>(ToEntry(doc));
        }

        public Task DeleteAsync(string claimId, CancellationToken ct = default)
        {
            DeleteFiles(claimId);
            return Task.CompletedTask;
        }

        public Task<bool> ExistsAsync(string claimId, CancellationToken ct = default)
        {
            var metaPath = GetMetaPath(claimId);
            if (!File.Exists(metaPath)) return Task.FromResult(false);

            var doc = LoadMeta(metaPath);
            if (IsExpired(doc))
            {
                DeleteFiles(claimId);
                return Task.FromResult(false);
            }

            return Task.FromResult(true);
        }

        public async IAsyncEnumerable<PayloadStoreEntry> ListExpiredAsync(
            [EnumeratorCancellation] CancellationToken ct = default)
        {
            foreach (var metaFile in Directory.GetFiles(_dir, "*.json"))
            {
                ct.ThrowIfCancellationRequested();
                var doc = LoadMeta(metaFile);
                if (IsExpired(doc))
                    yield return ToEntry(doc);
            }
            await Task.CompletedTask;
        }

        public Task<int> PurgeExpiredAsync(CancellationToken ct = default)
        {
            int count = 0;
            foreach (var metaFile in Directory.GetFiles(_dir, "*.json"))
            {
                var doc = LoadMeta(metaFile);
                if (IsExpired(doc))
                {
                    DeleteFiles(doc.ClaimId ?? Path.GetFileNameWithoutExtension(metaFile));
                    count++;
                }
            }
            return Task.FromResult(count);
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

        private static PayloadMetaDoc LoadMeta(string path)
        {
            var json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<PayloadMetaDoc>(json)
                   ?? throw new InvalidOperationException($"Failed to deserialize {path}");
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
        {
            var tmp = path + ".tmp";
            var json = JsonSerializer.Serialize(doc, s_json);
            File.WriteAllText(tmp, json);
            File.Move(tmp, path, overwrite: true);
        }

        private static void AtomicWriteBytes(string path, byte[] data)
        {
            var tmp = path + ".tmp";
            File.WriteAllBytes(tmp, data);
            File.Move(tmp, path, overwrite: true);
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
