// ============================================================================
// Example: Key-Value Store — Put, Get, Revisions, Watch, Purge
// ============================================================================
// Demonstrates the IBeepKeyValueStore<TValue> API for NATS JetStream-style
// key-value buckets with revision history, watchers, and TTL.
//
// Key classes: BeepKeyValueStore<TValue>, IBeepKeyValueStore<TValue>,
//              KvEntry<TValue>, KvBucketConfig, KvBucketStatus
//
// Config file: kv-store.properties
// ============================================================================

using System;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.KeyValue;

namespace TheTechIdea.Beep.StreamandEvents.Examples
{
    // Domain model
    public sealed class UserProfile
    {
        public string UserId { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Tier { get; set; } = "free";
    }

    public static class KeyValueStoreExample
    {
        public static async Task RunAsync(EventStreamingCoordinator coordinator)
        {
            Console.WriteLine("=== Key-Value Store Example ===\n");

            // ── 1. Create KV bucket ──────────────────────────────────────────
            Console.WriteLine("--- Create Bucket ---");
            var bucketConfig = new KvBucketConfig
            {
                BucketName = "user-profiles",
                MaxHistoryPerKey = 5,
                TTL = TimeSpan.FromHours(24),
                MaxKeys = 10000
            };

            await using var kvStore = new BeepKeyValueStore<UserProfile>(
                coordinator.Broker, coordinator.Serializer, bucketConfig);

            Console.WriteLine($"  Bucket: {kvStore.BucketName}");
            Console.WriteLine($"  MaxHistory: {bucketConfig.MaxHistoryPerKey}");
            Console.WriteLine($"  TTL: {bucketConfig.TTL}\n");

            // ── 2. Put entries ────────────────────────────────────────────────
            Console.WriteLine("--- Put Entries ---");
            var entry1 = await kvStore.PutAsync("user-42", new UserProfile
            {
                UserId = "user-42",
                DisplayName = "Alice",
                Email = "alice@example.com",
                Tier = "pro"
            });
            Console.WriteLine($"  Put user-42: revision={entry1.Revision}, created={entry1.Created}");

            var entry2 = await kvStore.PutAsync("user-99", new UserProfile
            {
                UserId = "user-99",
                DisplayName = "Bob",
                Email = "bob@example.com",
                Tier = "free"
            });
            Console.WriteLine($"  Put user-99: revision={entry2.Revision}\n");

            // ── 3. Get entry ─────────────────────────────────────────────────
            Console.WriteLine("--- Get Entry ---");
            var fetched = await kvStore.GetAsync("user-42");
            Console.WriteLine($"  user-42: {fetched.Value.DisplayName} ({fetched.Value.Email}), " +
                              $"revision={fetched.Revision}, op={fetched.Operation}\n");

            // ── 4. Update (creates new revision) ─────────────────────────────
            Console.WriteLine("--- Update Entry ---");
            var updated = await kvStore.PutAsync("user-42", new UserProfile
            {
                UserId = "user-42",
                DisplayName = "Alice Smith",
                Email = "alice.smith@example.com",
                Tier = "enterprise"
            });
            Console.WriteLine($"  Updated user-42: revision={updated.Revision}\n");

            // ── 5. Revision history ──────────────────────────────────────────
            Console.WriteLine("--- Revision History ---");
            var history = await kvStore.HistoryAsync("user-42");
            foreach (var rev in history)
            {
                Console.WriteLine($"  Revision {rev.Revision}: {rev.Value.DisplayName} " +
                                  $"({rev.Value.Tier}), op={rev.Operation}, at={rev.Created}");
            }
            Console.WriteLine();

            // ── 6. List all keys ─────────────────────────────────────────────
            Console.WriteLine("--- List Keys ---");
            var keys = await kvStore.KeysAsync();
            Console.WriteLine($"  Keys: {string.Join(", ", keys)}\n");

            // ── 7. Watch for changes (background) ────────────────────────────
            Console.WriteLine("--- Watch (5s window) ---");
            using var watchCts = new CancellationTokenSource(TimeSpan.FromSeconds(2));

            // Start watch in background
            var watchTask = Task.Run(async () =>
            {
                try
                {
                    await foreach (var change in kvStore.WatchAsync(ct: watchCts.Token))
                    {
                        Console.WriteLine($"  [Watch] Key={change.Key}, Op={change.Operation}, " +
                                          $"Rev={change.Revision}");
                    }
                }
                catch (OperationCanceledException) { }
            });

            // Trigger a change for the watcher to see
            await kvStore.PutAsync("user-99", new UserProfile
            {
                UserId = "user-99",
                DisplayName = "Bob Updated",
                Email = "bob@example.com",
                Tier = "pro"
            });

            await watchTask;
            Console.WriteLine();

            // ── 8. Bucket status ─────────────────────────────────────────────
            Console.WriteLine("--- Bucket Status ---");
            var status = await kvStore.StatusAsync();
            Console.WriteLine($"  Bucket: {status.BucketName}");
            Console.WriteLine($"  Keys: {status.KeyCount}");
            Console.WriteLine($"  Total revisions: {status.TotalRevisions}");
            Console.WriteLine($"  Size: {status.SizeBytes} bytes\n");

            // ── 9. Delete and purge ──────────────────────────────────────────
            Console.WriteLine("--- Delete & Purge ---");
            await kvStore.DeleteAsync("user-99");
            Console.WriteLine("  Deleted user-99 (soft delete — history preserved)");

            await kvStore.PurgeAsync("user-99");
            Console.WriteLine("  Purged user-99 (all history removed)");

            await kvStore.PurgeAllAsync();
            Console.WriteLine("  Purged all keys\n");

            Console.WriteLine("=== Key-Value Store Example Complete ===");
        }
    }
}
