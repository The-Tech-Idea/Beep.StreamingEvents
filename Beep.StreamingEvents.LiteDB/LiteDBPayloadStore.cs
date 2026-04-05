using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LiteDB;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// LiteDB-backed <see cref="IPayloadStore"/> for the claim-check pattern.
    /// Stores large payloads as byte arrays with SHA-256 checksums and optional TTL.
    /// </summary>
    public sealed class LiteDBPayloadStore : IPayloadStore
    {
        private readonly ILiteCollection<PayloadDoc> _col;

        public LiteDBPayloadStore(BeepStreamConfigFile config)
        {
            var connStr = config?.GetString("storage.litedb.connection.string", "Filename=beep_stream.db;Connection=shared")
                          ?? "Filename=beep_stream.db;Connection=shared";
            var db = new LiteDatabase(connStr);
            _col = db.GetCollection<PayloadDoc>("_payload_store");
            _col.EnsureIndex(x => x.ExpiresAt);
        }

        public LiteDBPayloadStore(LiteDatabase db)
        {
            _col = (db ?? throw new ArgumentNullException(nameof(db)))
                .GetCollection<PayloadDoc>("_payload_store");
            _col.EnsureIndex(x => x.ExpiresAt);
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

            var doc = new PayloadDoc
            {
                ClaimId = entry.ClaimId,
                ContentType = entry.ContentType ?? string.Empty,
                SizeBytes = entry.SizeBytes,
                Checksum = entry.Checksum,
                StoredAt = entry.StoredAt,
                ExpiresAt = entry.ExpiresAt,
                MetadataJson = entry.Metadata is { Count: > 0 }
                    ? System.Text.Json.JsonSerializer.Serialize(entry.Metadata)
                    : null,
                PayloadBytes = bytes
            };

            _col.Insert(doc);
            return Task.FromResult(entry);
        }

        public Task<ReadOnlyMemory<byte>?> RetrieveAsync(string claimId, CancellationToken ct = default)
        {
            var doc = _col.FindById(claimId);
            if (doc == null) return Task.FromResult<ReadOnlyMemory<byte>?>(null);
            if (IsExpired(doc))
            {
                _col.Delete(claimId);
                return Task.FromResult<ReadOnlyMemory<byte>?>(null);
            }
            return Task.FromResult<ReadOnlyMemory<byte>?>(doc.PayloadBytes);
        }

        public Task<PayloadStoreEntry?> RetrieveMetadataAsync(string claimId, CancellationToken ct = default)
        {
            var doc = _col.FindById(claimId);
            if (doc == null) return Task.FromResult<PayloadStoreEntry?>(null);
            if (IsExpired(doc))
            {
                _col.Delete(claimId);
                return Task.FromResult<PayloadStoreEntry?>(null);
            }
            return Task.FromResult<PayloadStoreEntry?>(ToEntry(doc));
        }

        public Task DeleteAsync(string claimId, CancellationToken ct = default)
        {
            _col.Delete(claimId);
            return Task.CompletedTask;
        }

        public Task<bool> ExistsAsync(string claimId, CancellationToken ct = default)
        {
            var doc = _col.FindById(claimId);
            if (doc == null) return Task.FromResult(false);
            if (IsExpired(doc))
            {
                _col.Delete(claimId);
                return Task.FromResult(false);
            }
            return Task.FromResult(true);
        }

        public async IAsyncEnumerable<PayloadStoreEntry> ListExpiredAsync(
            [EnumeratorCancellation] CancellationToken ct = default)
        {
            var now = DateTimeOffset.UtcNow;
            var docs = _col.FindAll();
            foreach (var doc in docs)
            {
                ct.ThrowIfCancellationRequested();
                if (doc.ExpiresAt.HasValue && doc.ExpiresAt.Value <= now)
                    yield return ToEntry(doc);
            }
            await Task.CompletedTask;
        }

        public Task<int> PurgeExpiredAsync(CancellationToken ct = default)
        {
            var now = DateTimeOffset.UtcNow;
            int count = 0;
            var docs = _col.FindAll();
            foreach (var doc in docs)
            {
                if (doc.ExpiresAt.HasValue && doc.ExpiresAt.Value <= now)
                {
                    _col.Delete(doc.ClaimId);
                    count++;
                }
            }
            return Task.FromResult(count);
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private static bool IsExpired(PayloadDoc doc)
            => doc.ExpiresAt.HasValue && doc.ExpiresAt.Value <= DateTimeOffset.UtcNow;

        private static PayloadStoreEntry ToEntry(PayloadDoc doc)
        {
            Dictionary<string, string>? meta = null;
            if (!string.IsNullOrEmpty(doc.MetadataJson))
                meta = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(doc.MetadataJson);

            return new PayloadStoreEntry
            {
                ClaimId = doc.ClaimId,
                ContentType = doc.ContentType,
                SizeBytes = doc.SizeBytes,
                Checksum = doc.Checksum,
                StoredAt = doc.StoredAt,
                ExpiresAt = doc.ExpiresAt,
                Metadata = meta ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            };
        }

        private static string ComputeChecksum(byte[] data)
        {
            var hash = SHA256.HashData(data);
            return Convert.ToHexString(hash).ToLowerInvariant();
        }

        // ── Inner document ────────────────────────────────────────────────────

        private sealed class PayloadDoc
        {
            [BsonId]
            public string ClaimId { get; set; } = string.Empty;

            public string ContentType { get; set; } = string.Empty;
            public long SizeBytes { get; set; }
            public string Checksum { get; set; } = string.Empty;
            public DateTimeOffset StoredAt { get; set; }
            public DateTimeOffset? ExpiresAt { get; set; }
            public string? MetadataJson { get; set; }
            public byte[] PayloadBytes { get; set; } = Array.Empty<byte>();
        }
    }
}
