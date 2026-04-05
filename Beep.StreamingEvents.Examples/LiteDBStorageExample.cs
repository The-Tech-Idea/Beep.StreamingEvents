// ============================================================================
// Example: LiteDB Storage Provider
// ============================================================================
// Demonstrates LiteDB embedded NoSQL storage — serverless, document-oriented.
//
// Config file: litedb-storage.properties
// ============================================================================

using System;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Examples
{
    public static class LiteDBStorageExample
    {
        public static async Task RunAsync()
        {
            // ── 1. Create from config ─────────────────────────────────────────
            await using var node = BeepStreaming.CreateFromConfig("litedb-storage.properties");
            var coordinator = ((BeepStreamingNode)node).Coordinator;
            await node.StartAsync();
            Console.WriteLine($"LiteDB storage node '{node.NodeId}' started.");

            // ── 2. Publish events ─────────────────────────────────────────────
            for (int i = 0; i < 25; i++)
            {
                var envelope = new EventEnvelope<OrderPlaced>
                {
                    EventType = "ecommerce.order.OrderPlaced",
                    Topic = "orders",
                    PartitionKey = $"customer-{i % 3}",
                    Payload = new OrderPlaced($"ORD-{i:D4}", $"customer-{i % 3}", 9.99m + i, DateTime.UtcNow)
                };

                await coordinator.PublishAsync(envelope);
            }

            Console.WriteLine("Published 25 events to LiteDB embedded storage.");

            // ── 3. Consume events ─────────────────────────────────────────────
            var subscription = new SubscriptionDescriptor
            {
                TopicName = "orders",
                DeliverySemantics = DeliverySemantics.AtLeastOnce,
                AckStrategy = AckStrategy.AfterHandler,
                GroupPolicy = new ConsumerGroupPolicy
                {
                    GroupId = "litedb-demo",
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

            Console.WriteLine($"Consumed {consumed} events from LiteDB storage.");

            // ── 4. Shutdown ───────────────────────────────────────────────────
            await node.StopAsync();
            Console.WriteLine("LiteDB node stopped — data file persists.");
        }
    }
}
