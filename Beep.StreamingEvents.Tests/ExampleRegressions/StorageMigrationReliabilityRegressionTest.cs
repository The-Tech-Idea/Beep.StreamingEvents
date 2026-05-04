using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using TheTechIdea.Beep.StreamandEvents.Services;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class StorageMigrationReliabilityRegressionTest
{
    [Fact]
    public async Task CopyAsync_OffsetWildcardUnsupported_LogsAndContinues()
    {
        await using var sourceInner = new InMemoryStorageProvider();
        await using var source = new OffsetListingFaultStorageProvider(sourceInner);
        await using var destination = new InMemoryStorageProvider();
        await sourceInner.InitializeAsync();
        await destination.InitializeAsync();

        const string topic = "migration-offsets";
        await sourceInner.CreateTopicAsync(topic, 1, TopicStorageConfig.Default);
        await sourceInner.AppendAsync(topic, 0, new StoredMessage
        {
            Key = "k1",
            Value = Encoding.UTF8.GetBytes("payload"),
            Timestamp = DateTime.UtcNow
        });

        var logger = new TestLogger<StorageMigrationService>();
        var service = new StorageMigrationService(logger);

        var stats = await service.CopyAsync(source, destination, verify: true);

        Assert.Equal(1, stats.TopicsCopied);
        Assert.Equal(1, stats.MessagesCopied);
        Assert.Equal(0, stats.OffsetsCopied);
        Assert.True(stats.Verified);
        Assert.Contains(logger.Entries, entry =>
            entry.Level == LogLevel.Warning
            && entry.Message.Contains("skipped consumer offset copy", StringComparison.OrdinalIgnoreCase)
            && entry.Message.Contains(destination.ProviderName, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task CopyAsync_InvalidCheckpoint_LogsAndContinues()
    {
        await using var source = new InMemoryStorageProvider();
        await using var destination = new InMemoryStorageProvider();
        await source.InitializeAsync();
        await destination.InitializeAsync();

        const string topic = "migration-checkpoint-load";
        await source.CreateTopicAsync(topic, 1, TopicStorageConfig.Default);
        await source.AppendAsync(topic, 0, new StoredMessage
        {
            Key = "k1",
            Value = Encoding.UTF8.GetBytes("payload"),
            Timestamp = DateTime.UtcNow
        });

        var checkpointPath = Path.Combine(Path.GetTempPath(), $"migration-checkpoint-{Guid.NewGuid():N}.json");
        await File.WriteAllTextAsync(checkpointPath, "not-json");

        try
        {
            var logger = new TestLogger<StorageMigrationService>();
            var service = new StorageMigrationService(logger);

            var stats = await service.CopyAsync(source, destination, checkpointPath: checkpointPath);

            Assert.Equal(1, stats.TopicsCopied);
            Assert.Equal(1, stats.MessagesCopied);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning
                && entry.Message.Contains("ignored unreadable checkpoint file", StringComparison.OrdinalIgnoreCase)
                && entry.Message.Contains(checkpointPath, StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            if (File.Exists(checkpointPath))
                File.Delete(checkpointPath);
        }
    }

    [Fact]
    public async Task CopyAsync_CheckpointWriteFailure_LogsAndContinues()
    {
        await using var source = new InMemoryStorageProvider();
        await using var destination = new InMemoryStorageProvider();
        await source.InitializeAsync();
        await destination.InitializeAsync();

        const string topic = "migration-checkpoint-save";
        await source.CreateTopicAsync(topic, 1, TopicStorageConfig.Default);
        await source.AppendAsync(topic, 0, new StoredMessage
        {
            Key = "k1",
            Value = Encoding.UTF8.GetBytes("payload-1"),
            Timestamp = DateTime.UtcNow
        });
        await source.AppendAsync(topic, 0, new StoredMessage
        {
            Key = "k2",
            Value = Encoding.UTF8.GetBytes("payload-2"),
            Timestamp = DateTime.UtcNow
        });

        var logger = new TestLogger<StorageMigrationService>();
        var service = new StorageMigrationService(logger);
        var checkpointDirectory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"migration-checkpoint-dir-{Guid.NewGuid():N}"));

        try
        {
            var stats = await service.CopyAsync(source, destination, checkpointPath: checkpointDirectory.FullName, batchSize: 1);

            Assert.Equal(1, stats.TopicsCopied);
            Assert.Equal(2, stats.MessagesCopied);
            Assert.Contains(logger.Entries, entry =>
                entry.Level == LogLevel.Warning
                && entry.Message.Contains("could not persist checkpoint", StringComparison.OrdinalIgnoreCase)
                && entry.Message.Contains(checkpointDirectory.FullName, StringComparison.OrdinalIgnoreCase));

            var migrated = await destination.ReadAsync(topic, 0, 0, 10);
            Assert.Equal(2, migrated.Count);
        }
        finally
        {
            if (checkpointDirectory.Exists)
                checkpointDirectory.Delete(true);
        }
    }

    [Fact]
    public async Task CopyAsync_FileSourceWildcardOffsets_CopiesAllCommittedGroups()
    {
        var dataDir = Path.Combine(Path.GetTempPath(), $"migration-file-source-{Guid.NewGuid():N}");
        var source = new FileBasedStorageProvider(dataDir);
        var destination = new InMemoryStorageProvider();
        await source.InitializeAsync();
        await destination.InitializeAsync();

        const string topic = "migration-file-wildcard";

        try
        {
            await source.CreateTopicAsync(topic, 1, TopicStorageConfig.Default);
            await source.AppendAsync(topic, 0, new StoredMessage
            {
                Key = "k1",
                Value = Encoding.UTF8.GetBytes("payload"),
                Timestamp = DateTime.UtcNow
            });
            await source.CommitOffsetAsync("group-a", topic, 0, 0);
            await source.CommitOffsetAsync("group-b", topic, 0, 0);

            var service = new StorageMigrationService();
            var stats = await service.CopyAsync(source, destination);

            Assert.Equal(2, stats.OffsetsCopied);
            Assert.Equal(0, await destination.GetCommittedOffsetAsync("group-a", topic, 0));
            Assert.Equal(0, await destination.GetCommittedOffsetAsync("group-b", topic, 0));
        }
        finally
        {
            await source.DisposeAsync();
            await destination.DisposeAsync();

            if (Directory.Exists(dataDir))
                Directory.Delete(dataDir, true);
        }
    }
}

sealed class OffsetListingFaultStorageProvider : IStreamStorageProvider
{
    private readonly InMemoryStorageProvider _inner;

    public OffsetListingFaultStorageProvider(InMemoryStorageProvider inner)
    {
        _inner = inner;
    }

    public string ProviderName => "OffsetListingFault:" + _inner.ProviderName;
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
    public Task CommitOffsetAsync(string consumerGroup, string topic, int partition, long offset, CancellationToken cancellationToken = default) => _inner.CommitOffsetAsync(consumerGroup, topic, partition, offset, cancellationToken);
    public Task<long> GetCommittedOffsetAsync(string consumerGroup, string topic, int partition, CancellationToken cancellationToken = default) => _inner.GetCommittedOffsetAsync(consumerGroup, topic, partition, cancellationToken);

    public Task<IReadOnlyList<ConsumerGroupOffsetInfo>> ListConsumerGroupOffsetsAsync(string consumerGroup, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("Wildcard consumer group listing is not supported.");

    public Task ApplyRetentionAsync(string topic, CancellationToken cancellationToken = default)
        => _inner.ApplyRetentionAsync(topic, cancellationToken);
}