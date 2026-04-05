using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Microsoft.AspNetCore.Components;

namespace Beep.StreamingEvents.Web.Web.Components.Shared;

public sealed partial class NodeCard
{
    [Parameter, EditorRequired] public NodeSummaryDto Node { get; set; } = default!;

    private static string FormatUptime(TimeSpan? uptime)
    {
        if (uptime is null) return "—";
        if (uptime.Value.TotalDays >= 1)
            return $"{(int)uptime.Value.TotalDays}d {uptime.Value.Hours}h";
        if (uptime.Value.TotalHours >= 1)
            return $"{(int)uptime.Value.TotalHours}h {uptime.Value.Minutes}m";
        return $"{uptime.Value.Minutes}m {uptime.Value.Seconds}s";
    }
    private string CpuFillClass => Node.CpuPercent switch
    {
        { } v when v >= 80 => "error",
        { } v when v >= 60 => "warning",
        _                  => string.Empty
    };

    private string MemFillClass => Node.MemoryPercent switch
    {
        { } v when v >= 85 => "error",
        { } v when v >= 70 => "warning",
        _                  => string.Empty
    };}
