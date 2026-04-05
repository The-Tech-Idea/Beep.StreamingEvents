// ============================================================================
// Example: SQLite Storage Provider
// ============================================================================
// Demonstrates SQLite WAL-mode storage with table-per-partition.
//
// Config file: sqlite-storage.properties
// ============================================================================

using System;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Examples
{
    public static class SQLiteStorageExample
    {
        public static async Task RunAsync()
        {
            // ── 1. Create from config ─────────────────────────────────────────
            await using var node = BeepStreaming.CreateFromConfig("sqlite-storage.properties");
            var coordinator = ((BeepStreamingNode)node).Coordinator;
            await node.StartAsync();
            Console.WriteLine($"SQLite storage node '{node.NodeId}' started.");

            // ── 2. Publish and persist events ─────────────────────────────────
            for (int i = 0; i < 50; i++)
            {
                var envelope = new EventEnvelope<OrderPlaced>
                {
                    EventType = "ecommerce.order.OrderPlaced",
                    Topic = "orders",
                    PartitionKey = $"customer-{i % 5}",
                    Payload = new OrderPlaced($"ORD-{i:D4}", $"customer-{i % 5}", 19.99m + i, DateTime.UtcNow)
                };

                await coordinator.PublishAsync(envelope);
            }

            Console.WriteLine("Published 50 events to SQLite storage (WAL mode).");

            // ── 3. Consume events ─────────────────────────────────────────────
            var subscription = new SubscriptionDescriptor
            {
                TopicName = "orders",
                DeliverySemantics = DeliverySemantics.AtLeastOnce,
                AckStrategy = AckStrategy.AfterHandler,
                GroupPolicy = new ConsumerGroupPolicy
                {
                    GroupId = "sqlite-demo",
                    MaxConcurrency = 1,
                    PreserveOrdering = true
                }
            };

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            int consumed = 0;
            try
            {
                await foreach (var receivedEvent in coordinator.StreamAsync<OrderPlaced>(subscription, cancellationToken: cts.Token))
                {
                    consumed++;
                    await receivedEvent.AckContext.AckAsync(cts.Token);
                }
            }
            catch (OperationCanceledException) { }

            Console.WriteLine($"Consumed {consumed} events from SQLite storage.");

            // ── 4. Shutdown ───────────────────────────────────────────────────
            await node.StopAsync();
            Console.WriteLine("SQLite node stopped — database file persists.");
        }
    }
}
