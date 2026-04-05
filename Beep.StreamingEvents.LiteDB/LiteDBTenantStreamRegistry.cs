using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using LiteDB;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// LiteDB-backed <see cref="ITenantStreamRegistry"/> with lifecycle event audit trail.
    /// </summary>
    public sealed class LiteDBTenantStreamRegistry : ITenantStreamRegistry
    {
        private sealed class TenantDoc
        {
            [BsonId]
            public string TenantId { get; set; }
            public string TenantName { get; set; }
            public bool IsActive { get; set; }
            public DateTime CreatedAt { get; set; }
            public DateTime? SuspendedAt { get; set; }
            public string SuspensionReason { get; set; }
            public string QuotaJson { get; set; }
        }

        private sealed class EventDoc
        {
            [BsonId(true)]
            public int Id { get; set; }
            public string TenantId { get; set; }
            public string EventType { get; set; }
            public DateTime OccurredAt { get; set; }
            public string Detail { get; set; }
        }

        private readonly string _connectionString;
        private const string TenantsCollection = "_tenant_registry";
        private const string EventsCollection = "_tenant_events";

        public LiteDBTenantStreamRegistry(BeepStreamConfigFile config)
        {
            _connectionString = config?.GetString("storage.litedb.connection.string", "Filename=beep_stream.litedb")
                                ?? "Filename=beep_stream.litedb";
        }

        public LiteDBTenantStreamRegistry(string connectionString)
        {
            _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
        }

        // ── ITenantStreamRegistry ─────────────────────────────────────────────

        public Task RegisterAsync(TenantStreamContext context, CancellationToken ct = default)
        {
            if (context is null) throw new ArgumentNullException(nameof(context));

            using var db = new LiteDatabase(_connectionString);
            var col = db.GetCollection<TenantDoc>(TenantsCollection);

            if (col.FindById(context.TenantId) != null)
                return Task.CompletedTask; // Idempotent

            col.Insert(new TenantDoc
            {
                TenantId = context.TenantId,
                TenantName = context.TenantName,
                IsActive = context.IsActive,
                CreatedAt = context.CreatedAt.UtcDateTime,
                SuspendedAt = context.SuspendedAt?.UtcDateTime,
                SuspensionReason = context.SuspensionReason,
                QuotaJson = System.Text.Json.JsonSerializer.Serialize(context.Quota)
            });

            InsertEvent(db, context.TenantId, TenantStreamEvent.Types.Registered, context.TenantName);
            return Task.CompletedTask;
        }

        public Task<TenantStreamContext?> GetAsync(string tenantId, CancellationToken ct = default)
        {
            using var db = new LiteDatabase(_connectionString);
            var col = db.GetCollection<TenantDoc>(TenantsCollection);
            var doc = col.FindById(tenantId);
            return Task.FromResult(doc != null ? ToContext(doc) : null);
        }

        public Task<IReadOnlyList<TenantStreamContext>> ListActiveAsync(CancellationToken ct = default)
        {
            using var db = new LiteDatabase(_connectionString);
            var col = db.GetCollection<TenantDoc>(TenantsCollection);
            var list = col.Find(d => d.IsActive).Select(ToContext).ToList();
            return Task.FromResult<IReadOnlyList<TenantStreamContext>>(list);
        }

        public Task SuspendAsync(string tenantId, string reason, CancellationToken ct = default)
        {
            using var db = new LiteDatabase(_connectionString);
            var col = db.GetCollection<TenantDoc>(TenantsCollection);
            var doc = col.FindById(tenantId);
            if (doc == null) return Task.CompletedTask;

            doc.IsActive = false;
            doc.SuspendedAt = DateTime.UtcNow;
            doc.SuspensionReason = reason;
            col.Update(doc);
            InsertEvent(db, tenantId, TenantStreamEvent.Types.Suspended, reason);
            return Task.CompletedTask;
        }

        public Task ActivateAsync(string tenantId, CancellationToken ct = default)
        {
            using var db = new LiteDatabase(_connectionString);
            var col = db.GetCollection<TenantDoc>(TenantsCollection);
            var doc = col.FindById(tenantId);
            if (doc == null) return Task.CompletedTask;

            doc.IsActive = true;
            doc.SuspendedAt = null;
            doc.SuspensionReason = null;
            col.Update(doc);
            InsertEvent(db, tenantId, TenantStreamEvent.Types.Activated, null);
            return Task.CompletedTask;
        }

        public Task RetireAsync(string tenantId, CancellationToken ct = default)
        {
            using var db = new LiteDatabase(_connectionString);
            var col = db.GetCollection<TenantDoc>(TenantsCollection);
            var deleted = col.Delete(tenantId);
            if (deleted)
                InsertEvent(db, tenantId, TenantStreamEvent.Types.Retired, null);
            return Task.CompletedTask;
        }

        public async IAsyncEnumerable<TenantStreamEvent> StreamLifecycleEventsAsync(
            [EnumeratorCancellation] CancellationToken ct = default)
        {
            int lastId = 0;
            while (!ct.IsCancellationRequested)
            {
                using var db = new LiteDatabase(_connectionString);
                var col = db.GetCollection<EventDoc>(EventsCollection);
                var docs = col.Find(d => d.Id > lastId).OrderBy(d => d.Id).ToList();

                foreach (var doc in docs)
                {
                    lastId = doc.Id;
                    yield return new TenantStreamEvent
                    {
                        TenantId = doc.TenantId,
                        EventType = doc.EventType,
                        OccurredAt = new DateTimeOffset(doc.OccurredAt, TimeSpan.Zero),
                        Detail = doc.Detail
                    };
                }

                await Task.Delay(500, ct).ConfigureAwait(false);
            }
        }

        public Task<bool> IsTenantActiveAsync(string tenantId, CancellationToken ct = default)
        {
            using var db = new LiteDatabase(_connectionString);
            var col = db.GetCollection<TenantDoc>(TenantsCollection);
            var doc = col.FindById(tenantId);
            return Task.FromResult(doc != null && doc.IsActive);
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private static TenantStreamContext ToContext(TenantDoc doc)
        {
            return new TenantStreamContext
            {
                TenantId = doc.TenantId,
                TenantName = doc.TenantName,
                IsActive = doc.IsActive,
                CreatedAt = new DateTimeOffset(doc.CreatedAt, TimeSpan.Zero),
                SuspendedAt = doc.SuspendedAt.HasValue ? new DateTimeOffset(doc.SuspendedAt.Value, TimeSpan.Zero) : null,
                SuspensionReason = doc.SuspensionReason,
                Quota = string.IsNullOrEmpty(doc.QuotaJson)
                    ? TenantQuotaPolicy.Default
                    : System.Text.Json.JsonSerializer.Deserialize<TenantQuotaPolicy>(doc.QuotaJson) ?? TenantQuotaPolicy.Default
            };
        }

        private static void InsertEvent(LiteDatabase db, string tenantId, string eventType, string? detail)
        {
            var col = db.GetCollection<EventDoc>(EventsCollection);
            col.Insert(new EventDoc
            {
                TenantId = tenantId,
                EventType = eventType,
                OccurredAt = DateTime.UtcNow,
                Detail = detail
            });
        }
    }
}
