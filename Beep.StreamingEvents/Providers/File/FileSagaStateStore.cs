using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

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
        private readonly ILogger<FileSagaStateStore<TState>>? _logger;

        public FileSagaStateStore(BeepStreamConfigFile config, ILogger<FileSagaStateStore<TState>>? logger = null)
        {
            var root = config?.GetString("storage.file.data.dir", "./data") ?? "./data";
            _dir = Path.Combine(root, "sagas");
            _logger = logger;
            Directory.CreateDirectory(_dir);
        }

        public FileSagaStateStore(string dataDir, ILogger<FileSagaStateStore<TState>>? logger = null)
        {
            _dir = Path.Combine(dataDir ?? throw new ArgumentNullException(nameof(dataDir)), "sagas");
            _logger = logger;
            Directory.CreateDirectory(_dir);
        }

        // ── ISagaStateStore ───────────────────────────────────────────────────

        public async Task<SagaInstance<TState>?> LoadAsync(string sagaId, CancellationToken cancellationToken = default)
        {
            var path = GetPath(sagaId);
            if (!File.Exists(path)) return null;

            var doc = await TryLoadDocAsync(path, cancellationToken, "load").ConfigureAwait(false);
            if (doc is null) return null;
            return TryToInstance(doc, path, "load");
        }

        public async Task SaveAsync(SagaInstance<TState> instance, long expectedVersion, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(instance);

            var path = GetPath(instance.SagaId);
            if (File.Exists(path))
            {
                var existing = await TryLoadDocAsync(path, cancellationToken, "save").ConfigureAwait(false);
                if (existing is null)
                {
                    if (expectedVersion != -1 && expectedVersion != 0)
                        throw new SagaConcurrencyException(instance.SagaId, expectedVersion, 0);
                }
                else
                {
                    var existingInstance = TryToInstance(existing, path, "save");
                    if (expectedVersion == -1 || expectedVersion == 0)
                    {
                        if (existingInstance is not null)
                            throw new SagaConcurrencyException(instance.SagaId, expectedVersion, existing.Version);
                    }
                    else if (existing.Version != expectedVersion)
                    {
                        throw new SagaConcurrencyException(instance.SagaId, expectedVersion, existing.Version);
                    }
                }
            }
            else
            {
                // Accept -1 (SagaOrchestrator.StartAsync sentinel) or 0 as "new item"
                if (expectedVersion != -1 && expectedVersion != 0)
                    throw new SagaConcurrencyException(instance.SagaId, expectedVersion, 0);
            }

            await AtomicWriteAsync(path, ToDoc(instance), cancellationToken).ConfigureAwait(false);
        }

        public Task DeleteAsync(string sagaId, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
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
                var doc = await TryLoadDocAsync(file, cancellationToken, "list by status").ConfigureAwait(false);
                if (doc is null) continue;
                if (doc.Status == (int)status)
                {
                    var instance = TryToInstance(doc, file, "list by status");
                    if (instance is not null)
                        yield return instance;
                }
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
                var doc = await TryLoadDocAsync(file, cancellationToken, "list timed out").ConfigureAwait(false);
                if (doc is null) continue;
                if ((doc.Status == (int)SagaStatus.Running || doc.Status == (int)SagaStatus.WaitingForReply)
                    && doc.LastUpdatedAt < before)
                {
                    var instance = TryToInstance(doc, file, "list timed out");
                    if (instance is not null)
                        yield return instance;
                }
            }
            await Task.CompletedTask;
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private string GetPath(string sagaId)
            => Path.Combine(_dir, CrossPlatformPath.SanitizeName(sagaId) + ".json");

        private async Task<SagaDoc?> TryLoadDocAsync(string path, CancellationToken cancellationToken, string operation)
        {
            try
            {
                return await FileJsonDocumentStore.ReadAsync<SagaDoc>(path, s_json, cancellationToken).ConfigureAwait(false)
                    ?? throw new InvalidOperationException($"Failed to deserialize {path}");
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex,
                    "Saga state store {Operation} skipped corrupt saga document at {SagaPath}",
                    operation,
                    path);
                return null;
            }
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

        private SagaInstance<TState>? TryToInstance(SagaDoc doc, string path, string operation)
        {
            try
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
            catch (Exception ex)
            {
                _logger?.LogWarning(ex,
                    "Saga state store {Operation} skipped corrupt saga record at {SagaPath}",
                    operation,
                    path);
                return null;
            }
        }

        private static async Task AtomicWriteAsync(string path, SagaDoc doc, CancellationToken cancellationToken)
            => await FileJsonDocumentStore.WriteAtomicAsync(path, doc, s_json, cancellationToken).ConfigureAwait(false);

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
