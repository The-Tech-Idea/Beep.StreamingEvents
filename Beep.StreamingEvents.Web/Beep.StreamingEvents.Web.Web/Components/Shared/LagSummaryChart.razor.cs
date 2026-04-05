using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Shared;

public sealed partial class LagSummaryChart : ComponentBase
{
    [Parameter] public IReadOnlyList<PartitionLagDto>? Lags { get; set; }

    private List<ChartSeries> _series = [];
    private string[] _labels = [];

    private readonly ChartOptions _options = new()
    {
        ChartPalette = ["#f59e0b"],
        YAxisRequireZeroPoint = true,
        MaxNumYAxisTicks = 6
    };

    protected override void OnParametersSet()
    {
        _labels = (Lags ?? []).Select(p => $"{p.Topic}:{p.Partition}").ToArray();
        var data = (Lags ?? []).Select(p => (double)p.Lag).ToArray();
        _series = data.Length > 0
            ? [new ChartSeries { Name = "Lag", Data = data }]
            : [];
    }
}
