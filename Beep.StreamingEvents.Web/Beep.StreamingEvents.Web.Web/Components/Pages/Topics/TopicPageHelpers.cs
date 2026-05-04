using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Topics;

public static class TopicPageHelpers
{
    public static TopicPartitionDistributionModel BuildPartitionDistribution(IReadOnlyList<PartitionInfoDto>? partitions)
    {
        var items = partitions ?? [];
        return new TopicPartitionDistributionModel(
            items.Select(partition => $"P{partition.PartitionId}").ToArray(),
            items.Select(partition => (double)partition.MessageCount).ToArray());
    }

    public static PartitionInfoDto? FindBusiestPartition(IReadOnlyList<PartitionInfoDto>? partitions)
        => (partitions ?? [])
            .OrderByDescending(partition => partition.MessageCount)
            .ThenBy(partition => partition.PartitionId)
            .FirstOrDefault();

    public static string BuildBulkDeleteMessage(IReadOnlyList<string> selectedNames)
    {
        if (selectedNames is null || selectedNames.Count == 0)
            return string.Empty;

        var preview = string.Join(", ", selectedNames.Take(4));
        return selectedNames.Count <= 4
            ? $"Delete {selectedNames.Count} selected topic(s): {preview}? This cannot be undone."
            : $"Delete {selectedNames.Count} selected topic(s): {preview}, and {selectedNames.Count - 4} more? This cannot be undone.";
    }
}

public sealed record TopicPartitionDistributionModel(string[] Labels, double[] Data);