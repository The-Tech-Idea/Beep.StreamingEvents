// ============================================================================
// Example: Outbox Pattern
// ============================================================================
// Demonstrates the OutboxDispatcherService: reliable publish from a database
// transaction using the outbox pattern.
//
// Key classes: OutboxDispatcherService, IOutboxStore, OutboxRecord,
//              EventStreamingCoordinator.EnableOutbox()
// ============================================================================

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Examples
{
    /// <summary>
    /// Simple in-memory outbox store for demonstration purposes.
    /// In production, use a database-backed implementation that participates
    /// in the same transaction as your business writes.
    /// </summary>
    internal sealed class InMemoryOutboxStore : IOutboxStore
    {
        private readonly ConcurrentDictionary<string, OutboxRecord> _records = new();

        public Task InsertAsync(OutboxRecord record, CancellationToken ct = default)
        {
            _records[record.OutboxId] = record;
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<OutboxRecord>> FetchPendingAsync(int batchSize, CancellationToken ct = default)
        {
            var pending = _records.Values
                .Where(r => r.Status == "Pending")
                .Take(batchSize)
                .ToList() as IReadOnlyList<OutboxRecord>;
            return Task.FromResult(pending);
        }

        public Task MarkDispatchedAsync(string outboxId, CancellationToken ct = default)
        {
            if (_records.TryGetValue(outboxId, out var r))
            {
                r.Status = "Dispatched";
                r.DispatchedAt = DateTime.UtcNow;
            }
            return Task.CompletedTask;
        }

        public Task MarkFailedAsync(string outboxId, string reason, CancellationToken ct = default)
        {
            if (_records.TryGetValue(outboxId, out var r))
            {
                r.Status = "Failed";
                r.FailureReason = reason;
                r.FailedAt = DateTime.UtcNow;
            }
            return Task.CompletedTask;
        }

        public Task AbandonStaleAsync(TimeSpan maxAge, CancellationToken ct = default)
        {
            var cutoff = DateTime.UtcNow - maxAge;
            foreach (var r in _records.Values.Where(r => r.Status == "Pending" && r.CreatedAt < cutoff))
                r.Status = "Abandoned";
            return Task.CompletedTask;
        }
    }

    public static class OutboxPatternExample
    {
        public static async Task RunAsync()
        {
            // ── 1. Create node ────────────────────────────────────────────────
            await using var node = BeepStreaming.CreateFromConfig("single-node.properties");
            var coordinator = ((BeepStreamingNode)node).Coordinator;
            await node.StartAsync();

            // ── 2. Enable outbox dispatcher ───────────────────────────────────
            var outboxStore = new InMemoryOutboxStore();
            coordinator.EnableOutbox(outboxStore, pollInterval: TimeSpan.FromSeconds(1));
            Console.WriteLine("Outbox dispatcher enabled (1s poll interval).");

            // ── 3. Simulate a business transaction with outbox record ─────────
            // In production: BEGIN TX → insert business data → insert outbox → COMMIT TX
            var serializer = new JsonEventSerializer();
            var envelope = new EventEnvelope<OrderPlaced>
            {
                EventType    = "ecommerce.order.OrderPlaced",
                Topic        = "orders",
                PartitionKey = "customer-42",
                Payload      = new OrderPlaced("ORD-OUTBOX-001", "customer-42", 149.99m, DateTime.UtcNow)
            };

            var outboxRecord = new OutboxRecord
            {
                Topic           = "orders",
                EventType       = envelope.EventType,
                EventId         = envelope.EventId,
                PayloadBytes    = serializer.Serialize(envelope.Payload).ToArray(),
                PartitionKey    = envelope.PartitionKey,
                CorrelationId   = Guid.NewGuid().ToString(),
                IdempotencyKey  = $"order-{envelope.Payload.OrderId}"
            };

            await outboxStore.InsertAsync(outboxRecord);
            Console.WriteLine("Business transaction committed with outbox record.");

            // ── 4. Wait for dispatcher to pick up and publish ─────────────────
            await Task.Delay(TimeSpan.FromSeconds(3));
            Console.WriteLine("Outbox dispatcher should have published the event.");

            // ── 5. Shutdown ───────────────────────────────────────────────────
            await node.StopAsync();
        }
    }
}
