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
    /// File-based <see cref="ISagaStateStore{TState}"/> with optimistic concurrency.
    /// Layout: <c>{dataDir}/sagas/{sagaId}.json</c>
    /// </summary>
    public sealed class FileSagaStateStore<TState> : ISagaStateStore<TState>
    {
        private readonly string _dir;
        private static readonly JsonSerializerOptions s_json = new() { WriteIndented = false };

        public FileSagaStateStore(BeepStreamConfigFile config)
        {
            var root = config?.GetString("storage.file.data.dir", "./data") ?? "./data";
            _dir = Path.Combine(root, "sagas");
            Directory.CreateDirectory(_dir);
        }

        public FileSagaStateStore(string dataDir)
        {
            _dir = Path.Combine(dataDir ?? throw new ArgumentNullException(nameof(dataDir)), "sagas");
            Directory.CreateDirectory(_dir);
        }

        // ── ISagaStateStore ───────────────────────────────────────────────────

        public Task<SagaInstance<TState>?> LoadAsync(string sagaId, CancellationToken cancellationToken = default)
        {
            var path = GetPath(sagaId);
            if (!File.Exists(path)) return Task.FromResult<SagaInstance<TState>?>(null);

            var doc = LoadDoc(path);
            return Task.FromResult<SagaInstance<TState>?>(ToInstance(doc));
        }

        public Task SaveAsync(SagaInstance<TState> instance, long expectedVersion, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(instance);

            var path = GetPath(instance.SagaId);
            if (File.Exists(path))
            {
                var existing = LoadDoc(path);
                if (existing.Version != expectedVersion)
                    throw new SagaConcurrencyException(instance.SagaId, expectedVersion, existing.Version);
            }
            else
            {
                // Accept -1 (SagaOrchestrator.StartAsync sentinel) or 0 as "new item"
                if (expectedVersion != -1 && expectedVersion != 0)
                    throw new SagaConcurrencyException(instance.SagaId, expectedVersion, 0);
            }

            AtomicWrite(path, ToDoc(instance));
            return Task.CompletedTask;
        }

        public Task DeleteAsync(string sagaId, CancellationToken cancellationToken = default)
        {
            var path = GetPath(sagaId);
            if (File.Exists(path)) File.Delete(path);
            return Task.CompletedTask;
        }

        public async IAsyncEnumerable<SagaInstance<TState>> ListByStatusAsync(
            SagaStatus status,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            foreach (var file in Directory.GetFiles(_dir, "*.json"))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var doc = LoadDoc(file);
                if (doc.Status == (int)status)
                    yield return ToInstance(doc);
            }
            await Task.CompletedTask;
        }

        public async IAsyncEnumerable<SagaInstance<TState>> ListTimedOutAsync(
            DateTimeOffset before,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            foreach (var file in Directory.GetFiles(_dir, "*.json"))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var doc = LoadDoc(file);
                if ((doc.Status == (int)SagaStatus.Running || doc.Status == (int)SagaStatus.WaitingForReply)
                    && doc.LastUpdatedAt < before)
                    yield return ToInstance(doc);
            }
            await Task.CompletedTask;
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private string GetPath(string sagaId)
            => Path.Combine(_dir, CrossPlatformPath.SanitizeName(sagaId) + ".json");

        private static SagaDoc LoadDoc(string path)
        {
            var json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<SagaDoc>(json)
                   ?? throw new InvalidOperationException($"Failed to deserialize {path}");
        }

        private static SagaDoc ToDoc(SagaInstance<TState> inst)
        {
            return new SagaDoc
            {
                SagaId = inst.SagaId,
                SagaName = inst.SagaName ?? string.Empty,
                Status = (int)inst.Status,
                StateJson = JsonSerializer.Serialize(inst.State),
                CurrentStepIndex = inst.CurrentStepIndex,
                CompletedStepNames = inst.CompletedStepNames is { Count: > 0 }
                    ? new List<string>(inst.CompletedStepNames)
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
            return new SagaInstance<TState>
            {
                SagaId = doc.SagaId ?? string.Empty,
                SagaName = doc.SagaName ?? string.Empty,
                Status = (SagaStatus)doc.Status,
                State = JsonSerializer.Deserialize<TState>(doc.StateJson ?? "{}")!,
                CurrentStepIndex = doc.CurrentStepIndex,
                CompletedStepNames = doc.CompletedStepNames?.AsReadOnly() ?? (IReadOnlyList<string>)Array.Empty<string>(),
                StartedAt = doc.StartedAt,
                LastUpdatedAt = doc.LastUpdatedAt,
                CompletedAt = doc.CompletedAt,
                FailureReason = doc.FailureReason,
                CorrelationId = doc.CorrelationId ?? string.Empty,
                Version = doc.Version
            };
        }

        private static void AtomicWrite<T>(string path, T doc)
        {
            var tmp = path + ".tmp";
            var json = JsonSerializer.Serialize(doc, s_json);
            File.WriteAllText(tmp, json);
            File.Move(tmp, path, overwrite: true);
        }

        // ── Inner document ────────────────────────────────────────────────────

        private sealed class SagaDoc
        {
            public string? SagaId { get; set; }
            public string? SagaName { get; set; }
            public int Status { get; set; }
            public string? StateJson { get; set; }
            public int CurrentStepIndex { get; set; }
            public List<string>? CompletedStepNames { get; set; }
            public DateTimeOffset StartedAt { get; set; }
            public DateTimeOffset LastUpdatedAt { get; set; }
            public DateTimeOffset? CompletedAt { get; set; }
            public string? FailureReason { get; set; }
            public string? CorrelationId { get; set; }
            public long Version { get; set; }
        }
    }
}
