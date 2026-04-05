// ============================================================================
// Example: Environment-Based Configuration Merging
// ============================================================================
// Demonstrates the Kafka-style pattern of layering config files:
//   base.properties → overridden by environment-specific config.
// This is how production clusters differ from dev without duplicating keys.
//
// Config files: base.properties, production.properties
// ============================================================================

using System;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Examples
{
    public static class ConfigMergingExample
    {
        public static async Task RunAsync()
        {
            // ── 1. Determine environment ──────────────────────────────────────
            var env = Environment.GetEnvironmentVariable("BEEP_ENV") ?? "production";
            Console.WriteLine($"Environment: {env}");

            // ── 2. Load and merge configs ─────────────────────────────────────
            var baseConfig = BeepStreamConfigFile.Load("base.properties");
            var envConfig = BeepStreamConfigFile.Load($"{env}.properties");
            var merged = BeepStreamConfigFile.MergeAll(baseConfig, envConfig);

            // ── 3. Inspect merged values ──────────────────────────────────────
            Console.WriteLine("\n--- Merged Configuration ---");
            foreach (var kv in merged.Properties)
            {
                Console.WriteLine($"  {kv.Key} = {kv.Value}");
            }

            // ── 4. Show which values came from override ──────────────────────
            Console.WriteLine("\n--- Override Analysis ---");
            CompareKey(baseConfig, merged, "cluster.id");
            CompareKey(baseConfig, merged, "cluster.min.nodes");
            CompareKey(baseConfig, merged, "replication.factor");
            CompareKey(baseConfig, merged, "replication.min.insync.replicas");
            CompareKey(baseConfig, merged, "replication.acks");
            CompareKey(baseConfig, merged, "cluster.health.check.interval");

            // ── 5. Create cluster from merged config ──────────────────────────
            var clusterConfig = merged.ToClusterConfig();
            Console.WriteLine($"\n--- Cluster Config Summary ---");
            Console.WriteLine($"  Cluster ID:       {clusterConfig.ClusterId}");
            Console.WriteLine($"  Min Nodes:        {clusterConfig.MinNodes}");
            Console.WriteLine($"  Repl. Factor:     {clusterConfig.Replication.ReplicationFactor}");
            Console.WriteLine($"  Min ISR:          {clusterConfig.Replication.MinInSyncReplicas}");
            Console.WriteLine($"  Acks:             {clusterConfig.Replication.DefaultAcks}");
            Console.WriteLine($"  Assignment:       {clusterConfig.DefaultAssignmentStrategy}");
            Console.WriteLine($"  Nodes:            {clusterConfig.InitialNodes.Count}");

            foreach (var node in clusterConfig.InitialNodes)
            {
                Console.WriteLine($"    {node.NodeId} ({node.Role}) — " +
                                  $"partitions={node.DefaultPartitionCount}, " +
                                  $"capacity={node.ChannelCapacity}");
            }

            // ── 6. (Optional) Create and start the cluster ───────────────────
            await using var cluster = BeepStreaming.CreateClusterFromConfig(merged);
            await cluster.StartAsync();
            Console.WriteLine($"\nCluster '{cluster.ClusterId}' started with {cluster.Nodes.Count} nodes");

            await cluster.StopAsync();
            Console.WriteLine("Done.");
        }

        private static void CompareKey(BeepStreamConfigFile baseConfig, BeepStreamConfigFile merged, string key)
        {
            var baseVal = baseConfig.GetString(key, "(not set)");
            var mergedVal = merged.GetString(key, "(not set)");
            var overridden = !string.Equals(baseVal, mergedVal, StringComparison.Ordinal);
            Console.WriteLine($"  {key}: {mergedVal}" +
                              (overridden ? $"  (overridden from '{baseVal}')" : ""));
        }
    }
}
