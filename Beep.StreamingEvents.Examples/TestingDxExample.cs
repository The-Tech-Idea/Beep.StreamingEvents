// ============================================================================
// Example: Testing & DX — BeepTestKit, ChaosEngine, BenchmarkSuite
// ============================================================================
// Demonstrates the in-process testing harness (BeepTestKit with MockBroker),
// chaos engineering (latency injection, publish failures, partitions), and
// throughput/latency benchmarking.
//
// Key classes: BeepTestKit, MockBroker, ChaosEngine, BenchmarkSuite,
//              ChaosReport, BenchmarkResult
// ============================================================================

using System;
using System.Linq;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Testing;

namespace TheTechIdea.Beep.StreamandEvents.Examples
{
    public static class TestingDxExample
    {
        public static async Task RunAsync()
        {
            Console.WriteLine("=== Testing & DX Example ===\n");

            // ── 1. BeepTestKit — in-process test harness ──────────────────────
            Console.WriteLine("--- BeepTestKit ---");
            await using var testKit = BeepTestKit.Create("test-instance-1");

            Console.WriteLine($"  Node type: {testKit.Node.GetType().Name}");
            Console.WriteLine($"  MockBroker type: {testKit.MockBroker.BrokerType}\n");

            // Produce test messages
            Console.WriteLine("--- Produce Test Messages ---");
            for (int i = 0; i < 5; i++)
            {
                await testKit.ProduceAsync("orders", new
                {
                    OrderId = $"ORD-{i + 1:D4}",
                    Total = 50.0 + i * 25.0
                }, partitionKey: $"customer-{i % 3}");
            }
            Console.WriteLine("  Produced 5 order messages\n");

            // Consume and assert
            Console.WriteLine("--- Consume & Assert ---");
            var messages = await testKit.ConsumeAsync("orders",
                count: 5,
                timeout: TimeSpan.FromSeconds(5));
            Console.WriteLine($"  Consumed {messages.Count} messages");

            // Assert topic count
            await testKit.AssertTopicCountAsync("orders", expectedCount: 5);
            Console.WriteLine("  Topic count assertion passed");

            // Assert individual message
            await testKit.AssertMessageAsync("orders", 0, msg =>
            {
                Console.WriteLine($"  Message 0: EventId={msg.EventId}, Offset={msg.Offset}, " +
                                  $"Size={msg.PayloadBytes?.Length ?? 0} bytes");
            });

            // Assert DLQ empty
            await testKit.AssertDlqEmptyAsync("orders");
            Console.WriteLine("  DLQ empty assertion passed\n");

            // Wait for condition
            await testKit.WaitForConditionAsync(
                () => Task.FromResult(testKit.MockBroker.PublishCount("orders") >= 5),
                timeout: TimeSpan.FromSeconds(5),
                description: "orders topic contains at least five messages");
            Console.WriteLine("  WaitForConditionAsync observed 5+ messages\n");

            // ── 2. MockBroker features ────────────────────────────────────────
            Console.WriteLine("--- MockBroker ---");
            var mockBroker = testKit.MockBroker;

            // Verify published counts
            Console.WriteLine($"  Published to 'orders': {mockBroker.PublishCount("orders")}");

            // Get published messages for inspection
            var published = mockBroker.GetPublished("orders");
            foreach (var msg in published.Take(3))
            {
                Console.WriteLine($"    EventId={msg.EventId}, Offset={msg.Offset}, Size={msg.PayloadBytes?.Length ?? 0}");
            }

            // Inject delays
            mockBroker.WithPublishDelay(TimeSpan.FromMilliseconds(50));
            Console.WriteLine("\n  Injected 50ms publish delay");

            // Inject failures
            mockBroker.WithPublishFailure("failing-topic",
                new InvalidOperationException("Simulated broker failure"));
            Console.WriteLine("  Injected publish failure for 'failing-topic'");

            // Reset
            mockBroker.Reset();
            Console.WriteLine("  MockBroker reset\n");

            // ── 3. ChaosEngine ────────────────────────────────────────────────
            Console.WriteLine("--- ChaosEngine ---");
            await using var chaos = new ChaosEngine(mockBroker);

            // Inject latency
            chaos.InjectLatency(
                min: TimeSpan.FromMilliseconds(10),
                max: TimeSpan.FromMilliseconds(100));
            Console.WriteLine("  Injected latency: 10-100ms");

            // Inject publish failure for specific topic
            chaos.InjectPublishFailure("payments",
                new TimeoutException("Network partition"));
            Console.WriteLine("  Injected publish failure for 'payments'");

            // Inject partition (network isolation)
            chaos.InjectPartition(TimeSpan.FromSeconds(5));
            Console.WriteLine("  Injected 5s network partition");

            // Do some work under chaos
            Console.WriteLine("\n  Producing under chaos conditions...");
            try
            {
                await testKit.ProduceAsync("payments", new { Id = "PAY-001" }, "payment-1");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"    Chaos hit: {ex.GetType().Name}: {ex.Message}");
            }

            for (int i = 0; i < 2; i++)
            {
                await testKit.ProduceAsync("orders", new { Id = i }, $"key-{i}");
            }

            // Get chaos report
            var report = chaos.GetReport();
            Console.WriteLine($"\n  Chaos Report:");
            Console.WriteLine($"    Total events:    {report.TotalEvents}");
            Console.WriteLine($"    Failure events:  {report.FailureEvents}");
            Console.WriteLine($"    Partition events: {report.PartitionEvents}");
            Console.WriteLine($"    Active rules:    {report.Rules.Count}");

            foreach (var evt in report.Events.Take(5))
            {
                Console.WriteLine($"    [{evt.OccurredAt:HH:mm:ss.fff}] {evt.Kind}: {evt.Detail}");
            }

            // Heal all chaos
            chaos.Heal();
            Console.WriteLine("\n  Chaos healed — all injections removed\n");

            // ── 4. BenchmarkSuite ─────────────────────────────────────────────
            Console.WriteLine("--- BenchmarkSuite ---");
            var bench = new BenchmarkSuite();

            // Publish throughput
            Console.WriteLine("  Running publish throughput benchmark...");
            var pubResult = await bench.MeasurePublishThroughputAsync(
                mockBroker, "bench-topic", messageCount: 1000, payloadSizeBytes: 256);
            PrintBenchmarkResult(pubResult);

            // End-to-end latency
            Console.WriteLine("\n  Running end-to-end latency benchmark...");
            var e2eResult = await bench.MeasureEndToEndLatencyAsync(
                mockBroker, "bench-topic", messageCount: 100, payloadSizeBytes: 256);
            PrintBenchmarkResult(e2eResult);

            // Consume throughput
            Console.WriteLine("\n  Running consume throughput benchmark...");
            var consumeResult = await bench.MeasureConsumeThroughputAsync(
                mockBroker, "bench-topic", messageCount: 1000);
            PrintBenchmarkResult(consumeResult);

            Console.WriteLine("\n=== Testing & DX Example Complete ===");
        }

        private static void PrintBenchmarkResult(BenchmarkResult result)
        {
            Console.WriteLine($"    {result.Name}:");
            Console.WriteLine($"      Messages:  {result.MessageCount}");
            Console.WriteLine($"      Elapsed:   {result.ElapsedMs:F0}ms");
            Console.WriteLine($"      Throughput: {result.MessagesPerSecond:F0} msg/s");
            Console.WriteLine($"      Avg:       {result.AvgLatencyMs:F2}ms");
            Console.WriteLine($"      P50:       {result.P50LatencyMs:F2}ms");
            Console.WriteLine($"      P95:       {result.P95LatencyMs:F2}ms");
            Console.WriteLine($"      P99:       {result.P99LatencyMs:F2}ms");
        }
    }
}
