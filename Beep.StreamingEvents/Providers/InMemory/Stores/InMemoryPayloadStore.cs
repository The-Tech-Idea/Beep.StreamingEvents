using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Thread-safe in-memory implementation of <see cref="IPayloadStore"/>.
    /// Payloads are keyed by claim ID, checksummed with SHA-256, and optionally expired.
    /// A background timer sweeps expired entries periodically.
    /// </summary>
    public sealed class InMemoryPayloadStore : IPayloadStore, IAsyncDisposable
    {
        private readonly ConcurrentDictionary<string, (PayloadStoreEntry Meta, byte[] Data)> _store
            = new(StringComparer.OrdinalIgnoreCase);

        private readonly Timer _gcTimer;
        private volatile bool _disposed;

        /// <param name="gcInterval">How often to sweep expired entries. Default: 5 minutes.</param>
        public InMemoryPayloadStore(TimeSpan? gcInterval = null)
        {
            var interval = gcInterval ?? TimeSpan.FromMinutes(5);
            _gcTimer = new Timer(
                static state => _ = ((InMemoryPayloadStore)state!).PurgeExpiredAsync(),
                this,
                interval,
                interval);
        }

        // ── Store ─────────────────────────────────────────────────────────────

        public Task<PayloadStoreEntry> StoreAsync(
            ReadOnlyMemory<byte> payload,
            string contentType,
            TimeSpan? ttl = null,
            CancellationToken ct = default)
        {
            var bytes    = payload.ToArray();
            var checksum = ComputeChecksum(bytes);
            var entry    = new PayloadStoreEntry
            {
                ContentType = contentType,
                SizeBytes   = bytes.Length,
                Checksum    = checksum,
                ExpiresAt   = ttl.HasValue ? DateTimeOffset.UtcNow.Add(ttl.Value) : (DateTimeOffset?)null
            };

            _store[entry.ClaimId] = (entry, bytes);
            return Task.FromResult(entry);
        }

        // ── Retrieve ──────────────────────────────────────────────────────────

        public Task<ReadOnlyMemory<byte>?> RetrieveAsync(string claimId, CancellationToken ct = default)
        {
            if (!_store.TryGetValue(claimId, out var record)) return Task.FromResult<ReadOnlyMemory<byte>?>(null);
            if (IsExpired(record.Meta))
            {
                _store.TryRemove(claimId, out _);
                return Task.FromResult<ReadOnlyMemory<byte>?>(null);
            }
            return Task.FromResult<ReadOnlyMemory<byte>?>(record.Data);
        }

        public Task<PayloadStoreEntry?> RetrieveMetadataAsync(string claimId, CancellationToken ct = default)
        {
            if (!_store.TryGetValue(claimId, out var record)) return Task.FromResult<PayloadStoreEntry?>(null);
            if (IsExpired(record.Meta))
            {
                _store.TryRemove(claimId, out _);
                return Task.FromResult<PayloadStoreEntry?>(null);
            }
            return Task.FromResult<PayloadStoreEntry?>(record.Meta);
        }

        // ── Delete ────────────────────────────────────────────────────────────

        public Task DeleteAsync(string claimId, CancellationToken ct = default)
        {
            _store.TryRemove(claimId, out _);
            return Task.CompletedTask;
        }

        public Task<bool> ExistsAsync(string claimId, CancellationToken ct = default)
        {
            if (!_store.TryGetValue(claimId, out var record)) return Task.FromResult(false);
            if (IsExpired(record.Meta))
            {
                _store.TryRemove(claimId, out _);
                return Task.FromResult(false);
            }
            return Task.FromResult(true);
        }

        // ── Expiry ────────────────────────────────────────────────────────────

        public async IAsyncEnumerable<PayloadStoreEntry> ListExpiredAsync(
            [EnumeratorCancellation] CancellationToken ct = default)
        {
            foreach (var kv in _store)
            {
                ct.ThrowIfCancellationRequested();
                if (IsExpired(kv.Value.Meta))
                    yield return kv.Value.Meta;
            }
            await Task.CompletedTask; // keep async
        }

        public Task<int> PurgeExpiredAsync(CancellationToken ct = default)
        {
            int count = 0;
            foreach (var kv in _store)
            {
                if (IsExpired(kv.Value.Meta) && _store.TryRemove(kv.Key, out _))
                    count++;
            }
            return Task.FromResult(count);
        }

        // ── Dispose ───────────────────────────────────────────────────────────

        public ValueTask DisposeAsync()
        {
            if (_disposed) return ValueTask.CompletedTask;
            _disposed = true;
            _gcTimer.Dispose();
            _store.Clear();
            return ValueTask.CompletedTask;
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private static bool IsExpired(PayloadStoreEntry entry)
            => entry.ExpiresAt.HasValue && entry.ExpiresAt.Value <= DateTimeOffset.UtcNow;

        private static string ComputeChecksum(byte[] data)
        {
            var hash = SHA256.HashData(data);
            return Convert.ToHexString(hash).ToLowerInvariant();
        }
    }
}
