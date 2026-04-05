// ============================================================================
// Example: Compacted Topic Reader
// ============================================================================
// Demonstrates CompactedTopicReader: builds a KV snapshot from a log-compacted
// topic, keeping only the latest value per key.
//
// Key classes: CompactedTopicReader<TKey, TValue>
// ============================================================================

using System;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Examples
{
    public record CompactedUserProfile(string UserId, string Name, string Email);

    public static class CompactedTopicExample
    {
        public static async Task RunAsync()
        {
            // ── 1. Create and start node ──────────────────────────────────────
            await using var node = BeepStreaming.CreateFromConfig("single-node.properties");
            var coordinator = ((BeepStreamingNode)node).Coordinator;
            await node.StartAsync();

            // ── 2. Publish user profile events (some are updates) ─────────────
            // First version
            await PublishProfile(coordinator, "user-1", "Alice", "alice@example.com");
            await PublishProfile(coordinator, "user-2", "Bob",   "bob@example.com");
            await PublishProfile(coordinator, "user-3", "Carol", "carol@example.com");

            // Updates — compacted reader should keep only latest per key
            await PublishProfile(coordinator, "user-1", "Alice Smith", "alice.smith@example.com");
            await PublishProfile(coordinator, "user-2", "Bob Jones",   "bob.jones@example.com");

            Console.WriteLine("Published 5 profile events (3 initial + 2 updates).");

            // ── 3. Read via subscription (simulating compacted read) ──────────
            // In a true compacted topic, the storage provider would maintain
            // only the latest value per key during compaction sweeps.
            // Here we demonstrate the read pattern.

            var subscription = new SubscriptionDescriptor
            {
                TopicName         = "user-profiles",
                DeliverySemantics = DeliverySemantics.AtLeastOnce,
                AckStrategy       = AckStrategy.AfterHandler,
                GroupPolicy = new ConsumerGroupPolicy
                {
                    GroupId          = "compacted-demo",
                    MaxConcurrency   = 1,
                    PreserveOrdering = true
                }
            };

            // Build a local KV snapshot
            var snapshot = new System.Collections.Generic.Dictionary<string, CompactedUserProfile>();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            try
            {
                await foreach (var received in coordinator.StreamAsync<CompactedUserProfile>(subscription, cancellationToken: cts.Token))
                {
                    var profile = received.Envelope.Payload;
                    snapshot[profile.UserId] = profile;  // Latest wins
                    await received.AckContext.AckAsync(cts.Token);
                }
            }
            catch (OperationCanceledException) { }

            Console.WriteLine($"Compacted snapshot has {snapshot.Count} entries:");
            foreach (var (key, profile) in snapshot)
                Console.WriteLine($"  {key}: {profile.Name} <{profile.Email}>");

            await node.StopAsync();
        }

        private static Task PublishProfile(EventStreamingCoordinator coordinator,
            string userId, string name, string email)
        {
            return coordinator.PublishAsync(new EventEnvelope<CompactedUserProfile>
            {
                EventType    = "users.profile.UserProfile",
                Topic        = "user-profiles",
                PartitionKey = userId,
                Payload      = new CompactedUserProfile(userId, name, email)
            });
        }
    }
}
