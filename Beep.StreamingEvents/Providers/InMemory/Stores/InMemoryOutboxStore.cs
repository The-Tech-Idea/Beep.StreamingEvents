using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents
{
    /// <summary>
    /// Thread-safe in-memory implementation of <see cref="IOutboxStore"/>.
    /// Suitable for unit tests, local dev, and single-process deployments.
    /// Production workloads should use a durable implementation backed by a database.
    /// </summary>
    public sealed class InMemoryOutboxStore : IOutboxStore
    {
        private readonly ConcurrentDictionary<string, OutboxRecord> _records = new(StringComparer.Ordinal);

        /// <inheritdoc />
        public Task InsertAsync(OutboxRecord record, CancellationToken cancellationToken = default)
        {
            if (record is null) throw new ArgumentNullException(nameof(record));
            if (string.IsNullOrWhiteSpace(record.OutboxId))
                throw new ArgumentException("OutboxId is required.", nameof(record));

            if (!_records.TryAdd(record.OutboxId, record))
                throw new InvalidOperationException($"Outbox record '{record.OutboxId}' already exists.");

            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public Task<IReadOnlyList<OutboxRecord>> FetchPendingAsync(int batchSize, CancellationToken cancellationToken = default)
        {
            var pending = _records.Values
                .Where(r => r.Status == "Pending")
                .OrderBy(r => r.CreatedAt)
                .Take(batchSize)
                .ToList();

            return Task.FromResult<IReadOnlyList<OutboxRecord>>(pending);
        }

        /// <inheritdoc />
        public Task MarkDispatchedAsync(string outboxId, CancellationToken cancellationToken = default)
        {
            if (_records.TryGetValue(outboxId, out var record))
            {
                record.Status = "Dispatched";
                record.DispatchedAt = DateTime.UtcNow;
            }
            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public Task MarkFailedAsync(string outboxId, string reason, CancellationToken cancellationToken = default)
        {
            if (_records.TryGetValue(outboxId, out var record))
            {
                record.Status = "Failed";
                record.FailedAt = DateTime.UtcNow;
                record.FailureReason = reason;
                record.AttemptCount++;
            }
            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public Task AbandonStaleAsync(TimeSpan maxAge, CancellationToken cancellationToken = default)
        {
            var cutoff = DateTime.UtcNow - maxAge;
            foreach (var record in _records.Values)
            {
                if (record.Status == "Pending" && record.CreatedAt < cutoff)
                {
                    record.Status = "Abandoned";
                }
            }
            return Task.CompletedTask;
        }

        /// <summary>Returns the total number of records in the store (test helper).</summary>
        public int Count => _records.Count;

        /// <summary>Removes all records (test helper).</summary>
        public void Clear() => _records.Clear();
    }
}
