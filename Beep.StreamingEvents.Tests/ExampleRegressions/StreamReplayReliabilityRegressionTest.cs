using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class StreamReplayReliabilityRegressionTest
{
    [Fact]
    public async Task ReplayAsync_MalformedPayload_LogsWarning_AndSkipsMessage()
    {
        using var broker = new InMemoryBrokerAdapter();
        var logger = new TestLogger<StreamReplayCoordinator>();
        var replay = new StreamReplayCoordinator(broker, new JsonEventSerializer(), logger: logger);
        var handledIds = new List<int>();
        const string topic = "replay-demo";

        await broker.EnsureTopicAsync(new TopicDescriptor { TopicName = topic, PartitionCount = 1 });

        var replayTask = replay.ReplayAsync<ReplayPayload>(
            new ReplayRequest
            {
                Topic = topic,
                ReplayConsumerGroup = "replay-group",
                SpeedMode = ReplaySpeedMode.Maximum,
                CommitOnReplay = false
            },
            (received, _) =>
            {
                handledIds.Add(received.Envelope.Payload?.Id ?? -1);
                return Task.CompletedTask;
            });

        var subscribed = await WaitForAsync(() => broker.SubscriberCount(topic) > 0, TimeSpan.FromSeconds(1));
        Assert.True(subscribed, "Expected replay subscription to be active before injecting messages.");

        await broker.InjectAsync(topic, new BrokerMessage
        {
            Topic = topic,
            EventId = "evt-bad",
            PayloadBytes = Encoding.UTF8.GetBytes("{not-json"),
            Partition = 0,
            Offset = 1,
            ContentType = "application/json",
            Headers = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [StreamHeaderNames.EventType] = "demo.bad"
            },
            AckHandle = new object()
        });

        await broker.InjectAsync(topic, new BrokerMessage
        {
            Topic = topic,
            EventId = "evt-good",
            PayloadBytes = JsonSerializer.SerializeToUtf8Bytes(new ReplayPayload { Id = 42 }),
            Partition = 0,
            Offset = 2,
            ContentType = "application/json",
            Headers = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [StreamHeaderNames.EventType] = "demo.good"
            },
            AckHandle = new object()
        });

        broker.CompleteTopicFeed(topic);

        var result = await replayTask;

        Assert.Equal(1, result.MessagesReplayed);
        Assert.Equal(1, result.MessagesSkipped);
        Assert.Equal(new[] { 42 }, handledIds);
        Assert.Contains(logger.Entries, entry =>
            entry.Level == LogLevel.Warning &&
            entry.Message.Contains("Replay skipped malformed payload", StringComparison.OrdinalIgnoreCase) &&
            entry.Message.Contains(topic, StringComparison.OrdinalIgnoreCase) &&
            entry.Message.Contains("evt-bad", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task EstimateReplayCountAsync_TimestampLookupFailure_LogsWarning_AndReturnsMinusOne()
    {
        var logger = new TestLogger<StreamReplayCoordinator>();
        var replay = new StreamReplayCoordinator(
            new InMemoryBrokerAdapter(),
            new JsonEventSerializer(),
            new ThrowingReplayAdminClient(throwOnTimestampLookup: true),
            logger);

        var estimate = await replay.EstimateReplayCountAsync(new ReplayRequest
        {
            Topic = "replay-demo",
            ReplayConsumerGroup = "replay-group",
            StartTimestamp = DateTimeOffset.UtcNow
        });

        Assert.Equal(-1, estimate);
        Assert.Contains(logger.Entries, entry =>
            entry.Level == LogLevel.Warning &&
            entry.Message.Contains("Replay estimate failed while resolving start offset", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task EstimateReplayCountAsync_HighWatermarkLookupFailure_LogsWarning_AndReturnsMinusOne()
    {
        var logger = new TestLogger<StreamReplayCoordinator>();
        var replay = new StreamReplayCoordinator(
            new InMemoryBrokerAdapter(),
            new JsonEventSerializer(),
            new ThrowingReplayAdminClient(throwOnHighWatermarkLookup: true),
            logger);

        var estimate = await replay.EstimateReplayCountAsync(new ReplayRequest
        {
            Topic = "replay-demo",
            ReplayConsumerGroup = "replay-group",
            StartOffset = 0
        });

        Assert.Equal(-1, estimate);
        Assert.Contains(logger.Entries, entry =>
            entry.Level == LogLevel.Warning &&
            entry.Message.Contains("Replay high-watermark lookup failed", StringComparison.OrdinalIgnoreCase));
    }

    private static async Task<bool> WaitForAsync(Func<bool> predicate, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (predicate())
                return true;

            await Task.Delay(TimeSpan.FromMilliseconds(10));
        }

        return predicate();
    }

    private sealed class ReplayPayload
    {
        public int Id { get; init; }
    }
}

sealed class ThrowingReplayAdminClient : IBrokerAdminClient
{
    private readonly bool _throwOnTimestampLookup;
    private readonly bool _throwOnHighWatermarkLookup;

    public ThrowingReplayAdminClient(bool throwOnTimestampLookup = false, bool throwOnHighWatermarkLookup = false)
    {
        _throwOnTimestampLookup = throwOnTimestampLookup;
        _throwOnHighWatermarkLookup = throwOnHighWatermarkLookup;
    }

    public Task<IReadOnlyList<ConsumerGroupSummary>> ListConsumerGroupsAsync(CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<ConsumerGroupSummary>>(Array.Empty<ConsumerGroupSummary>());

    public Task<ConsumerGroupInfo> DescribeConsumerGroupAsync(string groupId, CancellationToken cancellationToken = default)
        => Task.FromResult<ConsumerGroupInfo>(null!);

    public Task<IReadOnlyList<PartitionOffsetResult>> GetCommittedOffsetsAsync(string groupId, string topic, CancellationToken cancellationToken = default)
        => _throwOnHighWatermarkLookup
            ? Task.FromException<IReadOnlyList<PartitionOffsetResult>>(new InvalidOperationException("Injected high-watermark lookup failure"))
            : Task.FromResult<IReadOnlyList<PartitionOffsetResult>>(new[]
            {
                new PartitionOffsetResult { Partition = 0, CommittedOffset = 10, HighWatermark = 25 }
            });

    public Task ResetOffsetsAsync(ResetOffsetsRequest request, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task<TopicPartitionInfo> DescribeTopicAsync(string topicName, CancellationToken cancellationToken = default)
        => Task.FromResult<TopicPartitionInfo>(null!);

    public Task<ClusterInfo> DescribeClusterAsync(CancellationToken cancellationToken = default)
        => Task.FromResult<ClusterInfo>(null!);

    public Task AlterTopicConfigAsync(AlterTopicConfigRequest request, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task<IReadOnlyList<PartitionOffsetResult>> ListOffsetsForTimestampAsync(ListOffsetsRequest request, CancellationToken cancellationToken = default)
        => _throwOnTimestampLookup
            ? Task.FromException<IReadOnlyList<PartitionOffsetResult>>(new InvalidOperationException("Injected timestamp lookup failure"))
            : Task.FromResult<IReadOnlyList<PartitionOffsetResult>>(new[]
            {
                new PartitionOffsetResult { Partition = 0, CommittedOffset = 12, HighWatermark = 25 }
            });

    public Task CreateAclAsync(AclBinding binding, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task DeleteAclAsync(AclBinding binding, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}