using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Services.Metrics;

/// <summary>
/// Provides topic-level metric aggregation logic extracted from <c>MetricsDashboard.razor.cs</c>.
/// The <see cref="TopicMetricRow"/> record is defined here so it is accessible from the Razor markup.
/// </summary>
public interface IMetricsDomainService
{
    IReadOnlyList<TopicMetricRow> BuildTopicRows(IReadOnlyList<StreamMetricDto> metrics);
}

public sealed class MetricsDomainService : IMetricsDomainService
{
    public IReadOnlyList<TopicMetricRow> BuildTopicRows(IReadOnlyList<StreamMetricDto> metrics)
        => metrics
            .Where(m => m.Labels.TryGetValue("topic", out _))
            .GroupBy(m => m.Labels["topic"])
            .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .Select(g => new TopicMetricRow(
                g.Key,
                g.Where(m => m.Name.EndsWith(".published", StringComparison.OrdinalIgnoreCase)).Sum(m => m.Value),
                g.Where(m => m.Name.EndsWith(".consumed", StringComparison.OrdinalIgnoreCase)).Sum(m => m.Value),
                g.Where(m => m.Name.EndsWith(".lag", StringComparison.OrdinalIgnoreCase)).Sum(m => m.Value)))
            .ToList();
}

/// <summary>Per-topic metric summary row for the Metrics Dashboard table.</summary>
public sealed record TopicMetricRow(string TopicName, double Published, double Consumed, double Lag);
