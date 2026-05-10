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
    /// File-based <see cref="ILeaderElection"/> using a JSON lease file per resource.
    /// Layout: <c>{dataDir}/__leader/{resourceName}.json</c>.
    /// </summary>
    public sealed class FileLeaderElection : ILeaderElection
    {
        private static readonly TimeSpan s_lockRetryDelay = TimeSpan.FromMilliseconds(25);
        private static readonly JsonSerializerOptions s_json = new() { WriteIndented = false };

        private sealed class LeaderDoc
        {
            public string InstanceId { get; set; }
            public string LockToken { get; set; }
            public DateTimeOffset AcquiredAt { get; set; }
            public DateTimeOffset ExpiresAt { get; set; }
        }

        private readonly string _leaderDir;
        private readonly SemaphoreSlim _gate = new(1, 1);
        private readonly ILogger<FileLeaderElection>? _logger;

        public FileLeaderElection(BeepStreamConfigFile config, ILogger<FileLeaderElection>? logger = null)
        {
            var dataDir = config?.GetString("storage.file.data.dir", "beep_stream_data") ?? "beep_stream_data";
            _leaderDir = Path.Combine(dataDir, "__leader");
            _logger = logger;
        }

        public FileLeaderElection(string dataDir, ILogger<FileLeaderElection>? logger = null)
        {
            _leaderDir = Path.Combine(dataDir ?? throw new ArgumentNullException(nameof(dataDir)), "__leader");
            _logger = logger;
        }

        // ── ILeaderElection ───────────────────────────────────────────────────

        public async Task<bool> TryBecomeLeaderAsync(
            string resourceName, string instanceId, TimeSpan ttl,
            CancellationToken cancellationToken = default)
        {
            Directory.CreateDirectory(_leaderDir);
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await using var resourceLock = await AcquireResourceLockAsync(resourceName, cancellationToken).ConfigureAwait(false);
                var path = LeaderPath(resourceName);
                var now = DateTimeOffset.UtcNow;

                if (File.Exists(path))
                {
                    var existing = await TryReadLeaderAsync(path, cancellationToken, "try become leader").ConfigureAwait(false);
                    if (existing != null && now < existing.ExpiresAt)
                        return false; // Another instance is leading
                }

                var doc = new LeaderDoc
                {
                    InstanceId = instanceId,
                    LockToken = Guid.NewGuid().ToString("N"),
                    AcquiredAt = now,
                    ExpiresAt = now.Add(ttl)
                };

                await WriteAtomicAsync(path, doc, cancellationToken).ConfigureAwait(false);
                return true;
            }
            finally
            {
                _gate.Release();
            }
        }

        public async Task ResignAsync(
            string resourceName, string instanceId,
            CancellationToken cancellationToken = default)
        {
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await using var resourceLock = await AcquireResourceLockAsync(resourceName, cancellationToken).ConfigureAwait(false);
                var path = LeaderPath(resourceName);
                if (!File.Exists(path)) return;

                var doc = await TryReadLeaderAsync(path, cancellationToken, "resign").ConfigureAwait(false);
                if (doc != null && doc.InstanceId == instanceId)
                    File.Delete(path);
            }
            finally
            {
                _gate.Release();
            }
        }

        public async Task<string> GetCurrentLeaderAsync(
            string resourceName,
            CancellationToken cancellationToken = default)
        {
            var path = LeaderPath(resourceName);
            if (!File.Exists(path)) return null;

            var doc = await TryReadLeaderAsync(path, cancellationToken, "get current leader").ConfigureAwait(false);
            if (doc != null && DateTimeOffset.UtcNow < doc.ExpiresAt)
                return doc.InstanceId;
            return null;
        }

        public async Task<bool> IsLeaderAsync(
            string resourceName, string instanceId,
            CancellationToken cancellationToken = default)
        {
            var leader = await GetCurrentLeaderAsync(resourceName, cancellationToken).ConfigureAwait(false);
            return leader == instanceId;
        }

        public async IAsyncEnumerable<LeadershipChangedEventArgs> WatchLeadershipAsync(
            string resourceName,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            string lastLeader = null;
            while (!cancellationToken.IsCancellationRequested)
            {
                var leader = await GetCurrentLeaderAsync(resourceName, cancellationToken).ConfigureAwait(false);
                if (leader != lastLeader)
                {
                    var prev = lastLeader == null ? LeadershipState.Unknown
                             : string.IsNullOrEmpty(lastLeader) ? LeadershipState.Following
                             : LeadershipState.Leading;
                    var next = string.IsNullOrEmpty(leader) ? LeadershipState.Following : LeadershipState.Leading;

                    yield return new LeadershipChangedEventArgs
                    {
                        PreviousState = prev,
                        NewState = next,
                        LeaderId = leader,
                        ResourceName = resourceName
                    };
                    lastLeader = leader;
                }
                await Task.Delay(500, cancellationToken).ConfigureAwait(false);
            }
        }

        public async Task<bool> RenewLeadershipAsync(
            string resourceName, string instanceId, TimeSpan ttl,
            CancellationToken cancellationToken = default)
        {
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await using var resourceLock = await AcquireResourceLockAsync(resourceName, cancellationToken).ConfigureAwait(false);
                var path = LeaderPath(resourceName);
                if (!File.Exists(path)) return false;

                var doc = await TryReadLeaderAsync(path, cancellationToken, "renew leadership").ConfigureAwait(false);
                if (doc == null || doc.InstanceId != instanceId) return false;

                doc.ExpiresAt = DateTimeOffset.UtcNow.Add(ttl);
                await WriteAtomicAsync(path, doc, cancellationToken).ConfigureAwait(false);
                return true;
            }
            finally
            {
                _gate.Release();
            }
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private string LeaderPath(string resourceName)
            => Path.Combine(_leaderDir, CrossPlatformPath.SanitizeName(resourceName) + ".json");

        private string LeaderLockPath(string resourceName)
            => Path.Combine(_leaderDir, CrossPlatformPath.SanitizeName(resourceName) + ".lck");

        private async Task<FileStream> AcquireResourceLockAsync(string resourceName, CancellationToken cancellationToken)
        {
            var path = LeaderLockPath(resourceName);
            Directory.CreateDirectory(_leaderDir);

            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                }
                catch (IOException) when (!cancellationToken.IsCancellationRequested)
                {
                    await Task.Delay(s_lockRetryDelay, cancellationToken).ConfigureAwait(false);
                }
                catch (UnauthorizedAccessException) when (!cancellationToken.IsCancellationRequested)
                {
                    await Task.Delay(s_lockRetryDelay, cancellationToken).ConfigureAwait(false);
                }
            }
        }

        private async Task<LeaderDoc?> TryReadLeaderAsync(string path, CancellationToken cancellationToken, string operation)
        {
            try
            {
                return await FileJsonDocumentStore.ReadAsync<LeaderDoc>(path, s_json, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex,
                    "Leader election {Operation} skipped corrupt lease file at {LeasePath}",
                    operation,
                    path);
                return null;
            }
        }

        private static async Task WriteAtomicAsync<T>(string path, T value, CancellationToken ct)
            => await FileJsonDocumentStore.WriteAtomicAsync(path, value, s_json, ct).ConfigureAwait(false);
    }
}
