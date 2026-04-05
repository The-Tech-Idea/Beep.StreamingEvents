using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using LiteDB;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// LiteDB-backed <see cref="IDistributedStreamStateStore{T}"/>.
    /// Collection: <c>_distributed_state</c>. Features versioned entries, TTL support,
    /// optimistic concurrency, prefix scanning, and poll-based change watching.
    /// </summary>
    public sealed class LiteDBDistributedStateStore<T> : IDistributedStreamStateStore<T>
    {
        private sealed class StateDoc
        {
            [BsonId]
            public string Key { get; set; } = "";
            public string ValueJson { get; set; } = "";
            public long Version { get; set; }
            public string UpdatedAt { get; set; } = "";
            public string? ExpiresAt { get; set; }
        }

        private readonly LiteDatabase _db;
        private readonly ILiteCollection<StateDoc> _col;
        private readonly StreamStateStoreOptions _options;

        public LiteDBDistributedStateStore(BeepStreamConfigFile config, StreamStateStoreOptions? options = null)
        {
            var connStr = config?.GetString("storage.litedb.connection.string", "Filename=beep_stream.db;Connection=shared")
                          ?? "Filename=beep_stream.db;Connection=shared";
            _db = new LiteDatabase(connStr);
            _options = options ?? new StreamStateStoreOptions();
            _col = _db.GetCollection<StateDoc>("_distributed_state");
            _col.EnsureIndex(x => x.ExpiresAt);
        }

        public LiteDBDistributedStateStore(LiteDatabase db, StreamStateStoreOptions? options = null)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
            _options = options ?? new StreamStateStoreOptions();
            _col = _db.GetCollection<StateDoc>("_distributed_state");
            _col.EnsureIndex(x => x.ExpiresAt);
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private string Prefix(string key) =>
            string.IsNullOrEmpty(_options.KeyPrefix) ? key : $"{_options.KeyPrefix}:{key}";

        private DateTimeOffset? CalcExpiry(TimeSpan? ttl)
        {
            var effective = ttl ?? _options.DefaultTtl;
            return effective.HasValue ? DateTimeOffset.UtcNow.Add(effective.Value) : null;
        }

        private static bool IsExpired(StateDoc doc)
        {
            if (doc.ExpiresAt is null) return false;
            return DateTimeOffset.UtcNow > DateTimeOffset.Parse(doc.ExpiresAt);
        }

        private static StateStoreEntry<T>? ToEntry(StateDoc doc)
        {
            var entry = new StateStoreEntry<T>
            {
                Key       = doc.Key,
                Value     = System.Text.Json.JsonSerializer.Deserialize<T>(doc.ValueJson)!,
                Version   = doc.Version,
                UpdatedAt = DateTimeOffset.Parse(doc.UpdatedAt),
                ExpiresAt = doc.ExpiresAt is not null ? DateTimeOffset.Parse(doc.ExpiresAt) : null
            };
            return entry.IsExpired ? null : entry;
        }

        // ── IDistributedStreamStateStore<T> ───────────────────────────────────

        public Task<StateStoreEntry<T>> GetAsync(string key, CancellationToken cancellationToken = default)
        {
            var pk = Prefix(key);
            var doc = _col.FindById(pk);
            if (doc is null) return Task.FromResult<StateStoreEntry<T>>(null!);
            var entry = ToEntry(doc);
            return Task.FromResult(entry!);
        }

        public Task<StateStoreEntry<T>> SetAsync(
            string key,
            T value,
            TimeSpan? ttl = null,
            CancellationToken cancellationToken = default)
        {
            var pk = Prefix(key);
            var now = DateTimeOffset.UtcNow;
            var expiry = CalcExpiry(ttl);
            var valueJson = System.Text.Json.JsonSerializer.Serialize(value);

            var existing = _col.FindById(pk);
            long newVersion;
            if (existing is not null)
            {
                newVersion = existing.Version + 1;
                existing.ValueJson = valueJson;
                existing.Version = newVersion;
                existing.UpdatedAt = now.ToString("O");
                existing.ExpiresAt = expiry?.ToString("O");
                _col.Update(existing);
            }
            else
            {
                newVersion = 1;
                _col.Insert(new StateDoc
                {
                    Key       = pk,
                    ValueJson = valueJson,
                    Version   = 1,
                    UpdatedAt = now.ToString("O"),
                    ExpiresAt = expiry?.ToString("O")
                });
            }

            return Task.FromResult(new StateStoreEntry<T>
            {
                Key = pk, Value = value, Version = newVersion, UpdatedAt = now, ExpiresAt = expiry
            });
        }

        public Task<StateStoreEntry<T>> SetIfVersionAsync(
            string key,
            T value,
            long expectedVersion,
            TimeSpan? ttl = null,
            CancellationToken cancellationToken = default)
        {
            var pk = Prefix(key);
            var now = DateTimeOffset.UtcNow;
            var expiry = CalcExpiry(ttl);
            var valueJson = System.Text.Json.JsonSerializer.Serialize(value);

            if (expectedVersion == 0)
            {
                // Insert-if-absent
                var existing = _col.FindById(pk);
                if (existing is not null && !IsExpired(existing))
                    throw new OptimisticConcurrencyException(key, expectedVersion, existing.Version);

                if (existing is not null)
                {
                    // Expired — overwrite
                    existing.ValueJson = valueJson;
                    existing.Version = 1;
                    existing.UpdatedAt = now.ToString("O");
                    existing.ExpiresAt = expiry?.ToString("O");
                    _col.Update(existing);
                }
                else
                {
                    _col.Insert(new StateDoc
                    {
                        Key = pk, ValueJson = valueJson, Version = 1,
                        UpdatedAt = now.ToString("O"), ExpiresAt = expiry?.ToString("O")
                    });
                }

                return Task.FromResult(new StateStoreEntry<T>
                {
                    Key = pk, Value = value, Version = 1, UpdatedAt = now, ExpiresAt = expiry
                });
            }

            // Normal CAS
            var doc = _col.FindById(pk);
            if (doc is null)
                throw new OptimisticConcurrencyException(key, expectedVersion, 0);
            if (doc.Version != expectedVersion)
                throw new OptimisticConcurrencyException(key, expectedVersion, doc.Version);

            var newVer = expectedVersion + 1;
            doc.ValueJson = valueJson;
            doc.Version = newVer;
            doc.UpdatedAt = now.ToString("O");
            doc.ExpiresAt = expiry?.ToString("O");
            _col.Update(doc);

            return Task.FromResult(new StateStoreEntry<T>
            {
                Key = pk, Value = value, Version = newVer, UpdatedAt = now, ExpiresAt = expiry
            });
        }

        public Task<bool> DeleteAsync(string key, CancellationToken cancellationToken = default)
        {
            var pk = Prefix(key);
            return Task.FromResult(_col.Delete(pk));
        }

        public Task<bool> DeleteIfVersionAsync(
            string key,
            long expectedVersion,
            CancellationToken cancellationToken = default)
        {
            var pk = Prefix(key);
            var doc = _col.FindById(pk);
            if (doc is null || doc.Version != expectedVersion)
                return Task.FromResult(false);
            return Task.FromResult(_col.Delete(pk));
        }

        public Task<bool> ExistsAsync(string key, CancellationToken cancellationToken = default)
        {
            var pk = Prefix(key);
            var doc = _col.FindById(pk);
            if (doc is null) return Task.FromResult(false);
            return Task.FromResult(!IsExpired(doc));
        }

        public async IAsyncEnumerable<StateStoreEntry<T>> ScanAsync(
            string prefix,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var pk = Prefix(prefix);
            foreach (var doc in _col.FindAll().Where(d => d.Key.StartsWith(pk, StringComparison.Ordinal)))
            {
                var entry = ToEntry(doc);
                if (entry is not null)
                    yield return entry;
            }
            await Task.CompletedTask.ConfigureAwait(false);
        }

        public async IAsyncEnumerable<StateStoreEntry<T>> WatchAsync(
            string key,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            // LiteDB has no change notifications — poll-based implementation
            var pk = Prefix(key);
            long lastVersion = -1;

            while (!cancellationToken.IsCancellationRequested)
            {
                var doc = _col.FindById(pk);
                if (doc is not null)
                {
                    var entry = ToEntry(doc);
                    if (entry is not null && entry.Version != lastVersion)
                    {
                        lastVersion = entry.Version;
                        yield return entry;
                    }
                }

                await Task.Delay(250, cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
