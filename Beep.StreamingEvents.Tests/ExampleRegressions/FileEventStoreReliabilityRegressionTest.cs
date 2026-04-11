using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class FileEventStoreReliabilityRegressionTest
{
    [Fact]
    public async Task LoadAsync_CorruptEventDocument_IsLogged_AndValidLaterEventsStillReturn()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileEventStore>();
            var store = new FileEventStore(root, logger: logger);

            await store.AppendAsync("stream-a", new[]
            {
                CreateRecord("UserCreated", "alpha"),
                CreateRecord("UserUpdated", "bravo")
            });

            await File.WriteAllTextAsync(GetEventPath(root, "stream-a", 1), "{not-json");

            var slice = await store.LoadAsync("stream-a");
            var record = Assert.Single(slice.Events);

            Assert.Equal(2, record.Version);
            Assert.Equal("UserUpdated", record.EventType);
            Assert.True(slice.IsEndOfStream);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("load stream", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("skipped corrupt persisted event document", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task LoadAsync_CorruptPayloadEncoding_IsLogged_AndValidEventsStillReturn()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileEventStore>();
            var store = new FileEventStore(root, logger: logger);

            await store.AppendAsync("stream-b", new[]
            {
                CreateRecord("UserCreated", "alpha"),
                CreateRecord("UserUpdated", "bravo")
            });

            await File.WriteAllTextAsync(
                GetEventPath(root, "stream-b", 2),
                """
                {
                  "StreamId": "stream-b",
                  "Version": 2,
                  "EventType": "UserUpdated",
                  "PayloadBytesBase64": "!!!not-base64!!!",
                  "ContentType": "text/plain",
                  "OccurredAt": "2026-04-06T00:00:00+00:00"
                }
                """);

            var slice = await store.LoadAsync("stream-b");
            var record = Assert.Single(slice.Events);

            Assert.Equal(1, record.Version);
            Assert.Equal("UserCreated", record.EventType);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("load stream", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("skipped corrupt persisted event document", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task LoadBackwardsAsync_CorruptLatestEvent_IsLogged_AndValidEarlierEventsStillReturn()
    {
        var root = CreateTempDirectory();
        try
        {
            var logger = new TestLogger<FileEventStore>();
            var store = new FileEventStore(root, logger: logger);

            await store.AppendAsync("stream-c", new[]
            {
                CreateRecord("UserCreated", "alpha"),
                CreateRecord("UserUpdated", "bravo")
            });

            await File.WriteAllTextAsync(GetEventPath(root, "stream-c", 2), "{not-json");

            var slice = await store.LoadBackwardsAsync("stream-c");
            var record = Assert.Single(slice.Events);

            Assert.Equal(1, record.Version);
            Assert.Equal("UserCreated", record.EventType);
            Assert.Equal(1, slice.LastVersion);
            Assert.True(slice.IsEndOfStream);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning &&
                entry.Message.Contains("load stream backwards", StringComparison.OrdinalIgnoreCase) &&
                entry.Message.Contains("skipped corrupt persisted event document", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static EventStoreRecord CreateRecord(string eventType, string payload)
    {
        return new EventStoreRecord
        {
            EventType = eventType,
            PayloadBytes = Encoding.UTF8.GetBytes(payload),
            ContentType = "text/plain",
            OccurredAt = DateTimeOffset.UtcNow,
            Metadata = new Dictionary<string, string>()
        };
    }

    private static string GetEventPath(string root, string streamId, long version)
        => Path.Combine(root, "event_store", streamId, $"{version:D10}.json");

    private static string CreateTempDirectory()
    {
        var root = Path.Combine(Path.GetTempPath(), "beep-file-event-store-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }
}