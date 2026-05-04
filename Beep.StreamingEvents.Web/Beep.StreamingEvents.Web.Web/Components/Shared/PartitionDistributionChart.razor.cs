using Microsoft.AspNetCore.Components;
using MudBlazor;
using Beep.StreamingEvents.Web.Web.Components.Pages.Topics;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Shared;

public sealed partial class PartitionDistributionChart : ComponentBase
{
    [Parameter] public IReadOnlyList<PartitionInfoDto>? Partitions { get; set; }

    private List<ChartSeries<double>> _series = [];
    private string[] _labels = [];

    private readonly BarChartOptions _options = new()
    {
        ChartPalette = ["#0f766e"],
    };

    protected override void OnParametersSet()
    {
        var distribution = TopicPageHelpers.BuildPartitionDistribution(Partitions);
        _labels = distribution.Labels;

        var data = distribution.Data;
        _series = data.Length > 0
            ? [new ChartSeries<double> { Name = "Messages", Data = data.ToList() }]
            : [];
    }
}