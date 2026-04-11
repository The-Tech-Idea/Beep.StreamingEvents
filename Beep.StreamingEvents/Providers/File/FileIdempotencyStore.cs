using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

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
        private readonly ILogger<FileIdempotencyStore>? _logger;

        public FileIdempotencyStore(BeepStreamConfigFile config, ILogger<FileIdempotencyStore>? logger = null)
        {
            var root = config?.GetString("storage.file.data.dir", "./data") ?? "./data";
            _dir = Path.Combine(root, "idempotency");
            _logger = logger;
            Directory.CreateDirectory(_dir);
        }

        public FileIdempotencyStore(string dataDir, ILogger<FileIdempotencyStore>? logger = null)
        {
            _dir = Path.Combine(dataDir ?? throw new ArgumentNullException(nameof(dataDir)), "idempotency");
            _logger = logger;
            Directory.CreateDirectory(_dir);
        }

        public async Task<bool> TryClaimAsync(string key, TimeSpan window, CancellationToken cancellationToken = default)
        {
            var path = FilePath(key);
            var now = DateTime.UtcNow;

            if (File.Exists(path))
            {
                var existing = await TryReadClaimAsync(path, cancellationToken, "try claim").ConfigureAwait(false);
                if (existing is not null && existing.ExpiresAt > now)
                    return false; // Valid claim exists
            }

            var doc = new ClaimDoc
            {
                IdempotencyKey = key,
                ClaimedAt = now,
                ExpiresAt = now + window,
                Status = "Claimed"
            };
            await FileJsonDocumentStore.WriteAtomicAsync(path, doc, s_json, cancellationToken).ConfigureAwait(false);
            return true;
        }

        public Task ReleaseAsync(string key, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var path = FilePath(key);
            if (File.Exists(path)) File.Delete(path);
            return Task.CompletedTask;
        }

        public async Task<bool> IsSeenAsync(string key, CancellationToken cancellationToken = default)
        {
            var path = FilePath(key);
            if (!File.Exists(path)) return false;

            var doc = await TryReadClaimAsync(path, cancellationToken, "is seen").ConfigureAwait(false);
            return doc is not null && doc.ExpiresAt > DateTime.UtcNow;
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private string FilePath(string key) =>
            Path.Combine(_dir, $"{CrossPlatformPath.SanitizeName(key)}.json");

        private async Task<ClaimDoc?> TryReadClaimAsync(string path, CancellationToken cancellationToken, string operation)
        {
            try
            {
                return await FileJsonDocumentStore.ReadAsync<ClaimDoc>(path, s_json, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex,
                    "Idempotency store {Operation} skipped corrupt claim at {ClaimPath}",
                    operation,
                    path);
                return null;
            }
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
