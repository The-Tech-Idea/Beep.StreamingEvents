using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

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
        private readonly ILogger<FileDistributedStateStore<T>>? _logger;

        public FileDistributedStateStore(BeepStreamConfigFile config, StreamStateStoreOptions? options = null, ILogger<FileDistributedStateStore<T>>? logger = null)
        {
            var dataDir = config?.GetString("storage.file.data.dir", "./data") ?? "./data";
            _storeDir = Path.Combine(dataDir, "distributed_state");
            _options = options ?? new StreamStateStoreOptions();
            _logger = logger;
            Directory.CreateDirectory(_storeDir);
        }

        public FileDistributedStateStore(string dataDir, StreamStateStoreOptions? options = null, ILogger<FileDistributedStateStore<T>>? logger = null)
        {
            _storeDir = Path.Combine(dataDir, "distributed_state");
            _options = options ?? new StreamStateStoreOptions();
            _logger = logger;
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

        private StateStoreEntry<T>? TryToEntry(StateDoc doc, string path, string operation)
        {
            try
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
            catch (Exception ex)
            {
                _logger?.LogWarning(ex,
                    "Distributed state store {Operation} skipped corrupt state record at {StatePath}",
                    operation,
                    path);
                return null;
            }
        }

        // ── IDistributedStreamStateStore<T> ───────────────────────────────────

        public async Task<StateStoreEntry<T>> GetAsync(string key, CancellationToken cancellationToken = default)
        {
            var pk = Prefix(key);
            var path = DocPath(pk);
            if (!File.Exists(path)) return null!;
            var doc = await ReadDocAsync(path, cancellationToken, "get").ConfigureAwait(false);
            if (doc is null) return null!;
            return TryToEntry(doc, path, "get")!;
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
                var existing = await ReadDocAsync(path, cancellationToken, "set").ConfigureAwait(false);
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
                    var existing = await ReadDocAsync(path, cancellationToken, "set if version").ConfigureAwait(false);
                    if (existing is not null && TryToEntry(existing, path, "set if version") is not null)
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

            var current = await ReadDocAsync(path, cancellationToken, "set if version").ConfigureAwait(false);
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
            var doc = await ReadDocAsync(path, cancellationToken, "delete if version").ConfigureAwait(false);
            if (doc is null || doc.Version != expectedVersion) return false;
            File.Delete(path);
            return true;
        }

        public async Task<bool> ExistsAsync(string key, CancellationToken cancellationToken = default)
        {
            var pk = Prefix(key);
            var path = DocPath(pk);
            if (!File.Exists(path)) return false;
            var doc = await ReadDocAsync(path, cancellationToken, "exists").ConfigureAwait(false);
            return doc is not null && TryToEntry(doc, path, "exists") is not null;
        }

        public async IAsyncEnumerable<StateStoreEntry<T>> ScanAsync(
            string prefix,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            if (!Directory.Exists(_storeDir)) yield break;
            var pk = Prefix(prefix);
            foreach (var file in Directory.GetFiles(_storeDir, "*.json"))
            {
                var doc = await ReadDocAsync(file, cancellationToken, "scan").ConfigureAwait(false);
                if (doc is null) continue;
                if (!doc.Key.StartsWith(pk, StringComparison.Ordinal)) continue;
                var entry = TryToEntry(doc, file, "scan");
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
            DateTime lastObservedWriteUtc = DateTime.MinValue;

            while (!cancellationToken.IsCancellationRequested)
            {
                if (File.Exists(path))
                {
                    var currentWriteUtc = File.GetLastWriteTimeUtc(path);
                    if (currentWriteUtc != lastObservedWriteUtc)
                    {
                        lastObservedWriteUtc = currentWriteUtc;
                        var doc = await ReadDocAsync(path, cancellationToken, "watch").ConfigureAwait(false);
                        if (doc is null)
                        {
                            await Task.Delay(250, cancellationToken).ConfigureAwait(false);
                            continue;
                        }

                        var entry = TryToEntry(doc, path, "watch");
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

        private async Task<StateDoc?> ReadDocAsync(string path, CancellationToken ct, string operation)
        {
            try
            {
                return await FileJsonDocumentStore.ReadAsync<StateDoc>(path, cancellationToken: ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex,
                    "Distributed state store {Operation} skipped corrupt state document at {StatePath}",
                    operation,
                    path);
                return null;
            }
        }

        private static async Task WriteDocAsync(string path, StateDoc doc, CancellationToken ct)
            => await FileJsonDocumentStore.WriteAtomicAsync(path, doc, cancellationToken: ct).ConfigureAwait(false);
    }
}
