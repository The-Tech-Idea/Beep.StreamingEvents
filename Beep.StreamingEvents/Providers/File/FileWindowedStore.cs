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
    /// File-backed <see cref="IWindowedStore{TKey,TValue}"/>.
    /// Layout: <c>{dataDir}/windowed_store/{compositeKey}.json</c>.
    /// </summary>
    public sealed class FileWindowedStore<TKey, TValue> : IWindowedStore<TKey, TValue>
    {
        private sealed class WindowDoc
        {
            public string KeyJson { get; set; } = "";
            public string WindowStart { get; set; } = "";
            public string WindowEnd { get; set; } = "";
            public string ValueJson { get; set; } = "";
            public long EventCount { get; set; }
            public string LastUpdated { get; set; } = "";
        }

        private readonly string _storeDir;

        public FileWindowedStore(BeepStreamConfigFile config)
        {
            var dataDir = config?.GetString("storage.file.data.dir", "./data") ?? "./data";
            _storeDir = Path.Combine(dataDir, "windowed_store");
            Directory.CreateDirectory(_storeDir);
        }

        public FileWindowedStore(string dataDir)
        {
            _storeDir = Path.Combine(dataDir, "windowed_store");
            Directory.CreateDirectory(_storeDir);
        }

        // ── IWindowedStore ────────────────────────────────────────────────────

        public async Task PutAsync(WindowedKey<TKey> key, TValue value, CancellationToken cancellationToken = default)
        {
            var path = EntryPath(key);
            WindowDoc doc;

            if (File.Exists(path))
            {
                doc = await ReadDocAsync(path, cancellationToken).ConfigureAwait(false) ?? NewDoc(key);
                doc.ValueJson = JsonSerializer.Serialize(value);
                doc.EventCount++;
                doc.LastUpdated = DateTimeOffset.UtcNow.ToString("O");
            }
            else
            {
                doc = NewDoc(key);
                doc.ValueJson = JsonSerializer.Serialize(value);
            }

            await WriteDocAsync(path, doc, cancellationToken).ConfigureAwait(false);
        }

        public async Task<TValue?> GetAsync(WindowedKey<TKey> key, CancellationToken cancellationToken = default)
        {
            var path = EntryPath(key);
            if (!File.Exists(path)) return default;
            var doc = await ReadDocAsync(path, cancellationToken).ConfigureAwait(false);
            if (doc is null) return default;
            return JsonSerializer.Deserialize<TValue>(doc.ValueJson);
        }

        public async IAsyncEnumerable<WindowedEntry<TKey, TValue>> FetchRangeAsync(
            TKey key,
            DateTimeOffset from,
            DateTimeOffset to,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            if (!Directory.Exists(_storeDir)) yield break;
            var targetKeyJson = JsonSerializer.Serialize(key);

            foreach (var file in Directory.GetFiles(_storeDir, "*.json"))
            {
                var doc = await ReadDocAsync(file, cancellationToken).ConfigureAwait(false);
                if (doc is null) continue;
                if (doc.KeyJson != targetKeyJson) continue;

                var windowStart = DateTimeOffset.Parse(doc.WindowStart);
                var windowEnd   = DateTimeOffset.Parse(doc.WindowEnd);
                if (windowStart >= from && windowEnd <= to)
                {
                    var wk = new WindowedKey<TKey>(
                        JsonSerializer.Deserialize<TKey>(doc.KeyJson)!, windowStart, windowEnd);
                    var val = JsonSerializer.Deserialize<TValue>(doc.ValueJson)!;
                    yield return new WindowedEntry<TKey, TValue>(
                        wk, val, doc.EventCount, DateTimeOffset.Parse(doc.LastUpdated));
                }
            }
        }

        public async Task<int> ExpireOldWindowsAsync(DateTimeOffset before, CancellationToken cancellationToken = default)
        {
            if (!Directory.Exists(_storeDir)) return 0;
            int count = 0;
            foreach (var file in Directory.GetFiles(_storeDir, "*.json"))
            {
                var doc = await ReadDocAsync(file, cancellationToken).ConfigureAwait(false);
                if (doc is null) continue;
                if (DateTimeOffset.Parse(doc.WindowStart) < before)
                {
                    File.Delete(file);
                    count++;
                }
            }
            return count;
        }

        public Task<long> CountAsync(CancellationToken cancellationToken = default)
        {
            if (!Directory.Exists(_storeDir)) return Task.FromResult(0L);
            return Task.FromResult((long)Directory.GetFiles(_storeDir, "*.json").Length);
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private string EntryPath(WindowedKey<TKey> key)
        {
            var keyJson = JsonSerializer.Serialize(key.Key);
            var composite = $"{keyJson}_{key.WindowStart.Ticks}_{key.WindowEnd.Ticks}";
            return Path.Combine(_storeDir, $"{CrossPlatformPath.SanitizeName(composite)}.json");
        }

        private static WindowDoc NewDoc(WindowedKey<TKey> key) => new()
        {
            KeyJson     = JsonSerializer.Serialize(key.Key),
            WindowStart = key.WindowStart.ToString("O"),
            WindowEnd   = key.WindowEnd.ToString("O"),
            ValueJson   = "",
            EventCount  = 1,
            LastUpdated = DateTimeOffset.UtcNow.ToString("O")
        };

        private static async Task<WindowDoc?> ReadDocAsync(string path, CancellationToken ct)
        {
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
                return await JsonSerializer.DeserializeAsync<WindowDoc>(stream, cancellationToken: ct).ConfigureAwait(false);
            }
            catch { return null; }
        }

        private static async Task WriteDocAsync(string path, WindowDoc doc, CancellationToken ct)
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
