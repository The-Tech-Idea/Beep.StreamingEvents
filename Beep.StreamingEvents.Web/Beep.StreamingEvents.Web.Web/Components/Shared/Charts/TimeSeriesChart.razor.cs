using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Shared.Charts;

public sealed partial class TimeSeriesChart
{
    [Parameter] public string           Title  { get; set; } = string.Empty;
    [Parameter] public string           Height { get; set; } = "200px";
    [Parameter] public string[]         Labels { get; set; } = [];
    [Parameter] public List<ChartSeries> Series { get; set; } = [];
    [Parameter] public string           YAxisLabel { get; set; } = string.Empty;
    [Parameter] public int              MaxDataPoints { get; set; } = 60;

    private readonly ChartOptions _options = new()
    {
        YAxisLines = true,
        XAxisLines = false,
        LineStrokeWidth = 2
    };
}
