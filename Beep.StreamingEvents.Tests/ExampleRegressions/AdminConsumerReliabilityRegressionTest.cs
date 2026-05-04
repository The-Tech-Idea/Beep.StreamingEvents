using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NSubstitute;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Consumers;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using TheTechIdea.Beep.StreamandEvents.Services;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class AdminConsumerReliabilityRegressionTest
{
    [Fact]
    public async Task GetConsumerGroupsAsync_AppliesFilters_AndUsesLagCalculatorForVisibleRows()
    {
        await using var storage = new InMemoryStorageProvider();
        await storage.InitializeAsync();
        await storage.CreateTopicAsync("orders", 1, TopicStorageConfig.Default);
        await storage.AppendAsync("orders", 0, new StoredMessage
        {
            Key = "k1",
            Value = Encoding.UTF8.GetBytes("{}"),
            Timestamp = DateTime.UtcNow,
            EventId = "evt-1",
            EventType = "orders.created",
        });
        await storage.AppendAsync("orders", 0, new StoredMessage
        {
            Key = "k2",
            Value = Encoding.UTF8.GetBytes("{}"),
            Timestamp = DateTime.UtcNow,
            EventId = "evt-2",
            EventType = "orders.created",
        });
        await storage.CommitOffsetAsync("orders-main", "orders", 0, 0);

        var brokerAdminClient = Substitute.For<IBrokerAdminClient>();
        brokerAdminClient.ListConsumerGroupsAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<ConsumerGroupSummary>>(
            [
                new ConsumerGroupSummary
                {
                    GroupId = "orders-main",
                    State = "PreparingRebalance",
                    MemberCount = 1,
                    AssignedTopics = ["orders"],
                },
                new ConsumerGroupSummary
                {
                    GroupId = "billing-audit",
                    State = "Stable",
                    MemberCount = 1,
                    AssignedTopics = ["billing"],
                }
            ]));

        var logger = new TestLogger<StreamingAdminService>();
        var service = new StreamingAdminConsumerService(brokerAdminClient, logger, storage);
        service.SetLagCalculator(new LagCalculatorService(storage));

        var result = await service.GetConsumerGroupsAsync(
            new PaginationRequest { Page = 1, PageSize = 10 },
            search: "orders",
            stateFilter: "Rebalancing");

        var expectedLag = await new LagCalculatorService(storage).TotalLagAsync("orders-main");

        Assert.True(result.IsSuccess);
        Assert.Single(result.Value!.Items);
        Assert.Equal("orders-main", result.Value.Items[0].GroupId);
        Assert.Equal(expectedLag, result.Value.Items[0].TotalLag);
    }

    [Fact]
    public async Task GetConsumerGroupsAsync_BrokerAdminUnavailable_LogsWarning_AndReturnsEmptyPage()
    {
        var brokerAdminClient = Substitute.For<IBrokerAdminClient>();
        brokerAdminClient.ListConsumerGroupsAsync(Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromException<IReadOnlyList<ConsumerGroupSummary>>(new InvalidOperationException("admin unavailable")));

        var logger = new TestLogger<StreamingAdminService>();
        var service = new StreamingAdminConsumerService(brokerAdminClient, logger);

        var result = await service.GetConsumerGroupsAsync(new PaginationRequest());

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!.Items);
        Assert.Contains(logger.Entries, entry =>
            entry.Level == Microsoft.Extensions.Logging.LogLevel.Warning &&
            entry.Message.Contains("empty consumer group page", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task GetConsumerGroupDetailAsync_OffsetLookupFailure_LogsWarning_AndReturnsPartialDetail()
    {
        var brokerAdminClient = Substitute.For<IBrokerAdminClient>();
        brokerAdminClient.DescribeConsumerGroupAsync("group-a", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new ConsumerGroupInfo
            {
                GroupId = "group-a",
                State = "Stable",
                Members = new[]
                {
                    new ConsumerGroupMember
                    {
                        MemberId = "member-1",
                        ClientId = "client-1",
                        PartitionAssignments = new[] { ("orders", 0) }
                    }
                }
            }));
        brokerAdminClient.GetCommittedOffsetsAsync("group-a", "orders", Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromException<IReadOnlyList<PartitionOffsetResult>>(new InvalidOperationException("offset lookup failed")));

        var logger = new TestLogger<StreamingAdminService>();
        var service = new StreamingAdminConsumerService(brokerAdminClient, logger);

        var result = await service.GetConsumerGroupDetailAsync("group-a");

        Assert.True(result.IsSuccess);
        Assert.Equal("group-a", result.Value!.GroupId);
        Assert.Equal(1, result.Value.MemberCount);
        Assert.Empty(result.Value.PartitionLags);
        Assert.Contains(logger.Entries, entry =>
            entry.Level == Microsoft.Extensions.Logging.LogLevel.Warning &&
            entry.Message.Contains("partial lag detail", StringComparison.OrdinalIgnoreCase) &&
            entry.Message.Contains("orders", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task GetConsumerGroupDetailAsync_ObservedStateChanges_RecordTimelineAndEarliestOffsets()
    {
        await using var storage = new InMemoryStorageProvider();
        await storage.InitializeAsync();
        await storage.CreateTopicAsync("orders", 1, TopicStorageConfig.Default);
        await storage.AppendAsync("orders", 0, new StoredMessage
        {
            Key = "k1",
            Value = Encoding.UTF8.GetBytes("{}"),
            Timestamp = DateTime.UtcNow,
            EventId = "evt-1",
            EventType = "orders.created",
        });

        var brokerAdminClient = Substitute.For<IBrokerAdminClient>();
        var describeCalls = 0;
        brokerAdminClient.DescribeConsumerGroupAsync("group-a", Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                describeCalls++;
                return Task.FromResult(describeCalls == 1
                    ? new ConsumerGroupInfo
                    {
                        GroupId = "group-a",
                        State = "Empty",
                        Members = []
                    }
                    : new ConsumerGroupInfo
                    {
                        GroupId = "group-a",
                        State = "Stable",
                        Members =
                        [
                            new ConsumerGroupMember
                            {
                                MemberId = "member-1",
                                ClientId = "client-1",
                                ClientHost = "host-a",
                                PartitionAssignments = [("orders", 0)]
                            }
                        ]
                    });
            });
        brokerAdminClient.GetCommittedOffsetsAsync("group-a", "orders", Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<PartitionOffsetResult>>(
            [
                new PartitionOffsetResult
                {
                    Topic = "orders",
                    Partition = 0,
                    CommittedOffset = 0,
                    HighWatermark = 1,
                }
            ]));

        var logger = new TestLogger<StreamingAdminService>();
        var service = new StreamingAdminConsumerService(brokerAdminClient, logger, storage);

        var first = await service.GetConsumerGroupDetailAsync("group-a");
        var second = await service.GetConsumerGroupDetailAsync("group-a");

        Assert.True(first.IsSuccess);
        Assert.True(second.IsSuccess);
        Assert.Equal(["Empty", "Stable"], second.Value!.StateHistory.Select(item => item.State).ToArray());
        Assert.Single(second.Value.PartitionLags);
        Assert.Equal("host-a", second.Value.Members[0].Host);
        Assert.Equal(0, second.Value.PartitionLags[0].StartOffset);
    }
}