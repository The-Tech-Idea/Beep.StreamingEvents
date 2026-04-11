using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class FileDeadLetterWriterReliabilityRegressionTest
{
    [Fact]
    public async Task QueryAsync_CorruptDocument_IsLogged_AndValidEntryStillReturned()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileDeadLetterWriter>();
            var writer = new FileDeadLetterWriter(root, logger);

            await writer.WriteAsync(new DeadLetterRecord
            {
                DeadLetterId = "dlq-valid",
                OriginalEventId = "evt-1",
                OriginalTopic = "orders",
                DeadLetterTopic = "orders.dlq",
                FailureReason = "boom",
                FailureCategory = "Unhandled",
                AttemptCount = 1,
                FirstFailedAt = DateTime.UtcNow,
                DeadLetteredAt = DateTime.UtcNow,
                OriginalPayloadBytes = new byte[] { 1, 2, 3 },
                Status = "Quarantined"
            });

            await WriteDeadLetterFileAsync(root, "dlq-corrupt", "{not-json");

            var result = await writer.QueryAsync("orders", maxRecords: 10);

            var record = Assert.Single(result);
            Assert.Equal("dlq-valid", record.DeadLetterId);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("query", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("skipped corrupt dead-letter document", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("dlq-corrupt.json", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task QueryAsync_InvalidPayloadEncoding_IsLogged_AndValidEntryStillReturned()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileDeadLetterWriter>();
            var writer = new FileDeadLetterWriter(root, logger);

            await writer.WriteAsync(new DeadLetterRecord
            {
                DeadLetterId = "dlq-valid",
                OriginalEventId = "evt-1",
                OriginalTopic = "orders",
                DeadLetterTopic = "orders.dlq",
                FailureReason = "boom",
                FailureCategory = "Unhandled",
                AttemptCount = 1,
                FirstFailedAt = DateTime.UtcNow,
                DeadLetteredAt = DateTime.UtcNow,
                OriginalPayloadBytes = new byte[] { 1, 2, 3 },
                Status = "Quarantined"
            });

            await WriteDeadLetterFileAsync(
                root,
                "dlq-bad-record",
                """
                {
                  "DeadLetterId": "dlq-bad-record",
                  "OriginalEventId": "evt-bad",
                  "OriginalTopic": "orders",
                  "DeadLetterTopic": "orders.dlq",
                  "ConsumerGroup": "cg-1",
                  "FailureReason": "bad payload",
                  "FailureCategory": "Unhandled",
                  "AttemptCount": 1,
                  "FirstFailedAt": "2026-04-06T00:00:00Z",
                  "DeadLetteredAt": "2026-04-06T00:00:00Z",
                  "OriginalPayloadBase64": "not-base64",
                  "OriginalHeadersJson": "{\"x\":\"1\"}",
                  "Status": "Quarantined"
                }
                """);

            var result = await writer.QueryAsync("orders", maxRecords: 10);

            var record = Assert.Single(result);
            Assert.Equal("dlq-valid", record.DeadLetterId);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("query", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("skipped corrupt dead-letter record", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("dlq-bad-record.json", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task DiscardAsync_CorruptDocument_IsLogged_InsteadOfReturningSilently()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileDeadLetterWriter>();
            var writer = new FileDeadLetterWriter(root, logger);

            await WriteDeadLetterFileAsync(root, "dlq-bad-doc", "{not-json");

            await writer.DiscardAsync("dlq-bad-doc");

            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("discard", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("skipped corrupt dead-letter document", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("dlq-bad-doc.json", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static async Task WriteDeadLetterFileAsync(string root, string deadLetterId, string content)
    {
        var dir = Path.Combine(root, "dead_letters");
        Directory.CreateDirectory(dir);
        await File.WriteAllTextAsync(Path.Combine(dir, $"{deadLetterId}.json"), content);
    }

    private static string CreateTempDirectory()
    {
        var root = Path.Combine(Path.GetTempPath(), "beep-dead-letter-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }
}