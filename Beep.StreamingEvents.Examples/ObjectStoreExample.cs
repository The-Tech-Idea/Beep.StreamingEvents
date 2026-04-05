// ============================================================================
// Example: Object Store — Put, Get, List, Watch, Claim-Check
// ============================================================================
// Demonstrates the IBeepObjectStore API for storing large binary objects
// (images, documents, datasets) with SHA-256 checksums and chunked storage.
//
// Key classes: BeepStreaming.CreateObjectStore, IBeepObjectStore, ObjectInfo, ObjectMeta,
//              ObjectResult, ObjectBucketConfig, ObjectWatchEvent
//
// Config file: object-store.properties
// ============================================================================

using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.ObjectStore;

namespace TheTechIdea.Beep.StreamandEvents.Examples
{
    public static class ObjectStoreExample
    {
        public static async Task RunAsync(EventStreamingCoordinator coordinator)
        {
            Console.WriteLine("=== Object Store Example ===\n");

            // ── 1. Create object store bucket ─────────────────────────────────
            Console.WriteLine("--- Create Bucket ---");
            var bucketConfig = new ObjectBucketConfig
            {
                BucketName = "documents",
                DefaultChunkSizeBytes = 128 * 1024, // 128 KB chunks
                MaxObjectSizeBytes = 50 * 1024 * 1024 // 50 MB max
            };

            await using var objStore = BeepStreaming.CreateObjectStore(coordinator, bucketConfig);

            Console.WriteLine($"  Bucket: {objStore.BucketName}");
            Console.WriteLine($"  Chunk size: {bucketConfig.DefaultChunkSizeBytes / 1024} KB");
            Console.WriteLine($"  Max object: {bucketConfig.MaxObjectSizeBytes / (1024 * 1024)} MB\n");

            // ── 2. Put an object ──────────────────────────────────────────────
            Console.WriteLine("--- Put Object ---");
            var reportContent = Encoding.UTF8.GetBytes(
                "{\"report\":\"Q4 Sales\",\"total\":1250000,\"regions\":[\"NA\",\"EU\",\"APAC\"]}");

            using var reportStream = new MemoryStream(reportContent);
            var meta = new ObjectMeta
            {
                ContentType = "application/json",
                Headers = { ["x-department"] = "sales", ["x-quarter"] = "Q4-2025" }
            };

            var info = await objStore.PutAsync("reports/q4-sales.json", reportStream, meta);
            Console.WriteLine($"  Name:     {info.Name}");
            Console.WriteLine($"  Size:     {info.SizeBytes} bytes");
            Console.WriteLine($"  Chunks:   {info.Chunks}");
            Console.WriteLine($"  Checksum: {info.Checksum}");
            Console.WriteLine($"  Type:     {info.ContentType}");
            Console.WriteLine($"  Created:  {info.Created}\n");

            // Put a larger object (simulated)
            var datasetContent = new byte[5000];
            new Random(42).NextBytes(datasetContent);
            using var datasetStream = new MemoryStream(datasetContent);
            var datasetMeta = new ObjectMeta { ContentType = "application/octet-stream" };

            var datasetInfo = await objStore.PutAsync("datasets/training-v2.bin", datasetStream, datasetMeta);
            Console.WriteLine($"  Put datasets/training-v2.bin: {datasetInfo.SizeBytes} bytes, " +
                              $"{datasetInfo.Chunks} chunks\n");

            // ── 3. Get an object ──────────────────────────────────────────────
            Console.WriteLine("--- Get Object ---");
            using var result = await objStore.GetAsync("reports/q4-sales.json");
            using var reader = new StreamReader(result.Data);
            var content = await reader.ReadToEndAsync();
            Console.WriteLine($"  Retrieved: {result.Info.Name} ({result.Info.SizeBytes} bytes)");
            Console.WriteLine($"  Content:   {content}\n");

            // ── 4. Get object info (metadata only) ───────────────────────────
            Console.WriteLine("--- Object Info ---");
            var objInfo = await objStore.InfoAsync("datasets/training-v2.bin");
            Console.WriteLine($"  Name:      {objInfo.Name}");
            Console.WriteLine($"  Size:      {objInfo.SizeBytes} bytes");
            Console.WriteLine($"  Checksum:  {objInfo.Checksum}");
            Console.WriteLine($"  Modified:  {objInfo.Modified}");
            foreach (var kv in objInfo.Metadata)
                Console.WriteLine($"  Meta[{kv.Key}] = {kv.Value}");
            Console.WriteLine();

            // ── 5. List objects ───────────────────────────────────────────────
            Console.WriteLine("--- List Objects ---");
            var objects = await objStore.ListAsync();
            foreach (var obj in objects)
            {
                Console.WriteLine($"  {obj.Name}: {obj.SizeBytes} bytes, " +
                                  $"type={obj.ContentType}, chunks={obj.Chunks}");
            }
            Console.WriteLine();

            // ── 6. Watch for changes ──────────────────────────────────────────
            Console.WriteLine("--- Watch (2s window) ---");
            using var watchCts = new CancellationTokenSource(TimeSpan.FromSeconds(2));

            var watchTask = Task.Run(async () =>
            {
                try
                {
                    await foreach (var evt in objStore.WatchAsync(watchCts.Token))
                    {
                        Console.WriteLine($"  [Watch] {evt.Operation}: {evt.Name} " +
                                          $"({evt.Info?.SizeBytes ?? 0} bytes)");
                    }
                }
                catch (OperationCanceledException) { }
            });

            // Trigger a put for the watcher
            using var newStream = new MemoryStream(Encoding.UTF8.GetBytes("{\"status\":\"active\"}"));
            await objStore.PutAsync("config/status.json", newStream);

            await watchTask;
            Console.WriteLine();

            // ── 7. Bucket status ──────────────────────────────────────────────
            Console.WriteLine("--- Bucket Status ---");
            var status = await objStore.StatusAsync();
            Console.WriteLine($"  Bucket:  {status.BucketName}");
            Console.WriteLine($"  Objects: {status.ObjectCount}");
            Console.WriteLine($"  Total:   {status.TotalSizeBytes} bytes\n");

            // ── 8. Delete object ──────────────────────────────────────────────
            Console.WriteLine("--- Delete Object ---");
            await objStore.DeleteAsync("config/status.json");
            Console.WriteLine("  Deleted config/status.json");

            var afterDelete = await objStore.ListAsync();
            Console.WriteLine($"  Remaining objects: {afterDelete.Count}\n");

            Console.WriteLine("=== Object Store Example Complete ===");
        }
    }
}
