// ============================================================================
// Example: Interceptor Composition
// ============================================================================
// Demonstrates building a pipeline with multiple interceptors stacked:
//   Tenant → Schema → Correlation → W3C Trace → ClaimCheck → Telemetry
//
// Each interceptor has an Order property that controls execution sequence.
// Lower Order values run first on publish, last on consume.
// ============================================================================

using System;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Examples
{
    public static class InterceptorCompositionExample
    {
        public static async Task RunAsync()
        {
            // ── 1. Create node ────────────────────────────────────────────────
            await using var node = BeepStreaming.CreateFromConfig("single-node.properties");
            var coordinator = ((BeepStreamingNode)node).Coordinator;

            // ── 2. Set up subsystem dependencies ──────────────────────────────
            var tenantRegistry = new InMemoryTenantRegistry();
            await tenantRegistry.RegisterAsync(new TenantStreamContext
            {
                TenantId = "acme-corp",
                IsActive = true
            });

            var schemaRegistry = new InMemoryStreamSchemaRegistry();
            await schemaRegistry.RegisterSchemaAsync(
                subject: "ecommerce.order.OrderPlaced.v1",
                schemaDefinition: "{}",
                format: StreamSchemaFormat.Json);

            var payloadStore = new InMemoryPayloadStore();

            // ── 3. Build the full pipeline ────────────────────────────────────
            // Interceptor order (producer side):
            //   -100: TenantProducerInterceptor   — stamps x-tenant-id
            //   -95:  SchemaRegistryProducer       — stamps x-schema-id
            //   -80:  CorrelationIdInterceptor     — stamps x-correlation-id
            //   -70:  TelemetryProducerInterceptor — records publish latency
            //   -60:  W3CTraceContextInterceptor   — stamps traceparent
            //    50:  ClaimCheckProducerInterceptor — offloads large payloads

            var pipeline = new StreamPipelineBuilder()
                .UseTenantIsolation(tenantRegistry)
                .UseSchemaRegistry(schemaRegistry)
                .UseCorrelationPropagator()
                .UseW3CTraceContextPropagator()
                .UseClaimCheck(payloadStore, thresholdBytes: 256_000)
                .UseTelemetryInstrumentation();

            var (producerChain, consumerChain) = pipeline.Build();

            await node.StartAsync();
            Console.WriteLine("Node started with 6 interceptors stacked.");

            // ── 4. Publish with tenant context ────────────────────────────────
            var envelope = new EventEnvelope<OrderPlaced>
            {
                EventType = "ecommerce.order.OrderPlaced",
                Topic     = "orders",
                PartitionKey = "customer-1",
                Payload   = new OrderPlaced("ORD-001", "customer-1", 99.95m, DateTime.UtcNow),
                Headers   = { [StreamHeaderNames.TenantId] = "acme-corp" }
            };

            var result = await coordinator.PublishAsync(envelope);
            Console.WriteLine($"Published through full interceptor chain: Success={result.Success}");

            // ── 5. Consume ────────────────────────────────────────────────────
            var subscription = new SubscriptionDescriptor
            {
                TopicName = "orders",
                DeliverySemantics = DeliverySemantics.AtLeastOnce,
                AckStrategy = AckStrategy.AfterHandler,
                GroupPolicy = new ConsumerGroupPolicy
                {
                    GroupId = "composition-demo",
                    MaxConcurrency = 1,
                    PreserveOrdering = true
                }
            };

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            try
            {
                await foreach (var received in coordinator.StreamAsync<OrderPlaced>(subscription, cancellationToken: cts.Token))
                {
                    Console.WriteLine($"  Received: {received.Envelope.Payload}");
                    Console.WriteLine($"    Tenant: {received.Envelope.Headers[StreamHeaderNames.TenantId]}");
                    Console.WriteLine($"    Correlation: {received.Envelope.Headers[StreamHeaderNames.CorrelationId]}");

                    await received.AckContext.AckAsync(cts.Token);
                }
            }
            catch (OperationCanceledException) { }

            await node.StopAsync();
        }
    }
}
