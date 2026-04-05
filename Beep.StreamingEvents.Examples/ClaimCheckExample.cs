// ============================================================================
// Example: Claim-Check Interceptor
// ============================================================================
// Demonstrates the claim-check pattern: large payloads are offloaded to an
// IPayloadStore, replaced with a claim ticket header, and retrieved
// transparently on the consumer side.
//
// Key classes: ClaimCheckProducerInterceptor, ClaimCheckConsumerInterceptor,
//              InMemoryPayloadStore, StreamPipelineBuilder, UseClaimCheck()
// ============================================================================

using System;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Examples
{
    // Payload that can exceed the claim-check threshold
    public record LargeDocument(string DocId, string Title, string Content);

    public static class ClaimCheckExample
    {
        public static async Task RunAsync()
        {
            // ── 1. Create node with in-memory storage ─────────────────────────
            await using var node = BeepStreaming.CreateFromConfig("single-node.properties");
            var coordinator = ((BeepStreamingNode)node).Coordinator;

            // ── 2. Configure claim-check via pipeline builder ─────────────────
            var payloadStore = new InMemoryPayloadStore();

            var pipeline = new StreamPipelineBuilder()
                .UseClaimCheck(payloadStore, thresholdBytes: 1024)  // 1 KB threshold for demo
                .UseCorrelationPropagator()
                .UseW3CTraceContextPropagator();

            // Build and attach interceptor chains to the coordinator
            var (producerChain, consumerChain) = pipeline.Build();
            // In production, the coordinator uses these chains automatically.

            await node.StartAsync();
            Console.WriteLine("Node started with claim-check pipeline.");

            // ── 3. Publish a large event — triggers claim-check offload ───────
            var largeContent = new string('X', 2048);  // 2 KB — exceeds threshold
            var envelope = new EventEnvelope<LargeDocument>
            {
                EventType = "docs.document.LargeDocument",
                Topic = "documents",
                PartitionKey = "doc-001",
                Payload = new LargeDocument("DOC-001", "Large Report", largeContent)
            };

            var result = await coordinator.PublishAsync(envelope);
            Console.WriteLine($"Published large document: Success={result.Success}");

            // ── 4. Publish a small event — passes through normally ────────────
            var smallEnvelope = new EventEnvelope<LargeDocument>
            {
                EventType = "docs.document.LargeDocument",
                Topic = "documents",
                PartitionKey = "doc-002",
                Payload = new LargeDocument("DOC-002", "Small Note", "Hello!")
            };

            await coordinator.PublishAsync(smallEnvelope);
            Console.WriteLine("Published small document — no claim-check applied.");

            // ── 5. Consume — claim-check is resolved transparently ────────────
            var subscription = new SubscriptionDescriptor
            {
                TopicName = "documents",
                DeliverySemantics = DeliverySemantics.AtLeastOnce,
                AckStrategy = AckStrategy.AfterHandler,
                GroupPolicy = new ConsumerGroupPolicy
                {
                    GroupId = "claimcheck-demo",
                    MaxConcurrency = 1,
                    PreserveOrdering = true
                }
            };

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            try
            {
                await foreach (var received in coordinator.StreamAsync<LargeDocument>(subscription, cancellationToken: cts.Token))
                {
                    var doc = received.Envelope.Payload;
                    Console.WriteLine($"  Received: {doc.DocId} — '{doc.Title}' ({doc.Content.Length} chars)");
                    await received.AckContext.AckAsync(cts.Token);
                }
            }
            catch (OperationCanceledException) { }

            await node.StopAsync();
        }
    }
}
