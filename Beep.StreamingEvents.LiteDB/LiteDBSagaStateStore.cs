using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LiteDB;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// LiteDB-backed <see cref="ISagaStateStore{TState}"/> with optimistic concurrency.
    /// Saga state is serialised to JSON and stored alongside version/status metadata.
    /// </summary>
    public sealed class LiteDBSagaStateStore<TState> : ISagaStateStore<TState>
    {
        private readonly ILiteCollection<SagaDoc> _col;

        public LiteDBSagaStateStore(BeepStreamConfigFile config)
        {
            var connStr = config?.GetString("storage.litedb.connection.string", "Filename=beep_stream.db;Connection=shared")
                          ?? "Filename=beep_stream.db;Connection=shared";
            var db = new LiteDatabase(connStr);
            _col = db.GetCollection<SagaDoc>("_saga_state");
            _col.EnsureIndex(x => x.Status);
        }

        public LiteDBSagaStateStore(LiteDatabase db)
        {
            _col = (db ?? throw new ArgumentNullException(nameof(db)))
                .GetCollection<SagaDoc>("_saga_state");
            _col.EnsureIndex(x => x.Status);
        }

        // ── ISagaStateStore ───────────────────────────────────────────────────

        public Task<SagaInstance<TState>?> LoadAsync(string sagaId, CancellationToken cancellationToken = default)
        {
            var doc = _col.FindById(sagaId);
            if (doc == null) return Task.FromResult<SagaInstance<TState>?>(null);
            return Task.FromResult<SagaInstance<TState>?>(ToInstance(doc));
        }

        public Task SaveAsync(SagaInstance<TState> instance, long expectedVersion, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(instance);

            var existing = _col.FindById(instance.SagaId);
            if (existing == null)
            {
                if (expectedVersion != 0)
                    throw new SagaConcurrencyException(instance.SagaId, expectedVersion, 0);

                _col.Insert(ToDoc(instance));
            }
            else
            {
                if (existing.Version != expectedVersion)
                    throw new SagaConcurrencyException(instance.SagaId, expectedVersion, existing.Version);

                _col.Update(ToDoc(instance));
            }

            return Task.CompletedTask;
        }

        public Task DeleteAsync(string sagaId, CancellationToken cancellationToken = default)
        {
            _col.Delete(sagaId);
            return Task.CompletedTask;
        }

        public async IAsyncEnumerable<SagaInstance<TState>> ListByStatusAsync(
            SagaStatus status,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var docs = _col.Find(Query.EQ(nameof(SagaDoc.Status), (int)status));
            foreach (var doc in docs)
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return ToInstance(doc);
            }
            await Task.CompletedTask;
        }

        public async IAsyncEnumerable<SagaInstance<TState>> ListTimedOutAsync(
            DateTimeOffset before,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            // Query running sagas, then filter by LastUpdatedAt in memory
            var docs = _col.Find(Query.EQ(nameof(SagaDoc.Status), (int)SagaStatus.Running));
            foreach (var doc in docs)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (doc.LastUpdatedAt < before)
                    yield return ToInstance(doc);
            }
            await Task.CompletedTask;
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private static SagaDoc ToDoc(SagaInstance<TState> inst)
        {
            return new SagaDoc
            {
                SagaId = inst.SagaId,
                SagaName = inst.SagaName ?? string.Empty,
                Status = (int)inst.Status,
                StateJson = System.Text.Json.JsonSerializer.Serialize(inst.State),
                CurrentStepIndex = inst.CurrentStepIndex,
                CompletedStepNamesJson = inst.CompletedStepNames is { Count: > 0 }
                    ? System.Text.Json.JsonSerializer.Serialize(inst.CompletedStepNames)
                    : null,
                StartedAt = inst.StartedAt,
                LastUpdatedAt = inst.LastUpdatedAt,
                CompletedAt = inst.CompletedAt,
                FailureReason = inst.FailureReason,
                CorrelationId = inst.CorrelationId ?? string.Empty,
                Version = inst.Version
            };
        }

        private static SagaInstance<TState> ToInstance(SagaDoc doc)
        {
            List<string>? stepNames = null;
            if (!string.IsNullOrEmpty(doc.CompletedStepNamesJson))
                stepNames = System.Text.Json.JsonSerializer.Deserialize<List<string>>(doc.CompletedStepNamesJson);

            return new SagaInstance<TState>
            {
                SagaId = doc.SagaId,
                SagaName = doc.SagaName,
                Status = (SagaStatus)doc.Status,
                State = System.Text.Json.JsonSerializer.Deserialize<TState>(doc.StateJson)!,
                CurrentStepIndex = doc.CurrentStepIndex,
                CompletedStepNames = stepNames?.AsReadOnly() ?? (IReadOnlyList<string>)Array.Empty<string>(),
                StartedAt = doc.StartedAt,
                LastUpdatedAt = doc.LastUpdatedAt,
                CompletedAt = doc.CompletedAt,
                FailureReason = doc.FailureReason,
                CorrelationId = doc.CorrelationId,
                Version = doc.Version
            };
        }

        // ── Inner document ────────────────────────────────────────────────────

        private sealed class SagaDoc
        {
            [BsonId]
            public string SagaId { get; set; } = string.Empty;

            public string SagaName { get; set; } = string.Empty;
            public int Status { get; set; }
            public string StateJson { get; set; } = string.Empty;
            public int CurrentStepIndex { get; set; }
            public string? CompletedStepNamesJson { get; set; }
            public DateTimeOffset StartedAt { get; set; }
            public DateTimeOffset LastUpdatedAt { get; set; }
            public DateTimeOffset? CompletedAt { get; set; }
            public string? FailureReason { get; set; }
            public string CorrelationId { get; set; } = string.Empty;
            public long Version { get; set; }
        }
    }
}
