using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Thread-safe in-memory implementation of <see cref="ISagaStateStore{TState}"/>
    /// with optimistic concurrency via version checking.
    /// Suitable for unit tests and single-process deployments.
    /// </summary>
    public sealed class InMemorySagaStateStore<TState> : ISagaStateStore<TState>
    {
        private readonly ConcurrentDictionary<string, SagaInstance<TState>> _store = new(StringComparer.Ordinal);

        /// <inheritdoc />
        public Task<SagaInstance<TState>?> LoadAsync(string sagaId, CancellationToken cancellationToken = default)
        {
            _store.TryGetValue(sagaId, out var instance);
            return Task.FromResult(instance);
        }

        /// <inheritdoc />
        public Task SaveAsync(SagaInstance<TState> instance, long expectedVersion, CancellationToken cancellationToken = default)
        {
            if (instance is null) throw new ArgumentNullException(nameof(instance));

            _store.AddOrUpdate(
                instance.SagaId,
                addValueFactory: _ =>
                {
                    // Accept -1 (SagaOrchestrator.StartAsync sentinel) or 0 as "new item"
                    if (expectedVersion != -1 && expectedVersion != 0)
                        throw new SagaConcurrencyException(instance.SagaId, expectedVersion, 0);
                    return instance;
                },
                updateValueFactory: (_, existing) =>
                {
                    if (existing.Version != expectedVersion)
                        throw new SagaConcurrencyException(instance.SagaId, expectedVersion, existing.Version);
                    return instance;
                });

            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public Task DeleteAsync(string sagaId, CancellationToken cancellationToken = default)
        {
            _store.TryRemove(sagaId, out _);
            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public async IAsyncEnumerable<SagaInstance<TState>> ListByStatusAsync(
            SagaStatus status,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            foreach (var instance in _store.Values.Where(s => s.Status == status))
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return instance;
            }
            await Task.CompletedTask;
        }

        /// <inheritdoc />
        public async IAsyncEnumerable<SagaInstance<TState>> ListTimedOutAsync(
            DateTimeOffset before,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            foreach (var instance in _store.Values.Where(s =>
                (s.Status == SagaStatus.Running || s.Status == SagaStatus.WaitingForReply)
                && s.LastUpdatedAt < before))
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return instance;
            }
            await Task.CompletedTask;
        }

        /// <summary>Returns the number of saga instances in the store (test helper).</summary>
        public int Count => _store.Count;

        /// <summary>Removes all sagas (test helper).</summary>
        public void Clear() => _store.Clear();
    }
}
