using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class FileDlqReprocessorReliabilityRegressionTest
{
    [Fact]
    public async Task ReprocessAsync_CorruptDocument_IsLogged_AndValidRecordStillReprocesses()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileDlqReprocessor>();
            var writer = new FileDeadLetterWriter(root);
            var reprocessor = new FileDlqReprocessor(root, logger);

            await using (var storage = new FileBasedStorageProvider(root))
            {
                await storage.InitializeAsync();
                await storage.CreateTopicAsync("orders", 1, TopicStorageConfig.Default);
            }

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
                OriginalHeaders = new Dictionary<string, string>
                {
                    ["x"] = "1",
                    [StreamHeaderNames.RetryCount] = "7"
                },
                Status = "Quarantined"
            });

            await File.WriteAllTextAsync(
                Path.Combine(root, "dead_letters", "corrupt.json"),
                "{not-json");

            var result = await reprocessor.ReprocessAsync(new DlqReprocessRequest
            {
                DlqTopicName = "orders.dlq",
                MaxMessages = 10,
                ResetRetryCount = true
            });

            Assert.Equal(1, result.Reprocessed);
            Assert.Equal(0, result.Failed);

            await using (var verificationStorage = new FileBasedStorageProvider(root))
            {
                await verificationStorage.InitializeAsync();
                var replayed = await verificationStorage.ReadAsync("orders", 0, 0, 10);
                var message = Assert.Single(replayed);
                Assert.NotEqual("evt-1", message.EventId);
                Assert.Equal(new byte[] { 1, 2, 3 }, message.Value);
                Assert.Equal("1", message.Headers["x"]);
                Assert.Equal("0", message.Headers[StreamHeaderNames.RetryCount]);
                Assert.Equal("evt-1", message.Headers[StreamHeaderNames.CausationId]);
            }

            var deadLetters = await writer.QueryAsync("orders");
            Assert.Equal("Replayed", Assert.Single(deadLetters).Status);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("skipped corrupt dead-letter file", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("corrupt.json", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            await DeleteDirectoryAsync(root);
        }
    }

    [Fact]
    public async Task ReprocessAsync_SendToAlternateTopic_RepublishesToRequestedTopic()
    {
        var root = CreateTempDirectory();
        try
        {
            var writer = new FileDeadLetterWriter(root);
            var reprocessor = new FileDlqReprocessor(root);

            await using (var storage = new FileBasedStorageProvider(root))
            {
                await storage.InitializeAsync();
                await storage.CreateTopicAsync("orders-recovered", 1, TopicStorageConfig.Default);
            }

            var payload = new byte[] { 9, 8, 7 };
            await writer.WriteAsync(new DeadLetterRecord
            {
                DeadLetterId = "dlq-alt",
                OriginalEventId = "evt-alt-1",
                OriginalTopic = "orders",
                DeadLetterTopic = "orders.dlq",
                FailureReason = "bad data",
                FailureCategory = "Unhandled",
                AttemptCount = 2,
                FirstFailedAt = DateTime.UtcNow,
                DeadLetteredAt = DateTime.UtcNow,
                OriginalPayloadBytes = payload,
                OriginalHeaders = new Dictionary<string, string>
                {
                    [StreamHeaderNames.EventType] = "orders.demo.RetryOrder"
                },
                Status = "Quarantined"
            });

            var result = await reprocessor.ReprocessAsync(new DlqReprocessRequest
            {
                DlqTopicName = "orders.dlq",
                Mode = DlqReprocessMode.SendToAlternateTopic,
                TargetTopicName = "orders-recovered",
                MaxMessages = 10
            });

            Assert.Equal(1, result.Reprocessed);
            Assert.Equal(0, result.Failed);

            await using var verificationStorage = new FileBasedStorageProvider(root);
            await verificationStorage.InitializeAsync();
            var replayed = await verificationStorage.ReadAsync("orders-recovered", 0, 0, 10);
            var message = Assert.Single(replayed);
            Assert.NotEqual("evt-alt-1", message.EventId);
            Assert.Equal(payload, message.Value);
            Assert.Equal("orders.demo.RetryOrder", message.Headers[StreamHeaderNames.EventType]);
            Assert.Equal("evt-alt-1", message.Headers[StreamHeaderNames.CausationId]);
        }
        finally
        {
            await DeleteDirectoryAsync(root);
        }
    }

    [Fact]
    public async Task PeekAsync_InvalidPayloadAndHeaders_AreLogged_AndEnvelopeStillReturned()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileDlqReprocessor>();
            var reprocessor = new FileDlqReprocessor(root, logger);

            var doc = new
            {
                DeadLetterId = "dlq-bad-payload",
                OriginalEventId = "evt-2",
                OriginalTopic = "orders",
                DeadLetterTopic = "orders.dlq",
                ConsumerGroup = "cg-1",
                FailureReason = "bad payload",
                FailureCategory = "Unhandled",
                AttemptCount = 2,
                FirstFailedAt = DateTime.UtcNow,
                DeadLetteredAt = DateTime.UtcNow,
                OriginalPayloadBase64 = "not-base64",
                OriginalHeadersJson = "{bad-json",
                Status = "Quarantined"
            };

            await File.WriteAllTextAsync(
                Path.Combine(root, "dead_letters", "invalid-envelope.json"),
                JsonSerializer.Serialize(doc));

            var envelopes = new List<DlqEnvelope<object>>();
            await foreach (var envelope in reprocessor.PeekAsync("orders.dlq", maxMessages: 10))
                envelopes.Add(envelope);

            var result = Assert.Single(envelopes);
            Assert.Equal("evt-2", result.OriginalEventId);
            Assert.Equal("not-base64", result.OriginalPayload);
            Assert.Empty(result.OriginalHeaders);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("invalid payload encoding", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("evt-2", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("invalid headers", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("evt-2", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            await DeleteDirectoryAsync(root);
        }
    }

    private static string CreateTempDirectory()
    {
        var root = Path.Combine(Path.GetTempPath(), "beep-dlq-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "dead_letters"));
        return root;
    }

    private static async Task DeleteDirectoryAsync(string root)
    {
        if (!Directory.Exists(root))
            return;

        for (var attempt = 0; attempt < 20; attempt++)
        {
            try
            {
                Directory.Delete(root, recursive: true);
                return;
            }
            catch (IOException)
            {
                if (attempt == 19)
                    return;
                await Task.Delay(200);
            }
            catch (UnauthorizedAccessException)
            {
                if (attempt == 19)
                    return;
                await Task.Delay(200);
            }
        }
    }
}