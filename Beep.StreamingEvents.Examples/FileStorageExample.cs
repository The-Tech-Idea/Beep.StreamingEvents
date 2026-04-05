// ============================================================================
// Example: File-Based Storage Provider
// ============================================================================
// Demonstrates Kafka-style segmented log storage with append-only binary
// format, sparse offset indexes, and segment rollover.
//
// Config file: file-storage.properties
// ============================================================================

using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Examples
{
    public static class FileStorageExample
    {
        public static async Task RunAsync()
        {
            // ── 1. Create from config ─────────────────────────────────────────
            await using var node = BeepStreaming.CreateFromConfig("file-storage.properties");

            // Or create directly with explicit parameters:
            //   var storage = new FileBasedStorageProvider(
            //       dataDir: "./data/streams",
            //       maxSegmentBytes: 100 * 1024 * 1024,  // 100 MB
            //       indexIntervalBytes: 32_768);          // 32 KB index interval
            //   await using var node = BeepStreaming.CreateWithStorage(storage);

            var coordinator = ((BeepStreamingNode)node).Coordinator;
            await node.StartAsync();
            Console.WriteLine($"File storage node '{node.NodeId}' started.");

            // ── 2. Publish events to trigger log segment writes ───────────────
            for (int i = 0; i < 100; i++)
            {
                var envelope = new EventEnvelope<OrderPlaced>
                {
                    EventType = "ecommerce.order.OrderPlaced",
                    Topic = "orders",
                    PartitionKey = $"customer-{i % 10}",
                    Payload = new OrderPlaced($"ORD-{i:D4}", $"customer-{i % 10}", 49.99m + i, DateTime.UtcNow)
                };

                await coordinator.PublishAsync(envelope);
            }

            Console.WriteLine("Published 100 events to file-backed storage.");

            // ── 3. Subscribe and consume from persisted data ──────────────────
            var subscription = new SubscriptionDescriptor
            {
                TopicName = "orders",
                DeliverySemantics = DeliverySemantics.AtLeastOnce,
                AckStrategy = AckStrategy.AfterHandler,
                GroupPolicy = new ConsumerGroupPolicy
                {
                    GroupId = "file-storage-demo",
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
                    if (consumed % 25 == 0)
                        Console.WriteLine($"  Consumed {consumed}: {receivedEvent.Envelope.Payload}");
                    await receivedEvent.AckContext.AckAsync(cts.Token);
                }
            }
            catch (OperationCanceledException) { }

            Console.WriteLine($"Total consumed: {consumed} events from file storage.");

            // ── 4. Graceful shutdown ──────────────────────────────────────────
            await node.StopAsync();
            Console.WriteLine("File storage node stopped — data persists on disk.");
        }
    }
}
