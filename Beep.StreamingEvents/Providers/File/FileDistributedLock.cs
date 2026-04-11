using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// File-based <see cref="IDistributedLock"/> using OS-level exclusive file access.
    /// Lock state (owner, token, expiry) is written to a JSON file under
    /// <c>{dataDir}/__locks/{lockName}.json</c>.
    /// </summary>
    public sealed class FileDistributedLock : IDistributedLock
    {
        private static readonly JsonSerializerOptions s_json = new() { WriteIndented = false };

        private sealed class LockDoc
        {
            public string OwnerId { get; set; }
            public string LockToken { get; set; }
            public DateTimeOffset AcquiredAt { get; set; }
            public DateTimeOffset ExpiresAt { get; set; }
        }

        private readonly string _locksDir;
        private readonly SemaphoreSlim _gate = new(1, 1);
        private readonly ILogger<FileDistributedLock>? _logger;

        public FileDistributedLock(BeepStreamConfigFile config, ILogger<FileDistributedLock>? logger = null)
        {
            var dataDir = config?.GetString("storage.file.data.dir", "beep_stream_data") ?? "beep_stream_data";
            _locksDir = Path.Combine(dataDir, "__locks");
            _logger = logger;
        }

        public FileDistributedLock(string dataDir, ILogger<FileDistributedLock>? logger = null)
        {
            _locksDir = Path.Combine(dataDir ?? throw new ArgumentNullException(nameof(dataDir)), "__locks");
            _logger = logger;
        }

        // ── IDistributedLock ──────────────────────────────────────────────────

        public async Task<LockAcquireResult> TryAcquireAsync(
            string lockName, TimeSpan ttl, string ownerId,
            CancellationToken cancellationToken = default)
        {
            Directory.CreateDirectory(_locksDir);
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var path = LockPath(lockName);
                var now = DateTimeOffset.UtcNow;

                if (File.Exists(path))
                {
                    var existing = await TryReadLockAsync(path, cancellationToken, "try acquire").ConfigureAwait(false);
                    if (existing != null && now < existing.ExpiresAt)
                        return LockAcquireResult.NotAcquired(existing.OwnerId);
                    // Expired — overwrite
                }

                var token = Guid.NewGuid().ToString("N");
                var expiresAt = now.Add(ttl);

                var doc = new LockDoc
                {
                    OwnerId = ownerId,
                    LockToken = token,
                    AcquiredAt = now,
                    ExpiresAt = expiresAt
                };

                await WriteAtomicAsync(path, doc, cancellationToken).ConfigureAwait(false);
                return LockAcquireResult.Success(token, ownerId, expiresAt);
            }
            finally
            {
                _gate.Release();
            }
        }

        public async Task ReleaseAsync(
            string lockName, string lockToken,
            CancellationToken cancellationToken = default)
        {
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var path = LockPath(lockName);
                if (!File.Exists(path)) return;

                var existing = await TryReadLockAsync(path, cancellationToken, "release").ConfigureAwait(false);
                if (existing != null && existing.LockToken == lockToken)
                    File.Delete(path);
            }
            finally
            {
                _gate.Release();
            }
        }

        public async Task<bool> RenewAsync(
            string lockName, string lockToken, TimeSpan ttl,
            CancellationToken cancellationToken = default)
        {
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var path = LockPath(lockName);
                if (!File.Exists(path)) return false;

                var existing = await TryReadLockAsync(path, cancellationToken, "renew").ConfigureAwait(false);
                if (existing == null || existing.LockToken != lockToken) return false;

                existing.ExpiresAt = DateTimeOffset.UtcNow.Add(ttl);
                await WriteAtomicAsync(path, existing, cancellationToken).ConfigureAwait(false);
                return true;
            }
            finally
            {
                _gate.Release();
            }
        }

        public async Task<bool> IsHeldByAsync(
            string lockName, string ownerId,
            CancellationToken cancellationToken = default)
        {
            var path = LockPath(lockName);
            if (!File.Exists(path)) return false;

            var doc = await TryReadLockAsync(path, cancellationToken, "check owner").ConfigureAwait(false);
            return doc != null && doc.OwnerId == ownerId && DateTimeOffset.UtcNow < doc.ExpiresAt;
        }

        public async Task<string> GetOwnerAsync(
            string lockName,
            CancellationToken cancellationToken = default)
        {
            var path = LockPath(lockName);
            if (!File.Exists(path)) return null;

            var doc = await TryReadLockAsync(path, cancellationToken, "get owner").ConfigureAwait(false);
            if (doc != null && DateTimeOffset.UtcNow < doc.ExpiresAt)
                return doc.OwnerId;
            return null;
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private string LockPath(string lockName)
            => Path.Combine(_locksDir, CrossPlatformPath.SanitizeName(lockName) + ".json");

        private async Task<LockDoc?> TryReadLockAsync(string path, CancellationToken cancellationToken, string operation)
        {
            try
            {
                return await FileJsonDocumentStore.ReadAsync<LockDoc>(path, s_json, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex,
                    "Distributed lock {Operation} skipped corrupt lock file at {LockPath}",
                    operation,
                    path);
                return null;
            }
        }

        private static async Task WriteAtomicAsync<T>(string path, T value, CancellationToken ct)
            => await FileJsonDocumentStore.WriteAtomicAsync(path, value, s_json, ct).ConfigureAwait(false);
    }
}
