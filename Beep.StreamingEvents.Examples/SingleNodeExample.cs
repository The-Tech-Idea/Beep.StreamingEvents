// ============================================================================
// Example: Single-Node Publish & Consume
// ============================================================================
// Demonstrates creating a single-node streaming instance from a config file,
// publishing an event, and consuming it.
//
// Config file: single-node.properties
// ============================================================================

using System;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Examples
{
    // Business payload
    public record OrderPlaced(string OrderId, string CustomerId, decimal Total, DateTime PlacedAt);

    public static class SingleNodeExample
    {
        public static async Task RunAsync()
        {
            // ── 1. Create node from config file ───────────────────────────────
            await using var node = BeepStreaming.CreateFromConfig("single-node.properties");

            // Access the underlying coordinator for pub/sub
            var coordinator = ((BeepStreamingNode)node).Coordinator;

            // ── 2. Start the node ─────────────────────────────────────────────
            await node.StartAsync();
            Console.WriteLine($"Node '{node.NodeId}' started — Status: {node.Status}");

            // ── 3. Publish an event ───────────────────────────────────────────
            var envelope = new EventEnvelope<OrderPlaced>
            {
                EventType = "ecommerce.order.OrderPlaced",
                Topic = "orders",
                PartitionKey = "customer-42",
                Payload = new OrderPlaced("ORD-001", "customer-42", 99.95m, DateTime.UtcNow)
            };

            var result = await coordinator.PublishAsync(envelope);
            Console.WriteLine($"Published: EventId={result.EventId}, Success={result.Success}");

            // ── 4. Consume events ─────────────────────────────────────────────
            var subscription = new SubscriptionDescriptor
            {
                TopicName = "orders",
                DeliverySemantics = DeliverySemantics.AtLeastOnce,
                AckStrategy = AckStrategy.AfterHandler,
                GroupPolicy = new ConsumerGroupPolicy
                {
                    GroupId = "example-consumer",
                    MaxConcurrency = 1,
                    PreserveOrdering = true
                }
            };

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

            await coordinator.ConsumeAsync<OrderPlaced>(
                subscription,
                async (received, ct) =>
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    var order = received.Envelope.Payload;
                    Console.WriteLine($"Received: OrderId={order.OrderId}, " +
                                      $"Customer={order.CustomerId}, " +
                                      $"Total={order.Total:C}");
                    sw.Stop();
                    return EventProcessingResult.Success(
                        received.Envelope.EventId,
                        received.Envelope.Topic,
                        sw.Elapsed);
                },
                cancellationToken: cts.Token);

            // ── 5. Stop ───────────────────────────────────────────────────────
            await node.StopAsync();
            Console.WriteLine("Node stopped.");
        }
    }
}
