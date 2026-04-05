// ============================================================================
// Example: Reactive Event Stream
// ============================================================================
// Demonstrates the reactive operator chain: Where → Select → Buffer → Subscribe
// using IReactiveEventStream<T> — no Rx.NET dependency required.
//
// Key classes: IReactiveEventStream<T>, ReactiveStreamBridge,
//              EventStreamingCoordinator.AsReactive<T>(),
//              RxWindowPolicy, RxThrottlePolicy
// ============================================================================

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Examples
{
    public static class ReactiveStreamExample
    {
        public static async Task RunAsync()
        {
            // ── 1. Create and start node ──────────────────────────────────────
            await using var node = BeepStreaming.CreateFromConfig("single-node.properties");
            var coordinator = ((BeepStreamingNode)node).Coordinator;
            await node.StartAsync();

            // ── 2. Publish events ─────────────────────────────────────────────
            for (int i = 0; i < 40; i++)
            {
                await coordinator.PublishAsync(new EventEnvelope<OrderPlaced>
                {
                    EventType    = "ecommerce.order.OrderPlaced",
                    Topic        = "orders",
                    PartitionKey = $"customer-{i % 8}",
                    Payload      = new OrderPlaced($"ORD-{i:D4}", $"customer-{i % 8}", 10m + i * 3, DateTime.UtcNow)
                });
            }

            Console.WriteLine("Published 40 events.");

            // ── 3. Create a reactive stream from the coordinator ──────────────
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));

            IReactiveEventStream<ReceivedEvent<OrderPlaced>> reactiveStream =
                coordinator.AsReactive<OrderPlaced>("orders", "reactive-demo", cts.Token);

            // ── 4. Compose reactive operators ─────────────────────────────────
            // Chain: Where (high-value) → Select (extract total) → Buffer (5 items)

            var highValueTotals = reactiveStream
                .Where(evt => evt.Envelope.Payload.Total >= 50m)
                .Select(evt => evt.Envelope.Payload.Total);

            // Buffer into batches of 5
            var batches = highValueTotals
                .Buffer(RxWindowPolicy.Count(5));

            // ── 5. Subscribe and process batches ──────────────────────────────
            int batchCount = 0;
            await foreach (var batch in batches.ToAsyncEnumerable(cts.Token))
            {
                batchCount++;
                decimal sum = 0;
                foreach (var total in batch)
                    sum += total;

                Console.WriteLine($"  Batch {batchCount}: {batch.Count} orders, total=${sum:F2}");

                if (batchCount >= 3) break;  // Stop after 3 batches for demo
            }

            Console.WriteLine($"Processed {batchCount} batches via reactive stream.");

            await node.StopAsync();
        }
    }
}
