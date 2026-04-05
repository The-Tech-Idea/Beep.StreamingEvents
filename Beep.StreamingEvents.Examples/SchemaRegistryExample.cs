// ============================================================================
// Example: Schema Registry Interceptors
// ============================================================================
// Demonstrates schema validation on publish and consume using the
// ISchemaRegistry / InMemorySchemaRegistry integration.
//
// Key classes: SchemaRegistryProducerInterceptor, SchemaRegistryConsumerInterceptor,
//              InMemorySchemaRegistry, StreamPipelineBuilder.UseSchemaRegistry()
// ============================================================================

using System;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Examples
{
    public static class SchemaRegistryExample
    {
        public static async Task RunAsync()
        {
            // ── 1. Create node ────────────────────────────────────────────────
            await using var node = BeepStreaming.CreateFromConfig("single-node.properties");
            var coordinator = ((BeepStreamingNode)node).Coordinator;

            // ── 2. Set up schema registry ─────────────────────────────────────
            var registry = new InMemoryStreamSchemaRegistry();

            // Register a schema for our event type
            await registry.RegisterSchemaAsync(
                subject: "ecommerce.order.OrderPlaced.v1",
                schemaDefinition: "{}",  // Simplified for demo
                format: StreamSchemaFormat.Json);

            // ── 3. Build pipeline with schema registry ────────────────────────
            var pipeline = new StreamPipelineBuilder()
                .UseSchemaRegistry(registry, StreamSchemaFormat.Json)
                .UseCorrelationPropagator();

            var (producerChain, consumerChain) = pipeline.Build();

            await node.StartAsync();
            Console.WriteLine("Node started with schema registry pipeline.");

            // ── 4. Publish — schema ID header is stamped automatically ────────
            var envelope = new EventEnvelope<OrderPlaced>
            {
                EventType = "ecommerce.order.OrderPlaced",
                Topic     = "orders",
                PartitionKey = "customer-1",
                Payload   = new OrderPlaced("ORD-001", "customer-1", 49.99m, DateTime.UtcNow)
            };

            var result = await coordinator.PublishAsync(envelope);
            Console.WriteLine($"Published with schema validation: Success={result.Success}");

            // ── 5. Consume — schema is validated before handler ───────────────
            var subscription = new SubscriptionDescriptor
            {
                TopicName = "orders",
                DeliverySemantics = DeliverySemantics.AtLeastOnce,
                AckStrategy = AckStrategy.AfterHandler,
                GroupPolicy = new ConsumerGroupPolicy
                {
                    GroupId = "schema-demo",
                    MaxConcurrency = 1,
                    PreserveOrdering = true
                }
            };

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            try
            {
                await foreach (var received in coordinator.StreamAsync<OrderPlaced>(subscription, cancellationToken: cts.Token))
                {
                    Console.WriteLine($"  Received validated event: {received.Envelope.Payload}");
                    await received.AckContext.AckAsync(cts.Token);
                }
            }
            catch (OperationCanceledException) { }

            await node.StopAsync();
        }
    }
}
