using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// File-backed <see cref="IDistributedStreamStateStore{T}"/>.
    /// Layout: <c>{dataDir}/distributed_state/{sanitizedKey}.json</c>.
    /// </summary>
    public sealed class FileDistributedStateStore<T> : IDistributedStreamStateStore<T>
    {
        private sealed class StateDoc
        {
            public string Key { get; set; } = "";
            public string ValueJson { get; set; } = "";
            public long Version { get; set; }
            public string UpdatedAt { get; set; } = "";
            public string? ExpiresAt { get; set; }
        }

        private readonly string _storeDir;
        private readonly StreamStateStoreOptions _options;

        public FileDistributedStateStore(BeepStreamConfigFile config, StreamStateStoreOptions? options = null)
        {
            var dataDir = config?.GetString("storage.file.data.dir", "./data") ?? "./data";
            _storeDir = Path.Combine(dataDir, "distributed_state");
            _options = options ?? new StreamStateStoreOptions();
            Directory.CreateDirectory(_storeDir);
        }

        public FileDistributedStateStore(string dataDir, StreamStateStoreOptions? options = null)
        {
            _storeDir = Path.Combine(dataDir, "distributed_state");
            _options = options ?? new StreamStateStoreOptions();
            Directory.CreateDirectory(_storeDir);
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private string Prefix(string key) =>
            string.IsNullOrEmpty(_options.KeyPrefix) ? key : $"{_options.KeyPrefix}:{key}";

        private DateTimeOffset? CalcExpiry(TimeSpan? ttl)
        {
            var effective = ttl ?? _options.DefaultTtl;
            return effective.HasValue ? DateTimeOffset.UtcNow.Add(effective.Value) : null;
        }

        private string DocPath(string prefixedKey) =>
            Path.Combine(_storeDir, $"{CrossPlatformPath.SanitizeName(prefixedKey)}.json");

        private static bool IsExpired(StateDoc doc) =>
            doc.ExpiresAt is not null && DateTimeOffset.UtcNow > DateTimeOffset.Parse(doc.ExpiresAt);

        private static StateStoreEntry<T>? ToEntry(StateDoc doc)
        {
            var entry = new StateStoreEntry<T>
            {
                Key       = doc.Key,
                Value     = JsonSerializer.Deserialize<T>(doc.ValueJson)!,
                Version   = doc.Version,
                UpdatedAt = DateTimeOffset.Parse(doc.UpdatedAt),
                ExpiresAt = doc.ExpiresAt is not null ? DateTimeOffset.Parse(doc.ExpiresAt) : null
            };
            return entry.IsExpired ? null : entry;
        }

        // ── IDistributedStreamStateStore<T> ───────────────────────────────────

        public async Task<StateStoreEntry<T>> GetAsync(string key, CancellationToken cancellationToken = default)
        {
            var pk = Prefix(key);
            var path = DocPath(pk);
            if (!File.Exists(path)) return null!;
            var doc = await ReadDocAsync(path, cancellationToken).ConfigureAwait(false);
            if (doc is null) return null!;
            return ToEntry(doc)!;
        }

        public async Task<StateStoreEntry<T>> SetAsync(
            string key,
            T value,
            TimeSpan? ttl = null,
            CancellationToken cancellationToken = default)
        {
            var pk = Prefix(key);
            var path = DocPath(pk);
            var now = DateTimeOffset.UtcNow;
            var expiry = CalcExpiry(ttl);

            long newVersion = 1;
            if (File.Exists(path))
            {
                var existing = await ReadDocAsync(path, cancellationToken).ConfigureAwait(false);
                if (existing is not null)
                    newVersion = existing.Version + 1;
            }

            var doc = new StateDoc
            {
                Key       = pk,
                ValueJson = JsonSerializer.Serialize(value),
                Version   = newVersion,
                UpdatedAt = now.ToString("O"),
                ExpiresAt = expiry?.ToString("O")
            };
            await WriteDocAsync(path, doc, cancellationToken).ConfigureAwait(false);

            return new StateStoreEntry<T>
            {
                Key = pk, Value = value, Version = newVersion, UpdatedAt = now, ExpiresAt = expiry
            };
        }

        public async Task<StateStoreEntry<T>> SetIfVersionAsync(
            string key,
            T value,
            long expectedVersion,
            TimeSpan? ttl = null,
            CancellationToken cancellationToken = default)
        {
            var pk = Prefix(key);
            var path = DocPath(pk);
            var now = DateTimeOffset.UtcNow;
            var expiry = CalcExpiry(ttl);

            if (expectedVersion == 0)
            {
                // Insert-if-absent
                if (File.Exists(path))
                {
                    var existing = await ReadDocAsync(path, cancellationToken).ConfigureAwait(false);
                    if (existing is not null && !IsExpired(existing))
                        throw new OptimisticConcurrencyException(key, expectedVersion, existing.Version);
                }

                var doc = new StateDoc
                {
                    Key = pk, ValueJson = JsonSerializer.Serialize(value),
                    Version = 1, UpdatedAt = now.ToString("O"), ExpiresAt = expiry?.ToString("O")
                };
                await WriteDocAsync(path, doc, cancellationToken).ConfigureAwait(false);
                return new StateStoreEntry<T>
                {
                    Key = pk, Value = value, Version = 1, UpdatedAt = now, ExpiresAt = expiry
                };
            }

            // Normal CAS
            if (!File.Exists(path))
                throw new OptimisticConcurrencyException(key, expectedVersion, 0);

            var current = await ReadDocAsync(path, cancellationToken).ConfigureAwait(false);
            if (current is null || current.Version != expectedVersion)
                throw new OptimisticConcurrencyException(key, expectedVersion, current?.Version ?? 0);

            var newVer = expectedVersion + 1;
            var updated = new StateDoc
            {
                Key = pk, ValueJson = JsonSerializer.Serialize(value),
                Version = newVer, UpdatedAt = now.ToString("O"), ExpiresAt = expiry?.ToString("O")
            };
            await WriteDocAsync(path, updated, cancellationToken).ConfigureAwait(false);

            return new StateStoreEntry<T>
            {
                Key = pk, Value = value, Version = newVer, UpdatedAt = now, ExpiresAt = expiry
            };
        }

        public Task<bool> DeleteAsync(string key, CancellationToken cancellationToken = default)
        {
            var path = DocPath(Prefix(key));
            if (!File.Exists(path)) return Task.FromResult(false);
            File.Delete(path);
            return Task.FromResult(true);
        }

        public async Task<bool> DeleteIfVersionAsync(
            string key,
            long expectedVersion,
            CancellationToken cancellationToken = default)
        {
            var pk = Prefix(key);
            var path = DocPath(pk);
            if (!File.Exists(path)) return false;
            var doc = await ReadDocAsync(path, cancellationToken).ConfigureAwait(false);
            if (doc is null || doc.Version != expectedVersion) return false;
            File.Delete(path);
            return true;
        }

        public async Task<bool> ExistsAsync(string key, CancellationToken cancellationToken = default)
        {
            var pk = Prefix(key);
            var path = DocPath(pk);
            if (!File.Exists(path)) return false;
            var doc = await ReadDocAsync(path, cancellationToken).ConfigureAwait(false);
            return doc is not null && !IsExpired(doc);
        }

        public async IAsyncEnumerable<StateStoreEntry<T>> ScanAsync(
            string prefix,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            if (!Directory.Exists(_storeDir)) yield break;
            var pk = Prefix(prefix);
            foreach (var file in Directory.GetFiles(_storeDir, "*.json"))
            {
                var doc = await ReadDocAsync(file, cancellationToken).ConfigureAwait(false);
                if (doc is null) continue;
                if (!doc.Key.StartsWith(pk, StringComparison.Ordinal)) continue;
                var entry = ToEntry(doc);
                if (entry is not null)
                    yield return entry;
            }
        }

        public async IAsyncEnumerable<StateStoreEntry<T>> WatchAsync(
            string key,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var pk = Prefix(key);
            var path = DocPath(pk);
            long lastVersion = -1;

            while (!cancellationToken.IsCancellationRequested)
            {
                if (File.Exists(path))
                {
                    var doc = await ReadDocAsync(path, cancellationToken).ConfigureAwait(false);
                    if (doc is not null)
                    {
                        var entry = ToEntry(doc);
                        if (entry is not null && entry.Version != lastVersion)
                        {
                            lastVersion = entry.Version;
                            yield return entry;
                        }
                    }
                }

                await Task.Delay(250, cancellationToken).ConfigureAwait(false);
            }
        }

        // ── I/O ───────────────────────────────────────────────────────────────

        private static async Task<StateDoc?> ReadDocAsync(string path, CancellationToken ct)
        {
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
                return await JsonSerializer.DeserializeAsync<StateDoc>(stream, cancellationToken: ct).ConfigureAwait(false);
            }
            catch { return null; }
        }

        private static async Task WriteDocAsync(string path, StateDoc doc, CancellationToken ct)
        {
            var tmp = path + ".tmp";
            using (var stream = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, useAsync: true))
            {
                await JsonSerializer.SerializeAsync(stream, doc, cancellationToken: ct).ConfigureAwait(false);
            }
            File.Move(tmp, path, overwrite: true);
        }
    }
}
