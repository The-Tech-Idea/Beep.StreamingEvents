// ============================================================================
// Example: Geo-Replication — Active-Active, Conflict Resolution, Failover
// ============================================================================
// Demonstrates multi-region replication with ClusterRegistry, GeoReplicationManager,
// ReplicationMonitor, and automatic failover via ClusterFailoverManager.
//
// Key classes: GeoReplicationManager, ClusterRegistry, ReplicationMonitor,
//              ClusterFailoverManager, ReplicationPolicyConfig, ClusterEndpoint
//
// Config file: geo-replication.properties
// ============================================================================

using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.GeoReplication;

namespace TheTechIdea.Beep.StreamandEvents.Examples
{
    public static class GeoReplicationExample
    {
        public static async Task RunAsync()
        {
            Console.WriteLine("=== Geo-Replication Example ===\n");

            using var loggerFactory = LoggerFactory.Create(b => b.AddConsole().SetMinimumLevel(LogLevel.Warning));
            var registryLogger = loggerFactory.CreateLogger<ClusterRegistry>();
            var geoLogger = loggerFactory.CreateLogger<GeoReplicationManager>();
            var failoverLogger = loggerFactory.CreateLogger<ClusterFailoverManager>();

            // ── 1. Set up cluster registry ────────────────────────────────────
            Console.WriteLine("--- Cluster Registry ---");
            var localClusterId = "us-east-1";
            await using var registry = new ClusterRegistry(
                localClusterId, registryLogger,
                heartbeatInterval: TimeSpan.FromSeconds(10),
                unhealthyThreshold: 3);

            // Register clusters
            registry.Register(new ClusterEndpoint
            {
                ClusterId = "us-east-1",
                Endpoint = "https://us-east.beep.example.com:9092",
                Region = "us-east",
                Role = ClusterRole.Peer,
                AuthToken = "token-east"
            });

            registry.Register(new ClusterEndpoint
            {
                ClusterId = "eu-west-1",
                Endpoint = "https://eu-west.beep.example.com:9092",
                Region = "eu-west",
                Role = ClusterRole.Peer,
                AuthToken = "token-west"
            });

            registry.Register(new ClusterEndpoint
            {
                ClusterId = "ap-south-1",
                Endpoint = "https://ap-south.beep.example.com:9092",
                Region = "ap-south",
                Role = ClusterRole.Mirror,
                AuthToken = "token-south"
            });

            Console.WriteLine($"  Local cluster: {registry.LocalClusterId}");
            Console.WriteLine($"  Registered clusters: {registry.GetAll().Count}\n");

            // Subscribe to health events
            registry.HealthChanged += (s, e) =>
                Console.WriteLine($"  [Health] {e.ClusterId}: {e.PreviousState} → {e.NewState}");

            registry.ClusterUnreachable += (s, e) =>
                Console.WriteLine($"  [Unreachable] {e.ClusterId} after {e.ConsecutiveFailures} failures");

            // ── 2. Create replication monitor ─────────────────────────────────
            Console.WriteLine("--- Replication Monitor ---");
            var monitor = new ReplicationMonitor();

            // Simulate some replication metrics
            monitor.RecordBatch("orders-to-eu", successCount: 100, failCount: 0, bytesReplicated: 25600);
            monitor.RecordBatch("orders-to-eu", successCount: 50, failCount: 0, bytesReplicated: 12800);
            monitor.RecordError("orders-to-ap");
            monitor.RecordSkipped("orders-to-ap");
            monitor.RecordSkipped("orders-to-ap");
            monitor.RecordSkipped("orders-to-ap");

            var snapshot = monitor.GetSnapshot("orders-to-eu");
            if (snapshot != null)
            {
                Console.WriteLine($"  orders-to-eu: {snapshot.MessagesReplicated} msgs, " +
                                  $"{snapshot.BytesReplicated} bytes, " +
                                  $"{snapshot.ThroughputPerSecond:F0} msg/s");
            }

            var apSnapshot = monitor.GetSnapshot("orders-to-ap");
            if (apSnapshot != null)
            {
                Console.WriteLine($"  orders-to-ap: {apSnapshot.Errors} errors, " +
                                  $"{apSnapshot.Skipped} skipped\n");
            }

            // ── 3. Create GeoReplicationManager ──────────────────────────────
            Console.WriteLine("--- Geo-Replication Manager ---");
            await using var geoManager = new GeoReplicationManager(
                registry, monitor, geoLogger, localClusterId,
                brokerFactory: clusterId => null /* no live brokers in demo */);

            // Define active-active replication policy
            var activeActivePolicy = new ReplicationPolicyConfig
            {
                PolicyName = "orders-to-eu",
                SourceClusterId = "us-east-1",
                TargetClusterId = "eu-west-1",
                Mode = ReplicationMode.ActiveActive,
                Topics = { "orders", "payments" },
                ConflictStrategy = ConflictResolution.LastWriterWins,
                SyncInterval = TimeSpan.FromSeconds(1),
                MaxBatchSize = 1000,
                IsActive = true
            };
            geoManager.AddPolicy(activeActivePolicy);

            // Define selective replication policy (mirror)
            var mirrorPolicy = new ReplicationPolicyConfig
            {
                PolicyName = "orders-to-ap",
                SourceClusterId = "us-east-1",
                TargetClusterId = "ap-south-1",
                Mode = ReplicationMode.Selective,
                Topics = { "orders" },
                ExcludeTopics = { "orders.dlq" },
                ConflictStrategy = ConflictResolution.OriginClusterWins,
                SyncInterval = TimeSpan.FromSeconds(5),
                IsActive = true
            };
            geoManager.AddPolicy(mirrorPolicy);

            Console.WriteLine($"  Policies: {geoManager.GetPolicies().Count}");
            foreach (var policy in geoManager.GetPolicies())
            {
                Console.WriteLine($"    {policy.PolicyName}: {policy.SourceClusterId} → {policy.TargetClusterId}, " +
                                  $"Mode={policy.Mode}, Conflict={policy.ConflictStrategy}");
            }

            // ── 4. Conflict resolvers ─────────────────────────────────────────
            Console.WriteLine("\n--- Conflict Resolvers ---");
            var lwwResolver = ConflictResolvers.LastWriterWins;
            Console.WriteLine($"  LastWriterWins resolver: {lwwResolver.GetType().Name}");

            var originResolver = ConflictResolvers.OriginClusterWins("us-east-1");
            Console.WriteLine($"  OriginClusterWins resolver configured for primary: us-east-1");

            // Custom resolver
            geoManager.CustomResolver = ConflictResolvers.LastWriterWins;
            Console.WriteLine($"  Custom resolver assigned to GeoReplicationManager\n");

            // ── 5. Automatic failover ─────────────────────────────────────────
            Console.WriteLine("--- Cluster Failover Manager ---");
            await using var failoverManager = new ClusterFailoverManager(
                registry, geoManager, failoverLogger);

            failoverManager.FailoverOccurred += (s, e) =>
                Console.WriteLine($"  [Failover] {e.OldPrimaryClusterId} → {e.NewPrimaryClusterId}");

            failoverManager.EnableAutoFailover();
            Console.WriteLine("  Auto-failover enabled (timeout: 30s)");

            // Manually trigger failover (demo)
            Console.WriteLine("  Triggering manual failover for orders-to-eu...");
            var failoverOk = await failoverManager.TriggerFailoverAsync("orders-to-eu", CancellationToken.None);
            Console.WriteLine($"  Failover result: {failoverOk}");

            failoverManager.DisableAutoFailover();
            Console.WriteLine("  Auto-failover disabled.\n");

            // ── 6. Policy lifecycle ───────────────────────────────────────────
            Console.WriteLine("--- Policy Lifecycle ---");
            Console.WriteLine($"  orders-to-eu running: {geoManager.IsPolicyRunning("orders-to-eu")}");

            geoManager.PausePolicy("orders-to-eu");
            Console.WriteLine("  Paused orders-to-eu");

            geoManager.ResumePolicy("orders-to-eu");
            Console.WriteLine("  Resumed orders-to-eu");

            geoManager.RemovePolicy("orders-to-ap");
            Console.WriteLine($"  Removed orders-to-ap, remaining: {geoManager.GetPolicies().Count}");

            Console.WriteLine("\n=== Geo-Replication Example Complete ===");
        }
    }
}
