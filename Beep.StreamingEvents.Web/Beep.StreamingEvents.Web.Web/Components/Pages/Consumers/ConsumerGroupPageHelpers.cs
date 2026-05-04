using TheTechIdea.Beep.StreamandEvents;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Consumers;

public static class ConsumerGroupPageHelpers
{
    public static string DisplayState(string? state) => NormalizeState(state);

    public static Color StateColor(string? state) => NormalizeState(state) switch
    {
        "Stable" => Color.Success,
        "Rebalancing" => Color.Warning,
        "Dead" => Color.Error,
        "Empty" => Color.Default,
        _ => Color.Default,
    };

    public static ConsumerOffsetResetPreviewResult BuildResetPreview(
        IReadOnlyList<PartitionLagDto>? partitionLags,
        ResetOffsetViewModel? model)
    {
        if (partitionLags is not { Count: > 0 })
            return new ConsumerOffsetResetPreviewResult { ValidationMessage = "No partition offsets are available for this consumer group yet." };

        if (model is null || string.IsNullOrWhiteSpace(model.Topic))
            return new ConsumerOffsetResetPreviewResult { ValidationMessage = "Select a topic to preview the offset reset impact." };

        if (string.Equals(model.Target, nameof(OffsetResetTarget.Timestamp), StringComparison.OrdinalIgnoreCase))
            return new ConsumerOffsetResetPreviewResult { ValidationMessage = "Timestamp-based previews are not available in the current admin UI." };

        if (string.Equals(model.Target, nameof(OffsetResetTarget.SpecificOffset), StringComparison.OrdinalIgnoreCase) && model.Offset is null)
            return new ConsumerOffsetResetPreviewResult { ValidationMessage = "Enter a specific offset to preview this reset." };

        var rows = new List<ConsumerOffsetResetPreviewRow>();
        long totalReplayed = 0;
        long totalSkipped = 0;
        var hasClampWarning = false;

        foreach (var partition in partitionLags
            .Where(partition => string.Equals(partition.Topic, model.Topic, StringComparison.OrdinalIgnoreCase))
            .OrderBy(partition => partition.Partition))
        {
            var requestedTarget = ResolveRequestedTarget(partition, model);
            var effectiveTarget = Math.Clamp(requestedTarget, partition.StartOffset, partition.EndOffset);
            var replayed = Math.Max(0, partition.CurrentOffset - effectiveTarget);
            var skipped = Math.Max(0, effectiveTarget - partition.CurrentOffset);

            totalReplayed += replayed;
            totalSkipped += skipped;
            hasClampWarning |= effectiveTarget != requestedTarget;

            rows.Add(new ConsumerOffsetResetPreviewRow
            {
                Topic = partition.Topic,
                Partition = partition.Partition,
                StartOffset = partition.StartOffset,
                CurrentOffset = partition.CurrentOffset,
                EndOffset = partition.EndOffset,
                RequestedTargetOffset = requestedTarget,
                EffectiveTargetOffset = effectiveTarget,
                ReplayedCount = replayed,
                SkippedCount = skipped,
                WasClamped = effectiveTarget != requestedTarget,
            });
        }

        if (rows.Count == 0)
            return new ConsumerOffsetResetPreviewResult { ValidationMessage = "The selected topic is not assigned to this consumer group." };

        return new ConsumerOffsetResetPreviewResult
        {
            Rows = rows,
            TotalReplayed = totalReplayed,
            TotalSkipped = totalSkipped,
            HasClampWarning = hasClampWarning,
        };
    }

    public static string NormalizeState(string? state)
    {
        if (string.IsNullOrWhiteSpace(state))
            return "Unknown";

        if (state.Contains("rebalanc", StringComparison.OrdinalIgnoreCase))
            return "Rebalancing";

        return state;
    }

    private static long ResolveRequestedTarget(PartitionLagDto partition, ResetOffsetViewModel model)
    {
        if (string.Equals(model.Target, nameof(OffsetResetTarget.Latest), StringComparison.OrdinalIgnoreCase))
            return partition.EndOffset;

        if (string.Equals(model.Target, nameof(OffsetResetTarget.SpecificOffset), StringComparison.OrdinalIgnoreCase))
            return model.Offset ?? partition.CurrentOffset;

        return partition.StartOffset;
    }
}

public sealed record ConsumerOffsetResetPreviewResult
{
    public IReadOnlyList<ConsumerOffsetResetPreviewRow> Rows { get; init; } = [];
    public string? ValidationMessage { get; init; }
    public long TotalReplayed { get; init; }
    public long TotalSkipped { get; init; }
    public bool HasClampWarning { get; init; }

    public bool CanApply => string.IsNullOrWhiteSpace(ValidationMessage) && Rows.Count > 0;
}

public sealed record ConsumerOffsetResetPreviewRow
{
    public string Topic { get; init; } = string.Empty;
    public int Partition { get; init; }
    public long StartOffset { get; init; }
    public long CurrentOffset { get; init; }
    public long EndOffset { get; init; }
    public long RequestedTargetOffset { get; init; }
    public long EffectiveTargetOffset { get; init; }
    public long ReplayedCount { get; init; }
    public long SkippedCount { get; init; }
    public bool WasClamped { get; init; }
}