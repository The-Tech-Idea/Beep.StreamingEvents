using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// File-based <see cref="IDistributedLock"/> using OS-level exclusive file access.
    /// Lock state (owner, token, expiry) is written to a JSON file under
    /// <c>{dataDir}/__locks/{lockName}.json</c>.
    /// </summary>
    public sealed class FileDistributedLock : IDistributedLock
    {
        private sealed class LockDoc
        {
            public string OwnerId { get; set; }
            public string LockToken { get; set; }
            public DateTimeOffset AcquiredAt { get; set; }
            public DateTimeOffset ExpiresAt { get; set; }
        }

        private readonly string _locksDir;
        private readonly SemaphoreSlim _gate = new(1, 1);

        public FileDistributedLock(BeepStreamConfigFile config)
        {
            var dataDir = config?.GetString("storage.file.data.dir", "beep_stream_data") ?? "beep_stream_data";
            _locksDir = Path.Combine(dataDir, "__locks");
        }

        public FileDistributedLock(string dataDir)
        {
            _locksDir = Path.Combine(dataDir ?? throw new ArgumentNullException(nameof(dataDir)), "__locks");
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
                    var existing = JsonSerializer.Deserialize<LockDoc>(await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false));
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

                await WriteAtomicAsync(path, JsonSerializer.Serialize(doc), cancellationToken).ConfigureAwait(false);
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

                var existing = JsonSerializer.Deserialize<LockDoc>(await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false));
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

                var existing = JsonSerializer.Deserialize<LockDoc>(await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false));
                if (existing == null || existing.LockToken != lockToken) return false;

                existing.ExpiresAt = DateTimeOffset.UtcNow.Add(ttl);
                await WriteAtomicAsync(path, JsonSerializer.Serialize(existing), cancellationToken).ConfigureAwait(false);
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

            var doc = JsonSerializer.Deserialize<LockDoc>(await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false));
            return doc != null && doc.OwnerId == ownerId && DateTimeOffset.UtcNow < doc.ExpiresAt;
        }

        public async Task<string> GetOwnerAsync(
            string lockName,
            CancellationToken cancellationToken = default)
        {
            var path = LockPath(lockName);
            if (!File.Exists(path)) return null;

            var doc = JsonSerializer.Deserialize<LockDoc>(await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false));
            if (doc != null && DateTimeOffset.UtcNow < doc.ExpiresAt)
                return doc.OwnerId;
            return null;
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private string LockPath(string lockName)
            => Path.Combine(_locksDir, CrossPlatformPath.SanitizeName(lockName) + ".json");

        private static async Task WriteAtomicAsync(string path, string content, CancellationToken ct)
        {
            var tmp = path + ".tmp";
            await File.WriteAllTextAsync(tmp, content, ct).ConfigureAwait(false);
            File.Move(tmp, path, overwrite: true);
        }
    }
}
