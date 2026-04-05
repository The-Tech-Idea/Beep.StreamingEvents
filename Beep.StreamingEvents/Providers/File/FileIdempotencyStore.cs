using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// File-based <see cref="IIdempotencyStore"/> that persists claims as individual JSON files.
    /// Layout: <c>{dataDir}/idempotency/{sanitized_key}.json</c>
    /// Expired claims are lazily evicted during <see cref="TryClaimAsync"/>.
    /// </summary>
    public sealed class FileIdempotencyStore : IIdempotencyStore
    {
        private readonly string _dir;
        private static readonly JsonSerializerOptions s_json = new() { WriteIndented = false };

        public FileIdempotencyStore(BeepStreamConfigFile config)
        {
            var root = config?.GetString("storage.file.data.dir", "./data") ?? "./data";
            _dir = Path.Combine(root, "idempotency");
            Directory.CreateDirectory(_dir);
        }

        public FileIdempotencyStore(string dataDir)
        {
            _dir = Path.Combine(dataDir ?? throw new ArgumentNullException(nameof(dataDir)), "idempotency");
            Directory.CreateDirectory(_dir);
        }

        public async Task<bool> TryClaimAsync(string key, TimeSpan window, CancellationToken cancellationToken = default)
        {
            var path = FilePath(key);
            var now = DateTime.UtcNow;

            if (File.Exists(path))
            {
                try
                {
                    var existing = JsonSerializer.Deserialize<ClaimDoc>(await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false), s_json);
                    if (existing is not null && existing.ExpiresAt > now)
                        return false; // Valid claim exists
                }
                catch { /* corrupt — overwrite */ }
            }

            var doc = new ClaimDoc
            {
                IdempotencyKey = key,
                ClaimedAt = now,
                ExpiresAt = now + window,
                Status = "Claimed"
            };
            await AtomicWriteAsync(path, doc, cancellationToken).ConfigureAwait(false);
            return true;
        }

        public Task ReleaseAsync(string key, CancellationToken cancellationToken = default)
        {
            var path = FilePath(key);
            if (File.Exists(path)) File.Delete(path);
            return Task.CompletedTask;
        }

        public async Task<bool> IsSeenAsync(string key, CancellationToken cancellationToken = default)
        {
            var path = FilePath(key);
            if (!File.Exists(path)) return false;

            try
            {
                var doc = JsonSerializer.Deserialize<ClaimDoc>(await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false), s_json);
                return doc is not null && doc.ExpiresAt > DateTime.UtcNow;
            }
            catch { return false; }
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private string FilePath(string key) =>
            Path.Combine(_dir, $"{CrossPlatformPath.SanitizeName(key)}.json");

        private static async Task AtomicWriteAsync<T>(string path, T value, CancellationToken ct)
        {
            var tmp = path + ".tmp";
            var bytes = JsonSerializer.SerializeToUtf8Bytes(value, s_json);
            await File.WriteAllBytesAsync(tmp, bytes, ct).ConfigureAwait(false);
            File.Move(tmp, path, overwrite: true);
        }

        private sealed class ClaimDoc
        {
            public string IdempotencyKey { get; set; }
            public DateTime ClaimedAt { get; set; }
            public DateTime ExpiresAt { get; set; }
            public string Status { get; set; }
        }
    }
}
