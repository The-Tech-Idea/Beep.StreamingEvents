using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// File-based <see cref="ITenantStreamRegistry"/> with lifecycle event audit trail.
    /// Layout:
    /// <c>{dataDir}/__tenants/{tenantId}.json</c> — tenant context
    /// <c>{dataDir}/__tenants/__events/{id}_{eventType}_{tenantId}.json</c> — lifecycle events
    /// </summary>
    public sealed class FileTenantStreamRegistry : ITenantStreamRegistry
    {
        private sealed class TenantDoc
        {
            public string TenantId { get; set; }
            public string TenantName { get; set; }
            public bool IsActive { get; set; }
            public DateTimeOffset CreatedAt { get; set; }
            public DateTimeOffset? SuspendedAt { get; set; }
            public string SuspensionReason { get; set; }
            public TenantQuotaPolicy Quota { get; set; }
        }

        private sealed class EventDoc
        {
            public int Id { get; set; }
            public string TenantId { get; set; }
            public string EventType { get; set; }
            public DateTimeOffset OccurredAt { get; set; }
            public string Detail { get; set; }
        }

        private readonly string _tenantsDir;
        private readonly string _eventsDir;
        private readonly SemaphoreSlim _gate = new(1, 1);
        private int _eventCounter;

        public FileTenantStreamRegistry(BeepStreamConfigFile config)
        {
            var dataDir = config?.GetString("storage.file.data.dir", "beep_stream_data") ?? "beep_stream_data";
            _tenantsDir = Path.Combine(dataDir, "__tenants");
            _eventsDir = Path.Combine(_tenantsDir, "__events");
            InitEventCounter();
        }

        public FileTenantStreamRegistry(string dataDir)
        {
            _tenantsDir = Path.Combine(dataDir ?? throw new ArgumentNullException(nameof(dataDir)), "__tenants");
            _eventsDir = Path.Combine(_tenantsDir, "__events");
            InitEventCounter();
        }

        // ── ITenantStreamRegistry ─────────────────────────────────────────────

        public async Task RegisterAsync(TenantStreamContext context, CancellationToken ct = default)
        {
            if (context is null) throw new ArgumentNullException(nameof(context));
            Directory.CreateDirectory(_tenantsDir);

            var path = TenantPath(context.TenantId);
            if (File.Exists(path)) return; // Idempotent

            var doc = new TenantDoc
            {
                TenantId = context.TenantId,
                TenantName = context.TenantName,
                IsActive = context.IsActive,
                CreatedAt = context.CreatedAt,
                SuspendedAt = context.SuspendedAt,
                SuspensionReason = context.SuspensionReason,
                Quota = context.Quota
            };

            await WriteAtomicAsync(path, JsonSerializer.Serialize(doc), ct).ConfigureAwait(false);
            await WriteEventAsync(context.TenantId, TenantStreamEvent.Types.Registered, context.TenantName, ct).ConfigureAwait(false);
        }

        public async Task<TenantStreamContext?> GetAsync(string tenantId, CancellationToken ct = default)
        {
            var path = TenantPath(tenantId);
            if (!File.Exists(path)) return null;
            var doc = JsonSerializer.Deserialize<TenantDoc>(await File.ReadAllTextAsync(path, ct).ConfigureAwait(false));
            return doc != null ? ToContext(doc) : null;
        }

        public async Task<IReadOnlyList<TenantStreamContext>> ListActiveAsync(CancellationToken ct = default)
        {
            if (!Directory.Exists(_tenantsDir))
                return Array.Empty<TenantStreamContext>();

            var list = new List<TenantStreamContext>();
            foreach (var file in Directory.EnumerateFiles(_tenantsDir, "*.json"))
            {
                var doc = JsonSerializer.Deserialize<TenantDoc>(await File.ReadAllTextAsync(file, ct).ConfigureAwait(false));
                if (doc != null && doc.IsActive)
                    list.Add(ToContext(doc));
            }
            return list;
        }

        public async Task SuspendAsync(string tenantId, string reason, CancellationToken ct = default)
        {
            var path = TenantPath(tenantId);
            if (!File.Exists(path)) return;

            var doc = JsonSerializer.Deserialize<TenantDoc>(await File.ReadAllTextAsync(path, ct).ConfigureAwait(false));
            if (doc == null) return;

            doc.IsActive = false;
            doc.SuspendedAt = DateTimeOffset.UtcNow;
            doc.SuspensionReason = reason;
            await WriteAtomicAsync(path, JsonSerializer.Serialize(doc), ct).ConfigureAwait(false);
            await WriteEventAsync(tenantId, TenantStreamEvent.Types.Suspended, reason, ct).ConfigureAwait(false);
        }

        public async Task ActivateAsync(string tenantId, CancellationToken ct = default)
        {
            var path = TenantPath(tenantId);
            if (!File.Exists(path)) return;

            var doc = JsonSerializer.Deserialize<TenantDoc>(await File.ReadAllTextAsync(path, ct).ConfigureAwait(false));
            if (doc == null) return;

            doc.IsActive = true;
            doc.SuspendedAt = null;
            doc.SuspensionReason = null;
            await WriteAtomicAsync(path, JsonSerializer.Serialize(doc), ct).ConfigureAwait(false);
            await WriteEventAsync(tenantId, TenantStreamEvent.Types.Activated, null, ct).ConfigureAwait(false);
        }

        public async Task RetireAsync(string tenantId, CancellationToken ct = default)
        {
            var path = TenantPath(tenantId);
            if (!File.Exists(path)) return;

            File.Delete(path);
            await WriteEventAsync(tenantId, TenantStreamEvent.Types.Retired, null, ct).ConfigureAwait(false);
        }

        public async IAsyncEnumerable<TenantStreamEvent> StreamLifecycleEventsAsync(
            [EnumeratorCancellation] CancellationToken ct = default)
        {
            int lastId = 0;
            while (!ct.IsCancellationRequested)
            {
                if (Directory.Exists(_eventsDir))
                {
                    var files = Directory.EnumerateFiles(_eventsDir, "*.json")
                                         .OrderBy(f => f)
                                         .ToList();
                    foreach (var file in files)
                    {
                        var eventDoc = JsonSerializer.Deserialize<EventDoc>(
                            await File.ReadAllTextAsync(file, ct).ConfigureAwait(false));
                        if (eventDoc != null && eventDoc.Id > lastId)
                        {
                            lastId = eventDoc.Id;
                            yield return new TenantStreamEvent
                            {
                                TenantId = eventDoc.TenantId,
                                EventType = eventDoc.EventType,
                                OccurredAt = eventDoc.OccurredAt,
                                Detail = eventDoc.Detail
                            };
                        }
                    }
                }
                await Task.Delay(500, ct).ConfigureAwait(false);
            }
        }

        public async Task<bool> IsTenantActiveAsync(string tenantId, CancellationToken ct = default)
        {
            var ctx = await GetAsync(tenantId, ct).ConfigureAwait(false);
            return ctx?.IsActive == true;
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private string TenantPath(string tenantId)
            => Path.Combine(_tenantsDir, CrossPlatformPath.SanitizeName(tenantId) + ".json");

        private async Task WriteEventAsync(string tenantId, string eventType, string? detail, CancellationToken ct)
        {
            Directory.CreateDirectory(_eventsDir);
            var id = Interlocked.Increment(ref _eventCounter);
            var doc = new EventDoc
            {
                Id = id,
                TenantId = tenantId,
                EventType = eventType,
                OccurredAt = DateTimeOffset.UtcNow,
                Detail = detail
            };
            var fileName = $"{id:D8}_{CrossPlatformPath.SanitizeName(eventType)}_{CrossPlatformPath.SanitizeName(tenantId)}.json";
            var path = Path.Combine(_eventsDir, fileName);
            await WriteAtomicAsync(path, JsonSerializer.Serialize(doc), ct).ConfigureAwait(false);
        }

        private void InitEventCounter()
        {
            if (!Directory.Exists(_eventsDir)) return;
            foreach (var file in Directory.EnumerateFiles(_eventsDir, "*.json"))
            {
                var name = Path.GetFileNameWithoutExtension(file);
                var parts = name.Split('_');
                if (parts.Length >= 1 && int.TryParse(parts[0], out var id) && id > _eventCounter)
                    _eventCounter = id;
            }
        }

        private static TenantStreamContext ToContext(TenantDoc doc)
        {
            return new TenantStreamContext
            {
                TenantId = doc.TenantId,
                TenantName = doc.TenantName,
                IsActive = doc.IsActive,
                CreatedAt = doc.CreatedAt,
                SuspendedAt = doc.SuspendedAt,
                SuspensionReason = doc.SuspensionReason,
                Quota = doc.Quota ?? TenantQuotaPolicy.Default
            };
        }

        private static async Task WriteAtomicAsync(string path, string content, CancellationToken ct)
        {
            var tmp = path + ".tmp";
            await File.WriteAllTextAsync(tmp, content, ct).ConfigureAwait(false);
            File.Move(tmp, path, overwrite: true);
        }
    }
}
