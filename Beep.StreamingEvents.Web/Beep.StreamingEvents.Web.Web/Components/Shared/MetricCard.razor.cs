using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Shared;

public sealed partial class MetricCard
{
    [Parameter, EditorRequired] public string  Title      { get; set; } = string.Empty;
    [Parameter, EditorRequired] public string  Value      { get; set; } = string.Empty;
    [Parameter]                 public string? Unit       { get; set; }
    [Parameter]                 public string? Icon       { get; set; }
    [Parameter]                 public Color   Color      { get; set; } = Color.Primary;
    /// <summary>Short secondary label beneath the main value (e.g. "peak: 12.3k").</summary>
    [Parameter]                 public string? SubTitle   { get; set; }
    /// <summary>Positive = trending up, negative = down, 0 or null = stable.</summary>
    [Parameter]                 public int?    Trend      { get; set; }
    /// <summary>Signed percentage change, e.g. 12.5 or -3.2.</summary>
    [Parameter]                 public double? Delta      { get; set; }
    /// <summary>Optional label next to delta, e.g. "vs 1h ago".</summary>
    [Parameter]                 public string? DeltaLabel { get; set; }

    private string TrendIcon => Trend > 0
        ? Icons.Material.Filled.ArrowUpward
        : Trend < 0
            ? Icons.Material.Filled.ArrowDownward
            : Icons.Material.Filled.Remove;

    private Color TrendColor => Trend > 0 ? Color.Success : Trend < 0 ? Color.Error : Color.Default;

    private string ColorCssClass => Color switch
    {
        Color.Success => "color-success",
        Color.Warning => "color-warning",
        Color.Error   => "color-error",
        Color.Info    => "color-info",
        _             => string.Empty
    };

    private string DeltaSign   => Delta.HasValue && Delta > 0 ? "+" : string.Empty;
    private Color  DeltaColor  => Delta.HasValue
        ? (Delta > 2 ? Color.Success : Delta < -2 ? Color.Error : Color.Warning)
        : Color.Default;
}
