using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents.ObjectStore;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class ObjectStoreReliabilityRegressionTest
{
    [Fact]
    public async Task StatusAsync_CorruptedBootstrapMetadata_IsLogged_AndValidEntriesStillLoad()
    {
        var logger = new TestLogger<BeepObjectStore>();
        var broker = new ScriptedObjectStoreBrokerAdapter();
        var serializer = new JsonEventSerializer();

        broker.QueueSubscribeBatch(
            BuildBrokerMessage("__obj_demo", "broken.json", Encoding.UTF8.GetBytes("{not-json")),
            BuildBrokerMessage("__obj_demo", "good.json", JsonSerializer.SerializeToUtf8Bytes(new ObjectInfo
            {
                Name = "good.json",
                SizeBytes = 128,
                Chunks = 1,
                Checksum = "abc",
                ContentType = "application/json",
                ChunkIds = new[] { "chunk-1" },
                Created = DateTimeOffset.UtcNow,
                Modified = DateTimeOffset.UtcNow
            })));

        await using var payloadStore = new InMemoryPayloadStore();
        var store = new BeepObjectStore(
            broker,
            serializer,
            payloadStore,
            new ObjectBucketConfig { BucketName = "demo" },
            logger);

        var status = await store.StatusAsync();

        Assert.Equal("demo", status.BucketName);
        Assert.Equal(1, status.ObjectCount);
        Assert.Contains(logger.Entries, entry =>
            entry.Level == LogLevel.Warning &&
            entry.Message.Contains("snapshot bootstrap skipped corrupted metadata", StringComparison.OrdinalIgnoreCase) &&
            entry.Message.Contains("broken.json", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task WatchAsync_CorruptedMetadata_IsLogged_AndValidEventsStillFlow()
    {
        var logger = new TestLogger<BeepObjectStore>();
        var broker = new ScriptedObjectStoreBrokerAdapter();
        var serializer = new JsonEventSerializer();

        broker.QueueSubscribeBatch();
        broker.QueueSubscribeBatch(
            BuildBrokerMessage("__obj_demo", "broken.json", Encoding.UTF8.GetBytes("{not-json")),
            BuildBrokerMessage("__obj_demo", "good.json", JsonSerializer.SerializeToUtf8Bytes(new ObjectInfo
            {
                Name = "good.json",
                SizeBytes = 256,
                Chunks = 2,
                Checksum = "def",
                ContentType = "application/json",
                ChunkIds = new[] { "chunk-1", "chunk-2" },
                Created = DateTimeOffset.UtcNow,
                Modified = DateTimeOffset.UtcNow
            })));

        await using var payloadStore = new InMemoryPayloadStore();
        var store = new BeepObjectStore(
            broker,
            serializer,
            payloadStore,
            new ObjectBucketConfig { BucketName = "demo" },
            logger);

        var events = new List<ObjectWatchEvent>();
        await foreach (var evt in store.WatchAsync())
            events.Add(evt);

        var watchEvent = Assert.Single(events);
        Assert.Equal("good.json", watchEvent.Name);
        Assert.Equal(ObjectWatchOperation.Put, watchEvent.Operation);
        Assert.NotNull(watchEvent.Info);
        Assert.Contains(logger.Entries, entry =>
            entry.Level == LogLevel.Warning &&
            entry.Message.Contains("watch skipped corrupted metadata", StringComparison.OrdinalIgnoreCase) &&
            entry.Message.Contains("broken.json", StringComparison.OrdinalIgnoreCase));
    }

    private static BrokerMessage BuildBrokerMessage(string topic, string name, byte[] payloadBytes)
        => new()
        {
            Topic = topic,
            EventId = Guid.NewGuid().ToString("N"),
            PayloadBytes = payloadBytes,
            Partition = 0,
            Offset = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            ContentType = "application/json",
            Headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                [StreamHeaderNames.KvKey] = name,
                [StreamHeaderNames.KvOperation] = "Put"
            },
            AckHandle = new object()
        };
}

sealed class ScriptedObjectStoreBrokerAdapter : IBrokerAdapter
{
    private readonly Queue<IReadOnlyList<BrokerMessage>> _subscribeBatches = new();

    public string BrokerType => "Test";

    public void QueueSubscribeBatch(params BrokerMessage[] messages)
        => _subscribeBatches.Enqueue(messages);

    public Task<PublishResult> PublishAsync(BrokerPublishRequest request, CancellationToken cancellationToken = default)
        => Task.FromResult(PublishResult.Ok(request.EventId ?? Guid.NewGuid().ToString("N")));

    public Task<IReadOnlyList<PublishResult>> PublishBatchAsync(IEnumerable<BrokerPublishRequest> requests, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<PublishResult>>(requests.Select(request => PublishResult.Ok(request.EventId ?? Guid.NewGuid().ToString("N"))).ToList());

    public async IAsyncEnumerable<BrokerMessage> SubscribeAsync(BrokerSubscribeRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var batch = _subscribeBatches.Count > 0
            ? _subscribeBatches.Dequeue()
            : Array.Empty<BrokerMessage>();

        foreach (var message in batch)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return message;
        }

        await Task.CompletedTask;
    }

    public Task AckAsync(BrokerAckRequest request, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task NackAsync(BrokerAckRequest request, bool requeue = true, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<bool> TopicExistsAsync(string topic, CancellationToken cancellationToken = default) => Task.FromResult(true);
    public Task EnsureTopicAsync(TopicDescriptor descriptor, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task DeleteTopicAsync(string topic, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task ConnectAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task DisconnectAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
}