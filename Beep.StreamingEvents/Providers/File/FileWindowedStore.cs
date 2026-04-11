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
        private readonly ILogger<FileWindowedStore<TKey, TValue>>? _logger;

        public FileWindowedStore(BeepStreamConfigFile config, ILogger<FileWindowedStore<TKey, TValue>>? logger = null)
        {
            var dataDir = config?.GetString("storage.file.data.dir", "./data") ?? "./data";
            _storeDir = Path.Combine(dataDir, "windowed_store");
            _logger = logger;
            Directory.CreateDirectory(_storeDir);
        }

        public FileWindowedStore(string dataDir, ILogger<FileWindowedStore<TKey, TValue>>? logger = null)
        {
            _storeDir = Path.Combine(dataDir, "windowed_store");
            _logger = logger;
            Directory.CreateDirectory(_storeDir);
        }

        // ── IWindowedStore ────────────────────────────────────────────────────

        public async Task PutAsync(WindowedKey<TKey> key, TValue value, CancellationToken cancellationToken = default)
        {
            var path = EntryPath(key);
            WindowDoc doc;

            if (File.Exists(path))
            {
                doc = await ReadDocAsync(path, cancellationToken, "put").ConfigureAwait(false) ?? NewDoc(key);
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
            var doc = await ReadDocAsync(path, cancellationToken, "get").ConfigureAwait(false);
            if (doc is null) return default;
            return TryDeserializeValue(doc, path, "get");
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
                var doc = await ReadDocAsync(file, cancellationToken, "fetch range").ConfigureAwait(false);
                if (doc is null) continue;
                if (doc.KeyJson != targetKeyJson) continue;

                if (!TryParseWindowRecord(doc, file, "fetch range",
                    out var entryKey,
                    out var entryValue,
                    out var windowStart,
                    out var windowEnd,
                    out var lastUpdated))
                {
                    continue;
                }

                if (windowStart >= from && windowEnd <= to)
                {
                    var wk = new WindowedKey<TKey>(entryKey, windowStart, windowEnd);
                    yield return new WindowedEntry<TKey, TValue>(
                        wk, entryValue, doc.EventCount, lastUpdated);
                }
            }
        }

        public async Task<int> ExpireOldWindowsAsync(DateTimeOffset before, CancellationToken cancellationToken = default)
        {
            if (!Directory.Exists(_storeDir)) return 0;
            int count = 0;
            foreach (var file in Directory.GetFiles(_storeDir, "*.json"))
            {
                var doc = await ReadDocAsync(file, cancellationToken, "expire old windows").ConfigureAwait(false);
                if (doc is null) continue;

                if (!TryParseWindowStart(doc, file, "expire old windows", out var windowStart))
                    continue;

                if (windowStart < before)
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

        private TValue? TryDeserializeValue(WindowDoc doc, string path, string operation)
        {
            try
            {
                return JsonSerializer.Deserialize<TValue>(doc.ValueJson);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex,
                    "Windowed store {Operation} skipped corrupt window record at {WindowPath}",
                    operation,
                    path);
                return default;
            }
        }

        private bool TryParseWindowStart(WindowDoc doc, string path, string operation, out DateTimeOffset windowStart)
        {
            try
            {
                windowStart = DateTimeOffset.Parse(doc.WindowStart);
                return true;
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex,
                    "Windowed store {Operation} skipped corrupt window record at {WindowPath}",
                    operation,
                    path);
                windowStart = default;
                return false;
            }
        }

        private bool TryParseWindowRecord(
            WindowDoc doc,
            string path,
            string operation,
            out TKey key,
            out TValue value,
            out DateTimeOffset windowStart,
            out DateTimeOffset windowEnd,
            out DateTimeOffset lastUpdated)
        {
            try
            {
                key = JsonSerializer.Deserialize<TKey>(doc.KeyJson)!;
                value = JsonSerializer.Deserialize<TValue>(doc.ValueJson)!;
                windowStart = DateTimeOffset.Parse(doc.WindowStart);
                windowEnd = DateTimeOffset.Parse(doc.WindowEnd);
                lastUpdated = DateTimeOffset.Parse(doc.LastUpdated);
                return true;
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex,
                    "Windowed store {Operation} skipped corrupt window record at {WindowPath}",
                    operation,
                    path);
                key = default!;
                value = default!;
                windowStart = default;
                windowEnd = default;
                lastUpdated = default;
                return false;
            }
        }

        private async Task<WindowDoc?> ReadDocAsync(string path, CancellationToken ct, string operation)
        {
            try
            {
                return await FileJsonDocumentStore.ReadAsync<WindowDoc>(path, cancellationToken: ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex,
                    "Windowed store {Operation} skipped corrupt window document at {WindowPath}",
                    operation,
                    path);
                return null;
            }
        }

        private static async Task WriteDocAsync(string path, WindowDoc doc, CancellationToken ct)
            => await FileJsonDocumentStore.WriteAtomicAsync(path, doc, cancellationToken: ct).ConfigureAwait(false);
    }
}
