using Beep.StreamingEvents.Web.Web.Components.Pages.Consumers;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Xunit;

namespace Beep.StreamingEvents.Web.Tests.Consumers;

public sealed class ConsumerGroupPageHelpersTest
{
    [Fact]
    public void BuildResetPreview_EarliestUsesStartOffsetsAndAccumulatesReplayCounts()
    {
        var preview = ConsumerGroupPageHelpers.BuildResetPreview(
            [
                new PartitionLagDto { Topic = "orders", Partition = 0, StartOffset = 8, CurrentOffset = 15, EndOffset = 30, Lag = 15 },
                new PartitionLagDto { Topic = "orders", Partition = 1, StartOffset = 12, CurrentOffset = 20, EndOffset = 25, Lag = 5 }
            ],
            new ResetOffsetViewModel { Topic = "orders", Target = "Earliest" });

        Assert.True(preview.CanApply);
        Assert.Equal(2, preview.Rows.Count);
        Assert.Equal(15, preview.TotalReplayed);
        Assert.Equal(0, preview.TotalSkipped);
        Assert.Equal(8, preview.Rows[0].EffectiveTargetOffset);
        Assert.Equal(12, preview.Rows[1].EffectiveTargetOffset);
    }

    [Fact]
    public void BuildResetPreview_SpecificOffsetClampsToAvailableBounds()
    {
        var preview = ConsumerGroupPageHelpers.BuildResetPreview(
            [
                new PartitionLagDto { Topic = "orders", Partition = 0, StartOffset = 10, CurrentOffset = 25, EndOffset = 40, Lag = 15 }
            ],
            new ResetOffsetViewModel { Topic = "orders", Target = "SpecificOffset", Offset = 100 });

        Assert.True(preview.CanApply);
        Assert.True(preview.HasClampWarning);
        Assert.Single(preview.Rows);
        Assert.Equal(100, preview.Rows[0].RequestedTargetOffset);
        Assert.Equal(40, preview.Rows[0].EffectiveTargetOffset);
        Assert.Equal(15, preview.TotalSkipped);
    }
}