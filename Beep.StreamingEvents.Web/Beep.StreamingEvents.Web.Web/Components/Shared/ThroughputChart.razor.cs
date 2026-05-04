using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Shared;

public sealed partial class ThroughputChart : ComponentBase
{
    [Parameter] public MetricSeriesDto? MessagesIn  { get; set; }
    [Parameter] public MetricSeriesDto? MessagesOut { get; set; }

    private List<ChartSeries<double>> _series = [];
    private string[] _labels = [];

    private readonly LineChartOptions _options = new()
    {
        ChartPalette = ["#26A69A", "#EC407A"],
        LineStrokeWidth = 2
    };

    protected override void OnParametersSet()
    {
        var timeline = (MessagesIn?.Points ?? [])
            .Concat(MessagesOut?.Points ?? [])
            .Select(point => point.Timestamp)
            .Distinct()
            .OrderBy(timestamp => timestamp)
            .ToArray();

        _labels = BuildLabels(timeline);

        _series = [];
        if (MessagesIn?.Points is { Count: > 0 } messagesIn)
            _series.Add(new ChartSeries<double> { Name = "Messages In/s", Data = AlignSeries(messagesIn, timeline).ToList() });
        if (MessagesOut?.Points is { Count: > 0 } messagesOut)
            _series.Add(new ChartSeries<double> { Name = "Messages Out/s", Data = AlignSeries(messagesOut, timeline).ToList() });
    }

    private static double[] AlignSeries(IReadOnlyList<MetricDataPointDto> points, IReadOnlyList<DateTimeOffset> timeline)
    {
        var valuesByTimestamp = points
            .OrderBy(point => point.Timestamp)
            .GroupBy(point => point.Timestamp)
            .ToDictionary(group => group.Key, group => group.Last().Value);

        return timeline
            .Select(timestamp => valuesByTimestamp.TryGetValue(timestamp, out var value) ? value : 0d)
            .ToArray();
    }

    private static string[] BuildLabels(IReadOnlyList<DateTimeOffset> timeline)
    {
        if (timeline.Count == 0)
            return [];

        var span = timeline[^1] - timeline[0];
        var format = span.TotalDays >= 2
            ? "MMM d"
            : span.TotalHours >= 24
                ? "MMM d HH:mm"
                : span.TotalHours >= 1
                    ? "HH:mm"
                    : "HH:mm:ss";

        return timeline
            .Select(timestamp => timestamp.ToLocalTime().ToString(format))
            .ToArray();
    }
}
