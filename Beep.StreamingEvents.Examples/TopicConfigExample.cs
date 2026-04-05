// ============================================================================
// Example: Topic Configuration from File
// ============================================================================
// Demonstrates loading a TopicDescriptor from a .properties config file
// and registering it with a running coordinator.
//
// Config file: topic-orders.properties
// ============================================================================

using System;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Examples
{
    public static class TopicConfigExample
    {
        public static async Task RunAsync()
        {
            // ── 1. Load topic descriptor from config ──────────────────────────
            var config = BeepStreamConfigFile.Load("topic-orders.properties");
            var topic = config.ToTopicDescriptor();

            Console.WriteLine("Topic loaded from config:");
            Console.WriteLine($"  Name:          {topic.TopicName}");
            Console.WriteLine($"  Domain:        {topic.Domain}");
            Console.WriteLine($"  Aggregate:     {topic.Aggregate}");
            Console.WriteLine($"  Event:         {topic.EventName}");
            Console.WriteLine($"  Resolved Name: {topic.ResolvedTopicName}");
            Console.WriteLine($"  Partitions:    {topic.PartitionCount}");
            Console.WriteLine($"  Replication:   {topic.ReplicationFactor}");
            Console.WriteLine($"  Retention:     {topic.RetentionPolicy}");
            Console.WriteLine($"  Owner:         {topic.OwnerService}");
            Console.WriteLine($"  Compacted:     {topic.IsCompacted}");
            Console.WriteLine($"  Compatibility: {topic.RequiredCompatibilityMode}");

            // ── 2. Create a node and register the topic ──────────────────────
            await using var node = BeepStreaming.CreateInMemory("topic-demo");
            var coordinator = ((BeepStreamingNode)node).Coordinator;
            await node.StartAsync();

            coordinator.RegisterTopic(topic);
            Console.WriteLine($"\nTopic '{topic.ResolvedTopicName}' registered on node '{node.NodeId}'");

            // ── 3. Export config back to file (round-trip) ────────────────────
            var exported = BeepStreamConfigFile.FromTopicDescriptor(topic);
            var outputPath = "topic-orders-exported.properties";
            exported.Save(outputPath);
            Console.WriteLine($"Config exported to: {outputPath}");

            await node.StopAsync();
        }
    }
}
