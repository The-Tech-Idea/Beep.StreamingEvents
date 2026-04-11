using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NSubstitute;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Consumers;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Xunit;

namespace TheTechIdea.Beep.StreamandEvents.Tests.ExampleRegressions;

[Trait("Category", "ExampleRegression")]
public sealed class AdminConsumerReliabilityRegressionTest
{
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
}