using Beep.StreamingEvents.Web.Web.Components.Pages.Dashboard;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Xunit;

namespace Beep.StreamingEvents.Web.Tests.Dashboard;

public sealed class OverviewPageHelpersTest
{
    [Fact]
    public void GetTimeRangeOption_ReturnsDefaultRange_WhenKeyIsUnknown()
    {
        var range = OverviewPageHelpers.GetTimeRangeOption("not-a-range");

        Assert.Equal(OverviewPageHelpers.Range5Minutes, range.Key);
        Assert.Equal("Raw", range.Resolution);
        Assert.Equal(TimeSpan.FromMinutes(5), range.Window);
    }

    [Fact]
    public void GetTimeRangeOption_MatchesKnownRange_CaseInsensitively()
    {
        var range = OverviewPageHelpers.GetTimeRangeOption("24H");

        Assert.Equal(OverviewPageHelpers.Range24Hours, range.Key);
        Assert.Equal("FiveMinute", range.Resolution);
        Assert.Equal(TimeSpan.FromHours(24), range.Window);
    }

    [Theory]
    [InlineData(512d, "512 B/s")]
    [InlineData(1_536d, "1.5 KB/s")]
    [InlineData(2_097_152d, "2.0 MB/s")]
    [InlineData(3_221_225_472d, "3.0 GB/s")]
    public void FormatBytes_UsesExpectedUnits(double bytesPerSecond, string expected)
    {
        var formatted = OverviewPageHelpers.FormatBytes(bytesPerSecond);

        Assert.Equal(expected, formatted);
    }

    [Theory]
    [InlineData("messages.in rate", "messages_in_rate")]
    [InlineData(" consumer.lag ", "consumer_lag")]
    [InlineData(null, "")]
    public void NormalizeAlertMetric_CanonicalizesMetricNames(string? metric, string expected)
    {
        var normalized = OverviewPageHelpers.NormalizeAlertMetric(metric);

        Assert.Equal(expected, normalized);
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