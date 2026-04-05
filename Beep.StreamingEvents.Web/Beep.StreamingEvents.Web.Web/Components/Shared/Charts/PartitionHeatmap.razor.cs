using Microsoft.AspNetCore.Components;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Shared.Charts;

public sealed partial class PartitionHeatmap
{
    [Parameter] public IReadOnlyList<StreamMetricDto> Partitions { get; set; } = [];

    private double _maxValue;

    private Dictionary<string, List<StreamMetricDto>> _grouped = [];

    protected override void OnParametersSet()
    {
        _grouped = Partitions
            .Where(p => p.Labels.TryGetValue("topic", out _))
            .GroupBy(p => p.Labels["topic"])
            .OrderBy(g => g.Key)
            .ToDictionary(g => g.Key, g => g.ToList());

        _maxValue = Partitions.Count > 0 ? Partitions.Max(p => p.Value) : 1;
        if (_maxValue == 0) _maxValue = 1;
    }

    private static string GetCellColor(double value, double max)
    {
        var ratio = Math.Clamp(value / max, 0, 1);
        return ratio switch
        {
            >= 0.75 => "#f44336",  // red
            >= 0.50 => "#ff9800",  // orange
            >= 0.25 => "#ffeb3b",  // yellow
            _       => "#4caf50"   // green
        };
    }
}
