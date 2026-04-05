using Microsoft.AspNetCore.Components;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Shared.Observability;

public sealed partial class NodeMetricsPanel
{
    [Parameter] public IReadOnlyList<NodeSummaryDto> Nodes { get; set; } = [];

    private static MudBlazor.Color StatusColor(string status) => status switch
    {
        "Running"  => MudBlazor.Color.Success,
        "Degraded" => MudBlazor.Color.Warning,
        _          => MudBlazor.Color.Error
    };

    private static string FormatUptime(TimeSpan? uptime)
    {
        if (uptime is null) return "—";
        if (uptime.Value.TotalDays >= 1)  return $"{(int)uptime.Value.TotalDays}d {uptime.Value.Hours}h";
        if (uptime.Value.TotalHours >= 1) return $"{(int)uptime.Value.TotalHours}h {uptime.Value.Minutes}m";
        return $"{uptime.Value.Minutes}m";
    }
}
