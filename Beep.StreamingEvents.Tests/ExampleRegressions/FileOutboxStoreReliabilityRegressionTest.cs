using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class FileOutboxStoreReliabilityRegressionTest
{
    [Fact]
    public async Task FetchPendingAsync_InvalidPayloadEncoding_IsLogged_AndValidPendingEntryStillReturned()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileOutboxStore>();
            var store = new FileOutboxStore(root, logger);

            await store.InsertAsync(new OutboxRecord
            {
                OutboxId = "outbox-valid",
                Topic = "orders",
                EventId = "evt-1",
                EventType = "orders.created",
                IdempotencyKey = "evt-1",
                PartitionKey = "tenant-1",
                PayloadBytes = new byte[] { 1, 2, 3 },
                ContentType = "application/json",
                CreatedAt = DateTime.UtcNow
            });

            await WriteOutboxFileAsync(
                root,
                "outbox-bad-record",
                """
                {
                  "OutboxId": "outbox-bad-record",
                  "IdempotencyKey": "evt-bad",
                  "Topic": "orders",
                  "EventType": "orders.created",
                  "EventId": "evt-bad",
                  "PayloadBytesBase64": "not-base64",
                  "ContentType": "application/json",
                  "PartitionKey": "tenant-1",
                  "CorrelationId": "corr-1",
                  "Status": "Pending",
                  "CreatedAt": "2026-04-05T00:00:00Z",
                  "DispatchedAt": null,
                  "FailedAt": null,
                  "FailureReason": null,
                  "AttemptCount": 0
                }
                """);

            var pending = await store.FetchPendingAsync(1);

            var record = Assert.Single(pending);
            Assert.Equal("outbox-valid", record.OutboxId);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("fetch pending", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("skipped corrupt outbox record", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("outbox-bad-record.json", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task AbandonStaleAsync_CorruptOutboxDocument_IsLogged_AndValidStaleEntryStillAbandoned()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileOutboxStore>();
            var store = new FileOutboxStore(root, logger);

            await store.InsertAsync(new OutboxRecord
            {
                OutboxId = "outbox-stale",
                Topic = "orders",
                EventId = "evt-1",
                EventType = "orders.created",
                IdempotencyKey = "evt-1",
                PartitionKey = "tenant-1",
                PayloadBytes = new byte[] { 1, 2, 3 },
                ContentType = "application/json",
                CreatedAt = DateTime.UtcNow.AddDays(-2)
            });

            await WriteOutboxFileAsync(root, "outbox-broken", "{not-json");

            await store.AbandonStaleAsync(TimeSpan.FromDays(1));

            var pending = await store.FetchPendingAsync(10);
            Assert.DoesNotContain(pending, record => string.Equals(record.OutboxId, "outbox-stale", StringComparison.Ordinal));

            var docPath = Path.Combine(root, "outbox", "outbox-stale.json");
            using var json = JsonDocument.Parse(await File.ReadAllTextAsync(docPath));
            Assert.Equal("Abandoned", json.RootElement.GetProperty("Status").GetString());

            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("abandon stale", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("skipped corrupt outbox document", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("outbox-broken.json", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task MarkFailedAsync_CorruptOutboxDocument_IsLogged_InsteadOfReturningSilently()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileOutboxStore>();
            var store = new FileOutboxStore(root, logger);

            await WriteOutboxFileAsync(root, "outbox-bad-doc", "{not-json");

            await store.MarkFailedAsync("outbox-bad-doc", "boom");

            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("mark failed", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("skipped corrupt outbox document", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("outbox-bad-doc.json", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static async Task WriteOutboxFileAsync(string root, string outboxId, string content)
    {
        var dir = Path.Combine(root, "outbox");
        Directory.CreateDirectory(dir);
        await File.WriteAllTextAsync(Path.Combine(dir, $"{outboxId}.json"), content);
    }

    private static string CreateTempDirectory()
    {
        var root = Path.Combine(Path.GetTempPath(), "beep-outbox-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }
}