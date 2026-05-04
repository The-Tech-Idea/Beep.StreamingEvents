using Beep.StreamingEvents.Web.Web.Components.Pages.Dashboard;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Xunit;

namespace Beep.StreamingEvents.Web.Tests.Dashboard;

public sealed class OverviewPageHelpersTest
{
    [Fact]
    public void NormalizeWidgetPreferences_AppendsMissingDefaults_AndIgnoresUnknownWidgets()
    {
        var widgets = OverviewPageHelpers.NormalizeWidgetPreferences(
        [
            new OverviewWidgetPreference { Id = OverviewPageHelpers.TopologyWidgetId, IsVisible = false },
            new OverviewWidgetPreference { Id = "unknown-widget", IsVisible = true },
            new OverviewWidgetPreference { Id = OverviewPageHelpers.TopologyWidgetId, IsVisible = true }
        ]);

        Assert.Collection(
            widgets,
            widget =>
            {
                Assert.Equal(OverviewPageHelpers.TopologyWidgetId, widget.Id);
                Assert.False(widget.IsVisible);
            },
            widget => Assert.Equal(OverviewPageHelpers.PrimaryMetricsWidgetId, widget.Id),
            widget => Assert.Equal(OverviewPageHelpers.HealthMetricsWidgetId, widget.Id),
            widget => Assert.Equal(OverviewPageHelpers.ThroughputWidgetId, widget.Id));
    }

    [Fact]
    public void MoveWidget_ReordersDraggedWidget_BeforeDropTarget()
    {
        var widgets = OverviewPageHelpers.MoveWidget(
            OverviewPageHelpers.DefaultWidgetPreferences,
            OverviewPageHelpers.ThroughputWidgetId,
            OverviewPageHelpers.HealthMetricsWidgetId);

        Assert.Collection(
            widgets,
            widget => Assert.Equal(OverviewPageHelpers.PrimaryMetricsWidgetId, widget.Id),
            widget => Assert.Equal(OverviewPageHelpers.ThroughputWidgetId, widget.Id),
            widget => Assert.Equal(OverviewPageHelpers.HealthMetricsWidgetId, widget.Id),
            widget => Assert.Equal(OverviewPageHelpers.TopologyWidgetId, widget.Id));
    }

    [Fact]
    public void SetWidgetVisibility_UpdatesRequestedWidget_AndLeavesOthersUntouched()
    {
        var widgets = OverviewPageHelpers.SetWidgetVisibility(
            OverviewPageHelpers.DefaultWidgetPreferences,
            OverviewPageHelpers.HealthMetricsWidgetId,
            false);

        Assert.Collection(
            widgets,
            widget =>
            {
                Assert.Equal(OverviewPageHelpers.PrimaryMetricsWidgetId, widget.Id);
                Assert.True(widget.IsVisible);
            },
            widget =>
            {
                Assert.Equal(OverviewPageHelpers.HealthMetricsWidgetId, widget.Id);
                Assert.False(widget.IsVisible);
            },
            widget =>
            {
                Assert.Equal(OverviewPageHelpers.TopologyWidgetId, widget.Id);
                Assert.True(widget.IsVisible);
            },
            widget =>
            {
                Assert.Equal(OverviewPageHelpers.ThroughputWidgetId, widget.Id);
                Assert.True(widget.IsVisible);
            });
    }

    [Fact]
    public void ShiftWidget_MovesWidgetOneSlotTowardRequestedDirection()
    {
        var widgets = OverviewPageHelpers.ShiftWidget(
            OverviewPageHelpers.DefaultWidgetPreferences,
            OverviewPageHelpers.ThroughputWidgetId,
            -1);

        Assert.Collection(
            widgets,
            widget => Assert.Equal(OverviewPageHelpers.PrimaryMetricsWidgetId, widget.Id),
            widget => Assert.Equal(OverviewPageHelpers.HealthMetricsWidgetId, widget.Id),
            widget => Assert.Equal(OverviewPageHelpers.ThroughputWidgetId, widget.Id),
            widget => Assert.Equal(OverviewPageHelpers.TopologyWidgetId, widget.Id));
    }

    [Fact]
    public void BuildHistoryQuery_UsesExpectedWindowAndResolution_For24HourRange()
    {
        var now = new DateTimeOffset(2026, 4, 12, 13, 0, 0, TimeSpan.Zero);

        var query = OverviewPageHelpers.BuildHistoryQuery(
            "messages_in_per_sec",
            OverviewPageHelpers.Range24Hours,
            now);

        Assert.Equal("messages_in_per_sec", query.MetricName);
        Assert.Equal(now.AddHours(-24), query.From);
        Assert.Equal(now, query.To);
        Assert.Equal("FiveMinute", query.Resolution);
    }

    [Fact]
    public void MapHistorySeries_OrdersPointsChronologically_AndPreservesMetricName()
    {
        var history = new MetricHistoryDto
        {
            MetricName = "messages_out_per_sec",
            Points =
            [
                new MetricDataPointDto
                {
                    Timestamp = new DateTimeOffset(2026, 4, 12, 13, 10, 0, TimeSpan.Zero),
                    Value = 18,
                },
                new MetricDataPointDto
                {
                    Timestamp = new DateTimeOffset(2026, 4, 12, 13, 0, 0, TimeSpan.Zero),
                    Value = 12,
                },
                new MetricDataPointDto
                {
                    Timestamp = new DateTimeOffset(2026, 4, 12, 13, 5, 0, TimeSpan.Zero),
                    Value = 15,
                },
            ]
        };

        var series = OverviewPageHelpers.MapHistorySeries(history);

        Assert.Equal("messages_out_per_sec", series.MetricName);
        Assert.Equal(3, series.Points.Count);
        Assert.Equal(new DateTimeOffset(2026, 4, 12, 13, 0, 0, TimeSpan.Zero), series.Points[0].Timestamp);
        Assert.Equal(new DateTimeOffset(2026, 4, 12, 13, 5, 0, TimeSpan.Zero), series.Points[1].Timestamp);
        Assert.Equal(new DateTimeOffset(2026, 4, 12, 13, 10, 0, TimeSpan.Zero), series.Points[2].Timestamp);
    }
}