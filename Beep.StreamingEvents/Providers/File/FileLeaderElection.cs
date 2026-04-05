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
    /// File-based <see cref="ILeaderElection"/> using a JSON lease file per resource.
    /// Layout: <c>{dataDir}/__leader/{resourceName}.json</c>.
    /// </summary>
    public sealed class FileLeaderElection : ILeaderElection
    {
        private sealed class LeaderDoc
        {
            public string InstanceId { get; set; }
            public string LockToken { get; set; }
            public DateTimeOffset AcquiredAt { get; set; }
            public DateTimeOffset ExpiresAt { get; set; }
        }

        private readonly string _leaderDir;
        private readonly SemaphoreSlim _gate = new(1, 1);

        public FileLeaderElection(BeepStreamConfigFile config)
        {
            var dataDir = config?.GetString("storage.file.data.dir", "beep_stream_data") ?? "beep_stream_data";
            _leaderDir = Path.Combine(dataDir, "__leader");
        }

        public FileLeaderElection(string dataDir)
        {
            _leaderDir = Path.Combine(dataDir ?? throw new ArgumentNullException(nameof(dataDir)), "__leader");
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
                var path = LeaderPath(resourceName);
                var now = DateTimeOffset.UtcNow;

                if (File.Exists(path))
                {
                    var existing = JsonSerializer.Deserialize<LeaderDoc>(
                        await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false));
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

                await WriteAtomicAsync(path, JsonSerializer.Serialize(doc), cancellationToken).ConfigureAwait(false);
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
                var path = LeaderPath(resourceName);
                if (!File.Exists(path)) return;

                var doc = JsonSerializer.Deserialize<LeaderDoc>(
                    await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false));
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

            var doc = JsonSerializer.Deserialize<LeaderDoc>(
                await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false));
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
                var path = LeaderPath(resourceName);
                if (!File.Exists(path)) return false;

                var doc = JsonSerializer.Deserialize<LeaderDoc>(
                    await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false));
                if (doc == null || doc.InstanceId != instanceId) return false;

                doc.ExpiresAt = DateTimeOffset.UtcNow.Add(ttl);
                await WriteAtomicAsync(path, JsonSerializer.Serialize(doc), cancellationToken).ConfigureAwait(false);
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

        private static async Task WriteAtomicAsync(string path, string content, CancellationToken ct)
        {
            var tmp = path + ".tmp";
            await File.WriteAllTextAsync(tmp, content, ct).ConfigureAwait(false);
            File.Move(tmp, path, overwrite: true);
        }
    }
}
