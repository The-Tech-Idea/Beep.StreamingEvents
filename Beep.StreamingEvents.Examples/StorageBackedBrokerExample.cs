// ============================================================================
// Example: Storage-Backed Broker Adapter
// ============================================================================
// Demonstrates the StorageBackedBrokerAdapter that wraps any
// IStreamStorageProvider and exposes it as an IBrokerAdapter for
// persist-first publishing and durable subscriptions.
//
// Config file: file-storage.properties (or any storage config)
// ============================================================================

using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Examples
{
    public static class StorageBackedBrokerExample
    {
        public static async Task RunAsync()
        {
            // ── 1. Create storage provider and adapter ────────────────────────
            var storage = new FileBasedStorageProvider(
                dataDir: "./data/broker-adapter-demo",
                maxSegmentBytes: 10 * 1024 * 1024);  // 10 MB segments

            var adapter = new StorageBackedBrokerAdapter(storage);

            Console.WriteLine("Created StorageBackedBrokerAdapter over file storage.");

            // ── 2. Use it as a standard IBrokerAdapter ────────────────────────
            // The adapter implements IBrokerAdapter, so it can be injected
            // into EventStreamingCoordinator or used standalone.

            var options = new BeepStreamingOptions { StorageProvider = storage };
            await using var node = BeepStreaming.CreateWithStorage(storage, options);
            var coordinator = ((BeepStreamingNode)node).Coordinator;
            await node.StartAsync();

            // ── 3. Publish — writes to storage first, then notifies subscribers
            for (int i = 0; i < 20; i++)
            {
                var envelope = new EventEnvelope<OrderPlaced>
                {
                    EventType = "ecommerce.order.OrderPlaced",
                    Topic = "orders",
                    PartitionKey = $"customer-{i % 4}",
                    Payload = new OrderPlaced($"ORD-{i:D4}", $"customer-{i % 4}", 29.99m, DateTime.UtcNow)
                };

                await coordinator.PublishAsync(envelope);
            }

            Console.WriteLine("Published 20 events — persisted to storage first.");

            // ── 4. Consume — reads from committed offsets, persisted durably ──
            var subscription = new SubscriptionDescriptor
            {
                TopicName = "orders",
                DeliverySemantics = DeliverySemantics.AtLeastOnce,
                AckStrategy = AckStrategy.AfterHandler,
                GroupPolicy = new ConsumerGroupPolicy
                {
                    GroupId = "storage-adapter-demo",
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

            Console.WriteLine($"Consumed {consumed} events via storage-backed adapter.");

            await node.StopAsync();
        }
    }
}
