using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Shared;

public sealed partial class ThroughputChart : ComponentBase
{
    [Parameter] public MetricSeriesDto? MessagesIn  { get; set; }
    [Parameter] public MetricSeriesDto? MessagesOut { get; set; }

    private List<ChartSeries> _series = [];
    private string[] _labels = [];

    private readonly ChartOptions _options = new()
    {
        ChartPalette = ["#26A69A", "#EC407A"],
        YAxisRequireZeroPoint = true,
        MaxNumYAxisTicks = 5,
        LineStrokeWidth = 2
    };

    protected override void OnParametersSet()
    {
        var source = MessagesIn ?? MessagesOut;
        _labels = source?.Points.Select(p => p.Timestamp.ToLocalTime().ToString("HH:mm:ss")).ToArray() ?? [];

        _series = [];
        if (MessagesIn?.Points is { Count: > 0 })
            _series.Add(new ChartSeries { Name = "Messages In/s", Data = MessagesIn.Points.Select(p => p.Value).ToArray() });
        if (MessagesOut?.Points is { Count: > 0 })
            _series.Add(new ChartSeries { Name = "Messages Out/s", Data = MessagesOut.Points.Select(p => p.Value).ToArray() });
    }
}
