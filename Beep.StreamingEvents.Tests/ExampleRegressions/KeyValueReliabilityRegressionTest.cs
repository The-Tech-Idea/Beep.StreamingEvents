using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents.KeyValue;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class KeyValueReliabilityRegressionTest
{
    [Fact]
    public async Task StatusAsync_CorruptedBootstrapMetadata_IsLogged_AndValidEntriesStillLoad()
    {
        var logger = new TestLogger<BeepKeyValueStore<string>>();
        var serializer = new JsonEventSerializer();
        var broker = new ScriptedKeyValueBrokerAdapter();

        broker.QueueSubscribeBatch(
            BuildBrokerMessage(serializer, "__kv_demo", "broken", new byte[] { 0x01, 0x02 }, 1),
            BuildBrokerMessage(serializer, "__kv_demo", "good", serializer.Serialize("value-1").ToArray(), 2));

        await using var store = new BeepKeyValueStore<string>(
            broker,
            serializer,
            new KvBucketConfig { BucketName = "demo", MaxHistoryPerKey = 5 },
            logger);

        var status = await store.StatusAsync();
        var entry = await store.GetAsync("good");

        Assert.Equal(1, status.KeyCount);
        Assert.Equal("value-1", entry?.Value);
        Assert.Contains(logger.Entries, log =>
            log.Level == LogLevel.Warning &&
            log.Message.Contains("snapshot bootstrap skipped corrupted metadata", StringComparison.OrdinalIgnoreCase) &&
            log.Message.Contains("broken", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task WatchAsync_CorruptedMetadata_IsLogged_AndValidEntriesStillFlow()
    {
        var logger = new TestLogger<BeepKeyValueStore<string>>();
        var serializer = new JsonEventSerializer();
        var broker = new ScriptedKeyValueBrokerAdapter();

        broker.QueueSubscribeBatch();
        broker.QueueSubscribeBatch(
            BuildBrokerMessage(serializer, "__kv_demo", "broken", new byte[] { 0x01, 0x02 }, 1),
            BuildBrokerMessage(serializer, "__kv_demo", "good", serializer.Serialize("value-2").ToArray(), 2));

        await using var store = new BeepKeyValueStore<string>(
            broker,
            serializer,
            new KvBucketConfig { BucketName = "demo", MaxHistoryPerKey = 5 },
            logger);

        var observed = new List<KvEntry<string>>();
        await foreach (var entry in store.WatchAsync())
            observed.Add(entry);

        var result = Assert.Single(observed);
        Assert.Equal("good", result.Key);
        Assert.Equal("value-2", result.Value);
        Assert.Contains(logger.Entries, log =>
            log.Level == LogLevel.Warning &&
            log.Message.Contains("watch skipped corrupted metadata", StringComparison.OrdinalIgnoreCase) &&
            log.Message.Contains("broken", StringComparison.OrdinalIgnoreCase));
    }

    private static BrokerMessage BuildBrokerMessage(JsonEventSerializer serializer, string topic, string key, byte[] payload, long revision)
        => new()
        {
            Topic = topic,
            EventId = Guid.NewGuid().ToString("N"),
            PayloadBytes = payload,
            Partition = 0,
            Offset = revision,
            ContentType = serializer.ContentType,
            Headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                [StreamHeaderNames.KvKey] = key,
                [StreamHeaderNames.KvRevision] = revision.ToString(),
                [StreamHeaderNames.KvOperation] = "Put"
            },
            AckHandle = new object()
        };
}

sealed class ScriptedKeyValueBrokerAdapter : IBrokerAdapter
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