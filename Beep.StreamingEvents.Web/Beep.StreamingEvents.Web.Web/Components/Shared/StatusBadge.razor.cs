using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Shared;

public sealed partial class StatusBadge
{
    [Parameter, EditorRequired] public string Status { get; set; } = string.Empty;
    [Parameter]                 public Size   Size   { get; set; } = Size.Small;

    private Color ChipColor => Status?.ToUpperInvariant() switch
    {
        // Healthy / online
        "RUNNING" or "ONLINE" or "ACTIVE" or "ENABLED" or "HEALTHY"
            => Color.Success,

        // Warning / partial
        "DEGRADED" or "LAGGING" or "REBALANCING" or "PAUSED" or "PARTIAL"
            => Color.Warning,

        // Error / offline
        "STOPPED" or "OFFLINE" or "ERROR" or "FAILED" or "CRITICAL"
            => Color.Error,

        // Transitional
        "STARTING" or "CONNECTING" or "INITIALIZING"
            => Color.Info,

        _ => Color.Default
    };

    private Variant ChipVariant => ChipColor == Color.Default
        ? Variant.Outlined
        : Variant.Filled;
}
