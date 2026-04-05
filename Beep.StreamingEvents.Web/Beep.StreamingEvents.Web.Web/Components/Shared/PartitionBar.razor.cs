using Microsoft.AspNetCore.Components;

namespace Beep.StreamingEvents.Web.Web.Components.Shared;

/// <summary>Visual offset fill-level bar for a single partition.</summary>
public sealed partial class PartitionBar
{
    [Parameter, EditorRequired] public int  PartitionId  { get; set; }
    [Parameter, EditorRequired] public long StartOffset  { get; set; }
    [Parameter, EditorRequired] public long EndOffset    { get; set; }
    [Parameter]                 public bool IsLeader     { get; set; }

    private double FillPercent
    {
        get
        {
            var messages = EndOffset - StartOffset;
            if (messages <= 0) return 0;
            // Cap visual at 100%; scale logarithmically to avoid near-empty bars
            var pct = Math.Min(100.0, Math.Log10(messages + 1) / Math.Log10(1_000_001) * 100.0);
            return Math.Round(pct, 1);
        }
    }

    private string FillColor => IsLeader ? "var(--mud-palette-primary)" : "var(--mud-palette-secondary)";

    private string TooltipText =>
        $"Partition {PartitionId} · Start: {StartOffset:N0}  End: {EndOffset:N0}  Messages: {EndOffset - StartOffset:N0}";
}
