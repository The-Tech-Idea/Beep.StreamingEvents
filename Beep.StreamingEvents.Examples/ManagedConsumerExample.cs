// ============================================================================
// Example: Managed Consumer
// ============================================================================
// Demonstrates ManagedConsumer<T> with fluent builder:
//   coordinator subscribe → worker pool → backpressure → retry routing.
//
// Config file: pipeline-consumer.properties
// Key classes: ManagedConsumer<T>, ManagedConsumerBuilder<T>,
//              ConsumerWorkerPool<T>, BackpressureController, RetryTopicRouter
// ============================================================================

using System;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Examples
{
    public static class ManagedConsumerExample
    {
        public static async Task RunAsync()
        {
            // ── 1. Create node ────────────────────────────────────────────────
            await using var node = BeepStreaming.CreateFromConfig("pipeline-consumer.properties");
            var coordinator = ((BeepStreamingNode)node).Coordinator;
            await node.StartAsync();

            // ── 2. Publish some events ────────────────────────────────────────
            for (int i = 0; i < 50; i++)
            {
                await coordinator.PublishAsync(new EventEnvelope<OrderPlaced>
                {
                    EventType = "ecommerce.order.OrderPlaced",
                    Topic = "orders",
                    PartitionKey = $"customer-{i % 10}",
                    Payload = new OrderPlaced($"ORD-{i:D4}", $"customer-{i % 10}", 19.99m + i, DateTime.UtcNow)
                });
            }

            Console.WriteLine("Published 50 events.");

            // ── 3. Build managed consumer with full pipeline ──────────────────
            var retryConfig = new RetryTopicConfig
            {
                OriginalTopic = "orders",
                DlqTopicName  = "orders.dead-letter",
                Levels = new[]
                {
                    new RetryTopicLevel { SuffixName = "retry-1", Delay = TimeSpan.FromSeconds(1), MaxAttempts = 2 },
                    new RetryTopicLevel { SuffixName = "retry-2", Delay = TimeSpan.FromSeconds(5), MaxAttempts = 1 }
                }
            };

            using var consumer = coordinator
                .CreateManagedConsumer<OrderPlaced>("orders", "managed-demo")
                .WithWorkerPool(maxConcurrency: 4, queueCapacity: 512)
                .WithBackpressure(highWatermark: 100, lowWatermark: 20)
                .WithRetryRouter(retryConfig)
                .WithHandler(async (receivedEvent, ct) =>
                {
                    var order = receivedEvent.Envelope.Payload;
                    Console.WriteLine($"  Processing: {order.OrderId} — ${order.Total}");

                    // Simulate occasional failures to trigger retry routing
                    if (order.Total > 60m)
                        throw new InvalidOperationException("Payment declined!");

                    await Task.CompletedTask;
                })
                .Build();

            // ── 4. Start the managed consumer ─────────────────────────────────
            consumer.Start();
            Console.WriteLine("Managed consumer started (4 workers, backpressure, retry).");

            // Let it process for a bit
            await Task.Delay(TimeSpan.FromSeconds(5));

            // ── 5. Stop gracefully ────────────────────────────────────────────
            await consumer.StopAsync();
            Console.WriteLine("Managed consumer stopped.");

            await node.StopAsync();
        }
    }
}
