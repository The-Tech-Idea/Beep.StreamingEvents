using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents.Connectors;
using TheTechIdea.Beep.StreamandEvents.Engine;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class ConnectorReliabilityRegressionTest
{
    [Fact]
    public async Task SourceConnector_KeyedRecords_AreRoutedAcrossTopicPartitions()
    {
        await using var storage = new InMemoryStorageProvider();
        await storage.InitializeAsync();

        const string topic = "connector-routing";
        await storage.CreateTopicAsync(topic, 4, TopicStorageConfig.Default);

        var expectedKeys = new[] { "a", "b", "c", "d" };
        OneShotSourceConnector.Configure(expectedKeys);

        await using var manager = new ConnectorManager(storage);
        manager.RegisterSourceConnector<OneShotSourceConnector>("one-shot-source");

        await manager.DeployAsync(new ConnectorConfig
        {
            ConnectorName = "source-routing",
            ConnectorClass = "one-shot-source",
            Topic = topic,
            Properties = new Dictionary<string, string>
            {
                ["batch.size"] = "1",
                ["flush.interval.ms"] = "10"
            }
        });

        await WaitForConditionAsync(async () =>
            manager.GetConnectorState("source-routing").RecordsProcessed == expectedKeys.Length,
            TimeSpan.FromSeconds(5),
            "source connector to flush all records");

        foreach (var key in expectedKeys)
        {
            var expectedPartition = ClusterRouter.ResolvePartition(key, 4);
            var messages = await storage.ReadAsync(topic, expectedPartition, 0, 10);
            Assert.Contains(messages, message => message.Key == key);
        }
    }

    [Fact]
    public async Task SinkConnector_ResumeFallback_IsVisibleInDiagnostics()
    {
        var innerStorage = new InMemoryStorageProvider();
        await innerStorage.InitializeAsync();
        await innerStorage.CreateTopicAsync("connector-sink-fallback", 1, TopicStorageConfig.Default);
        await innerStorage.AppendAsync("connector-sink-fallback", 0, new StoredMessage
        {
            Key = "resume-key",
            Value = Encoding.UTF8.GetBytes("payload"),
            Timestamp = DateTime.UtcNow
        });

        await using var storage = new FaultInjectingStorageProvider(innerStorage)
        {
            RemainingCommittedOffsetFailures = 1
        };

        await using var manager = new ConnectorManager(storage);
        manager.RegisterSinkConnector<CapturingSinkConnector>("capturing-sink");

        await manager.DeployAsync(new ConnectorConfig
        {
            ConnectorName = "sink-fallback",
            ConnectorClass = "capturing-sink",
            Topic = "connector-sink-fallback",
            Properties = new Dictionary<string, string>
            {
                ["poll.interval.ms"] = "10"
            }
        });

        await WaitForConditionAsync(async () =>
        {
            var state = manager.GetConnectorState("sink-fallback");
            return state.OffsetResumeFallbackCount == 1 && !state.IsDegraded;
        }, TimeSpan.FromSeconds(5), "sink connector to report resume fallback and recover");

        var report = await manager.GetHealthAsync();
        Assert.Equal(0, report.DegradedConnectors);

        var entry = Assert.Single(report.Entries);
        Assert.Equal(1, entry.OffsetResumeFallbackCount);
        Assert.False(entry.IsDegraded);
        Assert.Equal("offset-resume-fallback", entry.LastDiagnosticCode);
        Assert.Contains("resumed from offset 0", entry.LastDiagnosticMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SinkConnector_CommitFailure_MarksConnectorDegraded()
    {
        var innerStorage = new InMemoryStorageProvider();
        await innerStorage.InitializeAsync();
        await innerStorage.CreateTopicAsync("connector-sink-commit", 1, TopicStorageConfig.Default);
        await innerStorage.AppendAsync("connector-sink-commit", 0, new StoredMessage
        {
            Key = "commit-key",
            Value = Encoding.UTF8.GetBytes("payload"),
            Timestamp = DateTime.UtcNow
        });

        await using var storage = new FaultInjectingStorageProvider(innerStorage)
        {
            RemainingCommitFailures = 1
        };

        await using var manager = new ConnectorManager(storage);
        manager.RegisterSinkConnector<CapturingSinkConnector>("capturing-sink");

        await manager.DeployAsync(new ConnectorConfig
        {
            ConnectorName = "sink-commit",
            ConnectorClass = "capturing-sink",
            Topic = "connector-sink-commit",
            Properties = new Dictionary<string, string>
            {
                ["poll.interval.ms"] = "10"
            }
        });

        await WaitForConditionAsync(async () =>
        {
            var state = manager.GetConnectorState("sink-commit");
            return state.IsDegraded && state.LastDiagnosticCode == "offset-commit-failure";
        }, TimeSpan.FromSeconds(5), "sink connector to enter degraded state after commit failure");

        var report = await manager.GetHealthAsync();
        Assert.Equal(1, report.DegradedConnectors);

        var entry = Assert.Single(report.Entries);
        Assert.True(entry.IsDegraded);
        Assert.Equal("offset-commit-failure", entry.LastDiagnosticCode);
        Assert.Contains("failed to commit offset", entry.LastDiagnosticMessage, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task WaitForConditionAsync(Func<Task<bool>> condition, TimeSpan timeout, string description)
    {
        var deadline = DateTime.UtcNow + timeout;

        while (DateTime.UtcNow < deadline)
        {
            if (await condition().ConfigureAwait(false))
                return;

            await Task.Delay(25).ConfigureAwait(false);
        }

        throw new TimeoutException($"Timed out waiting for {description}.");
    }
}

sealed class OneShotSourceConnector : ISourceConnector
{
    private static IReadOnlyList<string> _keys = Array.Empty<string>();
    private int _emitted;

    public static void Configure(IReadOnlyList<string> keys)
    {
        _keys = keys;
    }

    public string Name => "one-shot-source";
    public string Type => "TestSource";
    public ConnectorStatus Status => ConnectorStatus.Running;

    public Task InitializeAsync(ConnectorConfig config, CancellationToken ct = default) => Task.CompletedTask;
    public Task StartAsync(CancellationToken ct = default) => Task.CompletedTask;
    public Task StopAsync(CancellationToken ct = default) => Task.CompletedTask;
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    public async IAsyncEnumerable<ConnectorRecord> PollAsync([EnumeratorCancellation] CancellationToken ct = default)
    {
        if (Interlocked.Exchange(ref _emitted, 1) == 1)
            yield break;

        foreach (var key in _keys)
        {
            yield return new ConnectorRecord
            {
                Key = key,
                Value = Encoding.UTF8.GetBytes(key),
                Timestamp = DateTimeOffset.UtcNow
            };

            await Task.Yield();
        }
    }
}

sealed class CapturingSinkConnector : ISinkConnector
{
    public string Name => "capturing-sink";
    public string Type => "TestSink";
    public ConnectorStatus Status => ConnectorStatus.Running;

    public Task InitializeAsync(ConnectorConfig config, CancellationToken ct = default) => Task.CompletedTask;
    public Task StartAsync(CancellationToken ct = default) => Task.CompletedTask;
    public Task StopAsync(CancellationToken ct = default) => Task.CompletedTask;
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    public Task PutAsync(IReadOnlyList<ConnectorRecord> records, CancellationToken ct = default) => Task.CompletedTask;
    public Task FlushAsync(CancellationToken ct = default) => Task.CompletedTask;
}

sealed class FaultInjectingStorageProvider : IStreamStorageProvider
{
    private readonly InMemoryStorageProvider _inner;

    public FaultInjectingStorageProvider(InMemoryStorageProvider inner)
    {
        _inner = inner;
    }

    public int RemainingCommittedOffsetFailures { get; set; }
    public int RemainingCommitFailures { get; set; }

    public string ProviderName => _inner.ProviderName;
    public bool SupportsPersistence => _inner.SupportsPersistence;

    public Task InitializeAsync(CancellationToken cancellationToken = default) => _inner.InitializeAsync(cancellationToken);
    public ValueTask DisposeAsync() => _inner.DisposeAsync();
    public Task CreateTopicAsync(string topic, int partitionCount, TopicStorageConfig config, CancellationToken cancellationToken = default) => _inner.CreateTopicAsync(topic, partitionCount, config, cancellationToken);
    public Task DeleteTopicAsync(string topic, CancellationToken cancellationToken = default) => _inner.DeleteTopicAsync(topic, cancellationToken);
    public Task<bool> TopicExistsAsync(string topic, CancellationToken cancellationToken = default) => _inner.TopicExistsAsync(topic, cancellationToken);
    public Task<IReadOnlyList<string>> ListTopicsAsync(CancellationToken cancellationToken = default) => _inner.ListTopicsAsync(cancellationToken);
    public Task<StoredTopicMetadata> GetTopicMetadataAsync(string topic, CancellationToken cancellationToken = default) => _inner.GetTopicMetadataAsync(topic, cancellationToken);
    public Task<long> AppendAsync(string topic, int partition, StoredMessage message, CancellationToken cancellationToken = default) => _inner.AppendAsync(topic, partition, message, cancellationToken);
    public Task<long> AppendBatchAsync(string topic, int partition, IReadOnlyList<StoredMessage> messages, CancellationToken cancellationToken = default) => _inner.AppendBatchAsync(topic, partition, messages, cancellationToken);
    public Task<IReadOnlyList<StoredMessage>> ReadAsync(string topic, int partition, long fromOffset, int maxCount, CancellationToken cancellationToken = default) => _inner.ReadAsync(topic, partition, fromOffset, maxCount, cancellationToken);
    public Task<long> GetLatestOffsetAsync(string topic, int partition, CancellationToken cancellationToken = default) => _inner.GetLatestOffsetAsync(topic, partition, cancellationToken);
    public Task<long> GetEarliestOffsetAsync(string topic, int partition, CancellationToken cancellationToken = default) => _inner.GetEarliestOffsetAsync(topic, partition, cancellationToken);

    public Task CommitOffsetAsync(string consumerGroup, string topic, int partition, long offset, CancellationToken cancellationToken = default)
    {
        if (RemainingCommitFailures > 0)
        {
            RemainingCommitFailures--;
            throw new InvalidOperationException("Injected commit failure");
        }

        return _inner.CommitOffsetAsync(consumerGroup, topic, partition, offset, cancellationToken);
    }

    public Task<long> GetCommittedOffsetAsync(string consumerGroup, string topic, int partition, CancellationToken cancellationToken = default)
    {
        if (RemainingCommittedOffsetFailures > 0)
        {
            RemainingCommittedOffsetFailures--;
            throw new InvalidOperationException("Injected committed-offset failure");
        }

        return _inner.GetCommittedOffsetAsync(consumerGroup, topic, partition, cancellationToken);
    }

    public Task<IReadOnlyList<ConsumerGroupOffsetInfo>> ListConsumerGroupOffsetsAsync(string consumerGroup, CancellationToken cancellationToken = default)
        => _inner.ListConsumerGroupOffsetsAsync(consumerGroup, cancellationToken);

    public Task ApplyRetentionAsync(string topic, CancellationToken cancellationToken = default)
        => _inner.ApplyRetentionAsync(topic, cancellationToken);
}