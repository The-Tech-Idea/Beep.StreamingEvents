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
    /// File-backed <see cref="IMaterializedView{TKey,TValue}"/>.
    /// Layout: <c>{dataDir}/materialized_view/{viewName}/{hash(key)}.json</c>.
    /// TKey and TValue are serialized as JSON.
    /// </summary>
    public sealed class FileMaterializedView<TKey, TValue> : IMaterializedView<TKey, TValue>
    {
        private sealed class ViewDoc
        {
            public string KeyJson { get; set; } = "";
            public string ValueJson { get; set; } = "";
        }

        private readonly string _viewDir;
        private readonly ILogger<FileMaterializedView<TKey, TValue>>? _logger;

        public event EventHandler<MaterializedViewUpdatedArgs<TKey, TValue>>? OnUpdated;

        public FileMaterializedView(BeepStreamConfigFile config, string viewName = "default", ILogger<FileMaterializedView<TKey, TValue>>? logger = null)
        {
            var dataDir = config?.GetString("storage.file.data.dir", "./data") ?? "./data";
            _viewDir = Path.Combine(dataDir, "materialized_view", CrossPlatformPath.SanitizeName(viewName ?? "default"));
            _logger = logger;
            Directory.CreateDirectory(_viewDir);
        }

        public FileMaterializedView(string dataDir, string viewName = "default", ILogger<FileMaterializedView<TKey, TValue>>? logger = null)
        {
            _viewDir = Path.Combine(dataDir, "materialized_view", CrossPlatformPath.SanitizeName(viewName ?? "default"));
            _logger = logger;
            Directory.CreateDirectory(_viewDir);
        }

        // ── IMaterializedView ─────────────────────────────────────────────────

        public async Task<TValue?> GetAsync(TKey key, CancellationToken cancellationToken = default)
        {
            var path = KeyPath(key);
            if (!File.Exists(path)) return default;
            var doc = await ReadDocAsync(path, cancellationToken, "get").ConfigureAwait(false);
            if (doc is null) return default;
            return TryDeserializeValue(doc.ValueJson, path, "get");
        }

        public async IAsyncEnumerable<KeyValuePair<TKey, TValue>> GetAllAsync(
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            if (!Directory.Exists(_viewDir)) yield break;
            foreach (var file in Directory.GetFiles(_viewDir, "*.json"))
            {
                var doc = await ReadDocAsync(file, cancellationToken, "get all").ConfigureAwait(false);
                if (doc is null) continue;

                if (!TryDeserializeEntry(doc, file, "get all", out var entry))
                    continue;

                yield return entry;
            }
        }

        public Task<bool> ContainsAsync(TKey key, CancellationToken cancellationToken = default)
            => Task.FromResult(File.Exists(KeyPath(key)));

        public Task<long> CountAsync(CancellationToken cancellationToken = default)
        {
            if (!Directory.Exists(_viewDir)) return Task.FromResult(0L);
            return Task.FromResult((long)Directory.GetFiles(_viewDir, "*.json").Length);
        }

        public async Task PutAsync(TKey key, TValue value, CancellationToken cancellationToken = default)
        {
            var path = KeyPath(key);
            var keyJson = JsonSerializer.Serialize(key);
            var valueJson = JsonSerializer.Serialize(value);

            TValue? oldValue = default;
            bool hadOld = false;
            if (File.Exists(path))
            {
                var existing = await ReadDocAsync(path, cancellationToken, "put").ConfigureAwait(false);
                if (existing is not null)
                {
                    oldValue = TryDeserializeValue(existing.ValueJson, path, "put");
                    hadOld = oldValue is not null;
                }
            }

            await WriteDocAsync(path, new ViewDoc { KeyJson = keyJson, ValueJson = valueJson }, cancellationToken).ConfigureAwait(false);

            OnUpdated?.Invoke(this, new MaterializedViewUpdatedArgs<TKey, TValue>(
                key, hadOld ? oldValue : default, value, IsDelete: false, DateTimeOffset.UtcNow));
        }

        public async Task DeleteAsync(TKey key, CancellationToken cancellationToken = default)
        {
            var path = KeyPath(key);
            if (!File.Exists(path)) return;

            TValue? oldValue = default;
            var doc = await ReadDocAsync(path, cancellationToken, "delete").ConfigureAwait(false);
            if (doc is not null)
                oldValue = TryDeserializeValue(doc.ValueJson, path, "delete");

            File.Delete(path);

            OnUpdated?.Invoke(this, new MaterializedViewUpdatedArgs<TKey, TValue>(
                key, oldValue, default, IsDelete: true, DateTimeOffset.UtcNow));
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private string KeyPath(TKey key)
        {
            var keyJson = JsonSerializer.Serialize(key);
            var hash = CrossPlatformPath.SanitizeName(keyJson);
            return Path.Combine(_viewDir, $"{hash}.json");
        }

        private TValue? TryDeserializeValue(string valueJson, string path, string operation)
        {
            try
            {
                return JsonSerializer.Deserialize<TValue>(valueJson);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex,
                    "Materialized view {Operation} skipped corrupt view record at {ViewPath}",
                    operation,
                    path);
                return default;
            }
        }

        private bool TryDeserializeEntry(ViewDoc doc, string path, string operation, out KeyValuePair<TKey, TValue> entry)
        {
            try
            {
                entry = new KeyValuePair<TKey, TValue>(
                    JsonSerializer.Deserialize<TKey>(doc.KeyJson)!,
                    JsonSerializer.Deserialize<TValue>(doc.ValueJson)!);
                return true;
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex,
                    "Materialized view {Operation} skipped corrupt view record at {ViewPath}",
                    operation,
                    path);
                entry = default;
                return false;
            }
        }

        private async Task<ViewDoc?> ReadDocAsync(string path, CancellationToken ct, string operation)
        {
            try
            {
                return await FileJsonDocumentStore.ReadAsync<ViewDoc>(path, cancellationToken: ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex,
                    "Materialized view {Operation} skipped corrupt view document at {ViewPath}",
                    operation,
                    path);
                return null;
            }
        }

        private static async Task WriteDocAsync(string path, ViewDoc doc, CancellationToken ct)
            => await FileJsonDocumentStore.WriteAtomicAsync(path, doc, cancellationToken: ct).ConfigureAwait(false);
    }
}
