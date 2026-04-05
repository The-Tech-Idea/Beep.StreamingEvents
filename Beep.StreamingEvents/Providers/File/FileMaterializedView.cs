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

        public event EventHandler<MaterializedViewUpdatedArgs<TKey, TValue>>? OnUpdated;

        public FileMaterializedView(BeepStreamConfigFile config, string viewName = "default")
        {
            var dataDir = config?.GetString("storage.file.data.dir", "./data") ?? "./data";
            _viewDir = Path.Combine(dataDir, "materialized_view", CrossPlatformPath.SanitizeName(viewName ?? "default"));
            Directory.CreateDirectory(_viewDir);
        }

        public FileMaterializedView(string dataDir, string viewName = "default")
        {
            _viewDir = Path.Combine(dataDir, "materialized_view", CrossPlatformPath.SanitizeName(viewName ?? "default"));
            Directory.CreateDirectory(_viewDir);
        }

        // ── IMaterializedView ─────────────────────────────────────────────────

        public async Task<TValue?> GetAsync(TKey key, CancellationToken cancellationToken = default)
        {
            var path = KeyPath(key);
            if (!File.Exists(path)) return default;
            var doc = await ReadDocAsync(path, cancellationToken).ConfigureAwait(false);
            if (doc is null) return default;
            return JsonSerializer.Deserialize<TValue>(doc.ValueJson);
        }

        public async IAsyncEnumerable<KeyValuePair<TKey, TValue>> GetAllAsync(
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            if (!Directory.Exists(_viewDir)) yield break;
            foreach (var file in Directory.GetFiles(_viewDir, "*.json"))
            {
                var doc = await ReadDocAsync(file, cancellationToken).ConfigureAwait(false);
                if (doc is null) continue;
                var k = JsonSerializer.Deserialize<TKey>(doc.KeyJson)!;
                var v = JsonSerializer.Deserialize<TValue>(doc.ValueJson)!;
                yield return new KeyValuePair<TKey, TValue>(k, v);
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
                var existing = await ReadDocAsync(path, cancellationToken).ConfigureAwait(false);
                if (existing is not null)
                {
                    oldValue = JsonSerializer.Deserialize<TValue>(existing.ValueJson);
                    hadOld = true;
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
            var doc = await ReadDocAsync(path, cancellationToken).ConfigureAwait(false);
            if (doc is not null)
                oldValue = JsonSerializer.Deserialize<TValue>(doc.ValueJson);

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

        private static async Task<ViewDoc?> ReadDocAsync(string path, CancellationToken ct)
        {
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
                return await JsonSerializer.DeserializeAsync<ViewDoc>(stream, cancellationToken: ct).ConfigureAwait(false);
            }
            catch { return null; }
        }

        private static async Task WriteDocAsync(string path, ViewDoc doc, CancellationToken ct)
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
