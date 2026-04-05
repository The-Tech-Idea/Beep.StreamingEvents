// ============================================================================
// Example: Dynamic Node Management
// ============================================================================
// Demonstrates adding and removing nodes from a running cluster at runtime,
// monitoring topology changes, and observing automatic rebalancing.
//
// Config files: cluster.properties, single-node.properties (for new node)
// ============================================================================

using System;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Examples
{
    public static class DynamicNodeExample
    {
        public static async Task RunAsync()
        {
            // ── 1. Create and start a cluster ─────────────────────────────────
            await using var cluster = BeepStreaming.CreateClusterFromConfig("cluster.properties");

            // Listen for topology changes
            cluster.TopologyChanged += (sender, args) =>
            {
                var added = args.AddedNodeIds.Count > 0
                    ? $"Added=[{string.Join(",", args.AddedNodeIds)}]" : "";
                var removed = args.RemovedNodeIds.Count > 0
                    ? $"Removed=[{string.Join(",", args.RemovedNodeIds)}]" : "";
                Console.WriteLine($"  [TOPOLOGY] {args.Reason}: {added}{removed}");
            };

            await cluster.StartAsync();
            Console.WriteLine($"Cluster '{cluster.ClusterId}' started with {cluster.Nodes.Count} nodes\n");

            PrintClusterState(cluster);

            // ── 2. Add a new node from config ─────────────────────────────────
            Console.WriteLine("\n--- Adding new node ---");
            var newNodeConfig = new BeepStreamNodeConfig
            {
                NodeId = "node-delta",
                Role = NodeRole.Broker,
                DefaultPartitionCount = 4,
                ChannelCapacity = 10000
            };

            var newNode = await cluster.AddNodeAsync(newNodeConfig);
            Console.WriteLine($"Added node: {newNode.NodeId} (Status: {newNode.Status})");
            PrintClusterState(cluster);

            // ── 3. Publish some events to see routing ─────────────────────────
            Console.WriteLine("\n--- Publishing events ---");
            for (int i = 0; i < 5; i++)
            {
                var result = await cluster.PublishAsync(new EventEnvelope<string>
                {
                    EventType = "test.event",
                    Topic = "test-topic",
                    PartitionKey = $"key-{i}",
                    Payload = $"Message {i}"
                });
                Console.WriteLine($"  Published message {i}: Success={result.Success}");
            }

            // ── 4. Remove a node ──────────────────────────────────────────────
            Console.WriteLine("\n--- Removing node-beta ---");
            await cluster.RemoveNodeAsync("node-beta");
            Console.WriteLine("node-beta removed. Rebalance completed.");
            PrintClusterState(cluster);

            // ── 5. Force manual rebalance ─────────────────────────────────────
            Console.WriteLine("\n--- Forcing manual rebalance ---");
            await cluster.RebalanceAsync();
            Console.WriteLine("Manual rebalance completed.");
            PrintClusterState(cluster);

            // ── 6. Check metadata ─────────────────────────────────────────────
            Console.WriteLine("\n--- Cluster Metadata ---");
            var metadata = cluster.GetMetadata();
            Console.WriteLine($"  Controller:  {metadata.ControllerNodeId}");
            Console.WriteLine($"  Assignments: {metadata.Assignments.Count}");
            Console.WriteLine($"  Version:     {metadata.MetadataVersion}");
            foreach (var a in metadata.Assignments)
            {
                Console.WriteLine($"  {a.Topic}[{a.Partition}] → leader={a.LeaderNodeId}");
            }

            // ── 7. Shutdown ───────────────────────────────────────────────────
            await cluster.StopAsync();
            Console.WriteLine("\nCluster stopped.");
        }

        private static void PrintClusterState(IBeepStreamCluster cluster)
        {
            Console.WriteLine($"\nCluster: {cluster.ClusterId} ({cluster.Status})");
            Console.WriteLine($"  Nodes ({cluster.Nodes.Count}):");
            foreach (var node in cluster.Nodes)
            {
                var health = node.GetHealth();
                Console.WriteLine($"    {node.NodeId}: {node.Role} | {node.Status} | " +
                                  $"Uptime={health.Uptime:hh\\:mm\\:ss}");
            }
        }
    }
}
