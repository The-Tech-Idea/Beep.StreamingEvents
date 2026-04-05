// ============================================================================
// Beep Streaming — Federated Broker Adapter Example
// ============================================================================
// Demonstrates routing topics across multiple broker adapters using
// FederatedBrokerAdapter with a BrokerRoutingTable.
// Pair with: federated-broker.properties
//
// Use case: route high-throughput telemetry to in-memory, business events
// to gRPC (persistent), and audit logs to a separate compliance broker.

using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace Beep.StreamingEvents.Examples
{
    public static class FederatedBrokerExample
    {
        /// <summary>
        /// Creates a federated broker with two adapters (local + remote)
        /// and demonstrates topic-based routing with mirroring.
        /// </summary>
        public static async Task RunAsync(CancellationToken ct = default)
        {
            Console.WriteLine("=== Federated Broker Adapter Example ===\n");

            // ── 1. Create individual broker adapters ──────────────────────────
            var localAdapter = new InMemoryBrokerAdapter(channelCapacity: 5_000);
            var remoteAdapter = new InMemoryBrokerAdapter(channelCapacity: 5_000);
            // In production, remoteAdapter would be a GrpcStreamAdapter:
            // var remoteAdapter = new GrpcStreamAdapter(new Uri("https://broker.prod:5001"), pool);

            // ── 2. Build routing table ────────────────────────────────────────
            // Route by topic glob pattern:
            //   telemetry.*  → local   (fast in-memory for high-throughput)
            //   orders.*     → remote  (persistent for business events)
            //   audit.*      → remote  (compliance)
            //   *            → local   (default fallback)
            var routes = new[]
            {
                new BrokerRoute { TopicPattern = "telemetry.*", BrokerName = "local",  Priority = 1, Description = "High-throughput telemetry" },
                new BrokerRoute { TopicPattern = "orders.*",    BrokerName = "remote", Priority = 1, Description = "Business events" },
                new BrokerRoute { TopicPattern = "audit.*",     BrokerName = "remote", Priority = 1, Description = "Compliance logs" }
            };
            var routingTable = BrokerRoutingTable.Create(routes, defaultBrokerName: "local");

            // ── 3. Create federated adapter ───────────────────────────────────
            var adapters = new Dictionary<string, IBrokerAdapter>
            {
                ["local"] = localAdapter,
                ["remote"] = remoteAdapter
            };

            var federation = new FederatedBrokerAdapter(routingTable, adapters);
            Console.WriteLine($"  Broker type     : {federation.BrokerType}");
            Console.WriteLine($"  Adapters        : local (InMemory), remote (InMemory/gRPC)");
            Console.WriteLine($"  Routing rules   : telemetry.* → local, orders.* → remote, * → local\n");

            // ── 4. Connect all adapters ───────────────────────────────────────
            await federation.ConnectAsync(ct);
            Console.WriteLine("  All adapters connected.\n");

            // ── 5. Ensure topics on appropriate adapters ──────────────────────
            await federation.EnsureTopicAsync(new TopicDescriptor
            {
                TopicName = "telemetry.metrics",
                PartitionCount = 4
            }, ct);

            await federation.EnsureTopicAsync(new TopicDescriptor
            {
                TopicName = "orders.placed",
                PartitionCount = 3
            }, ct);

            await federation.EnsureTopicAsync(new TopicDescriptor
            {
                TopicName = "audit.access-log",
                PartitionCount = 1
            }, ct);

            Console.WriteLine("  Topics ensured on their routed adapters.");

            // ── 6. Subscribe on both adapters ─────────────────────────────────
            using var subCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var allReceived = new List<string>();

            // Subscribe to telemetry (routed to local)
            var telemetryTask = ConsumeAsync(federation, "telemetry.metrics", "monitor-svc", allReceived, subCts.Token);

            // Subscribe to orders (routed to remote)
            var ordersTask = ConsumeAsync(federation, "orders.placed", "fulfillment-svc", allReceived, subCts.Token);

            await Task.Delay(200, ct);

            // ── 7. Publish to different topics → routed to correct adapters ───
            Console.WriteLine("\n  Publishing events...");

            // Telemetry → local adapter
            for (int i = 0; i < 3; i++)
            {
                var payload = JsonSerializer.SerializeToUtf8Bytes(new { Metric = "cpu", Value = 45.5 + i });
                await federation.PublishAsync(new BrokerPublishRequest
                {
                    Topic = "telemetry.metrics",
                    EventId = $"metric-{i}",
                    PayloadBytes = payload,
                    ContentType = "application/json"
                }, ct);
                Console.WriteLine($"    [pub] telemetry.metrics/metric-{i} → local");
            }

            // Orders → remote adapter
            for (int i = 0; i < 3; i++)
            {
                var payload = JsonSerializer.SerializeToUtf8Bytes(new { OrderId = 1000 + i, Total = 99.99 });
                await federation.PublishAsync(new BrokerPublishRequest
                {
                    Topic = "orders.placed",
                    EventId = $"order-{i}",
                    PartitionKey = $"cust-{i}",
                    PayloadBytes = payload,
                    ContentType = "application/json"
                }, ct);
                Console.WriteLine($"    [pub] orders.placed/order-{i} → remote");
            }

            // ── 8. Topic mirroring (optional) ─────────────────────────────────
            Console.WriteLine("\n  Starting topic mirroring: orders.placed → local (for analytics)...");

            // Mirror orders from remote to local for analytics consumption
            var mirrorConfig = new TopicMirrorConfig
            {
                MirrorName = "orders-to-local-mirror",
                SourceBrokerName = "remote",
                TargetBrokerName = "local",
                TopicFilter = "orders.placed",
                ConsumerGroupId = "mirror-analytics-cg",
                PreservePartitionKey = true
            };

            await federation.StartMirrorAsync(mirrorConfig, ct);
            Console.WriteLine("  Mirror started.\n");

            // ── 9. Wait and verify ────────────────────────────────────────────
            await Task.Delay(1_500, ct);
            subCts.Cancel();
            try { await telemetryTask; } catch (OperationCanceledException) { }
            try { await ordersTask; } catch (OperationCanceledException) { }

            // Check topic exists on correct adapter
            Console.WriteLine($"  telemetry.metrics on local  : {await localAdapter.TopicExistsAsync("telemetry.metrics", ct)}");
            Console.WriteLine($"  orders.placed on remote     : {await remoteAdapter.TopicExistsAsync("orders.placed", ct)}");

            // ── 10. Cleanup ───────────────────────────────────────────────────
            await federation.StopMirrorAsync("orders-to-local-mirror", ct);
            await federation.DisconnectAsync(ct);
            localAdapter.Dispose();
            remoteAdapter.Dispose();

            Console.WriteLine($"\n  Total received : {allReceived.Count} messages");
            Console.WriteLine("=== Federated Broker Example Complete ===\n");
        }

        private static async Task ConsumeAsync(
            IBrokerAdapter broker, string topic, string group,
            List<string> sink, CancellationToken ct)
        {
            var request = new BrokerSubscribeRequest
            {
                Topic = topic,
                ConsumerGroupId = group,
                AutoCommit = true
            };

            await foreach (var msg in broker.SubscribeAsync(request, ct))
            {
                var body = Encoding.UTF8.GetString(msg.PayloadBytes);
                lock (sink) sink.Add(body);
                Console.WriteLine($"    [sub/{group}] {msg.Topic}/{msg.EventId}: {body}");
            }
        }
    }
}