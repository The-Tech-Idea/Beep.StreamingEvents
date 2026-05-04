using Beep.StreamingEvents.Web.Web.Components.Pages.Topics;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Xunit;

namespace Beep.StreamingEvents.Web.Tests.Topics;

public sealed class TopicPageHelpersTest
{
    [Fact]
    public void BuildPartitionDistribution_UsesPartitionIdsAndMessageCounts()
    {
        var partitions = new[]
        {
            new PartitionInfoDto { PartitionId = 0, MessageCount = 12 },
            new PartitionInfoDto { PartitionId = 3, MessageCount = 48 }
        };

        var distribution = TopicPageHelpers.BuildPartitionDistribution(partitions);

        Assert.Equal(["P0", "P3"], distribution.Labels);
        Assert.Equal([12d, 48d], distribution.Data);
    }

    [Fact]
    public void FindBusiestPartition_ReturnsHighestCountAndLowestPartitionIdOnTie()
    {
        var partitions = new[]
        {
            new PartitionInfoDto { PartitionId = 4, MessageCount = 90 },
            new PartitionInfoDto { PartitionId = 1, MessageCount = 120 },
            new PartitionInfoDto { PartitionId = 2, MessageCount = 120 }
        };

        var busiest = TopicPageHelpers.FindBusiestPartition(partitions);

        Assert.NotNull(busiest);
        Assert.Equal(1, busiest!.PartitionId);
        Assert.Equal(120, busiest.MessageCount);
    }

    [Theory]
    [InlineData(new[] { "orders", "payments" }, "Delete 2 selected topic(s): orders, payments? This cannot be undone.")]
    [InlineData(new[] { "orders", "payments", "shipments", "audit", "retry" }, "Delete 5 selected topic(s): orders, payments, shipments, audit, and 1 more? This cannot be undone.")]
    public void BuildBulkDeleteMessage_FormatsPreviewAndOverflow(string[] selectedNames, string expected)
    {
        var message = TopicPageHelpers.BuildBulkDeleteMessage(selectedNames);

        Assert.Equal(expected, message);
    }
}