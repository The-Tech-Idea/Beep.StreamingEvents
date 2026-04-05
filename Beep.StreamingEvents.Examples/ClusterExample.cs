// ============================================================================
// Example: Multi-Node Cluster from Config
// ============================================================================
// Demonstrates creating a 3-node cluster from a .properties config file,
// publishing events through the cluster router, and consuming them.
// The cluster handles partition assignment and replication automatically.
//
// Config file: cluster.properties
// ============================================================================

using System;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Examples
{
    public record InventoryReserved(string OrderId, string Sku, int Quantity);

    public static class ClusterExample
    {
        public static async Task RunAsync()
        {
            // ── 1. Create cluster from config file ────────────────────────────
            await using var cluster = BeepStreaming.CreateClusterFromConfig("cluster.properties");

            Console.WriteLine($"Cluster '{cluster.ClusterId}' created with {cluster.Nodes.Count} nodes");

            // ── 2. Start the cluster ──────────────────────────────────────────
            await cluster.StartAsync();
            Console.WriteLine($"Cluster status: {cluster.Status}");

            // List all nodes
            foreach (var node in cluster.Nodes)
            {
                Console.WriteLine($"  Node: {node.NodeId} | Role: {node.Role} | Status: {node.Status}");
            }

            // ── 3. Publish through the cluster router ─────────────────────────
            for (int i = 0; i < 10; i++)
            {
                var envelope = new EventEnvelope<InventoryReserved>
                {
                    EventType = "warehouse.inventory.InventoryReserved",
                    Topic = "inventory-events",
                    PartitionKey = $"SKU-{i % 3:D3}",
                    Payload = new InventoryReserved($"ORD-{i:D4}", $"SKU-{i % 3:D3}", i + 1)
                };

                var result = await cluster.PublishAsync(envelope);
                Console.WriteLine($"  Published event {i}: Success={result.Success}");
            }

            // ── 4. Consume through the cluster ───────────────────────────────
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var retryPolicy = new StreamRetryPolicy
            {
                MaxAttempts = 3,
                BaseDelay = TimeSpan.FromSeconds(1),
                BackoffMode = BackoffMode.Exponential
            };

            try
            {
                await foreach (var received in cluster.ConsumeAsync<InventoryReserved>(
                    "inventory-events",
                    "warehouse-consumer",
                    retryPolicy,
                    cts.Token))
                {
                    var inv = received.Envelope.Payload;
                    Console.WriteLine($"  Consumed: OrderId={inv.OrderId}, " +
                                      $"SKU={inv.Sku}, Qty={inv.Quantity}");

                    // Acknowledge
                    if (received.AckContext != null)
                        await received.AckContext.AckAsync(cts.Token);
                }
            }
            catch (OperationCanceledException)
            {
                Console.WriteLine("Consume loop ended (timeout).");
            }

            // ── 5. Check health ───────────────────────────────────────────────
            var health = cluster.GetHealth();
            Console.WriteLine($"\nCluster health: {health.Status} — " +
                              $"{health.HealthyNodes}/{health.TotalNodes} healthy");
            foreach (var snap in health.NodeSnapshots)
            {
                Console.WriteLine($"  {snap.NodeId}: {snap.Status} (uptime: {snap.Uptime})");
            }

            // ── 6. Graceful shutdown ──────────────────────────────────────────
            await cluster.StopAsync();
            Console.WriteLine("Cluster stopped.");
        }
    }
}
