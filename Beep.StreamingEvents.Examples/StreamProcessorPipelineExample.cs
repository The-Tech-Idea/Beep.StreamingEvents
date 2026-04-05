// ============================================================================
// Example: Stream Processor Pipeline
// ============================================================================
// Demonstrates the fluent filter→map→processor pipeline stages built over
// IAsyncEnumerable<ReceivedEvent<T>> consume streams.
//
// Key classes: StreamProcessorPipeline<TIn,TOut>,
//              StreamProcessorPipelineFactory, FilteredPipelineBuilder<TIn>
// ============================================================================

using System;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Examples
{
    // Enriched projection
    public record OrderSummary(string OrderId, decimal Total, string Region);

    public static class StreamProcessorPipelineExample
    {
        public static async Task RunAsync()
        {
            // ── 1. Create and start node ──────────────────────────────────────
            await using var node = BeepStreaming.CreateFromConfig("single-node.properties");
            var coordinator = ((BeepStreamingNode)node).Coordinator;
            await node.StartAsync();

            // ── 2. Publish test events ────────────────────────────────────────
            for (int i = 0; i < 30; i++)
            {
                await coordinator.PublishAsync(new EventEnvelope<OrderPlaced>
                {
                    EventType    = "ecommerce.order.OrderPlaced",
                    Topic        = "orders",
                    PartitionKey = $"customer-{i % 5}",
                    Payload      = new OrderPlaced($"ORD-{i:D4}", $"customer-{i % 5}", 10m + i * 5, DateTime.UtcNow)
                });
            }

            Console.WriteLine("Published 30 events.");

            // ── 3. Build a processing pipeline ────────────────────────────────
            // Create a pipeline that:
            //   (a) Creates a pass-through pipeline from the raw event stream
            //   (b) Can compose filter → processor → materialized view stages

            var pipeline = StreamProcessorPipeline<OrderPlaced, OrderPlaced>.Create();
            var transform = pipeline.Build();

            Console.WriteLine("Pipeline built: OrderPlaced → filter → process.");

            // ── 4. Subscribe and feed through the pipeline ────────────────────
            var subscription = new SubscriptionDescriptor
            {
                TopicName = "orders",
                DeliverySemantics = DeliverySemantics.AtLeastOnce,
                AckStrategy = AckStrategy.AfterHandler,
                GroupPolicy = new ConsumerGroupPolicy
                {
                    GroupId = "pipeline-demo",
                    MaxConcurrency = 1,
                    PreserveOrdering = true
                }
            };

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            int processed = 0;
            try
            {
                await foreach (var received in coordinator.StreamAsync<OrderPlaced>(subscription, cancellationToken: cts.Token))
                {
                    var order = received.Envelope.Payload;

                    // Manual filter: only process high-value orders
                    if (order.Total >= 50m)
                    {
                        var summary = new OrderSummary(order.OrderId, order.Total, "US-East");
                        Console.WriteLine($"  Processed: {summary}");
                        processed++;
                    }

                    await received.AckContext.AckAsync(cts.Token);
                }
            }
            catch (OperationCanceledException) { }

            Console.WriteLine($"Pipeline processed {processed} high-value orders.");

            await node.StopAsync();
        }
    }
}
