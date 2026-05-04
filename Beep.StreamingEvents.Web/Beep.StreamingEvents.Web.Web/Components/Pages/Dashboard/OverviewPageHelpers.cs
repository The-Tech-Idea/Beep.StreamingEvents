using Beep.StreamingEvents.Web.Web.Constants;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Dashboard;

public static class OverviewPageHelpers
{
    public const string WidgetStorageKey = "beep.dashboard.overview.widgets";

    public const string PrimaryMetricsWidgetId = "traffic-snapshot";
    public const string HealthMetricsWidgetId = "health-snapshot";
    public const string TopologyWidgetId = "broker-topology";
    public const string ThroughputWidgetId = "throughput-chart";

    public const string Range5Minutes = "5m";
    public const string Range1Hour = "1h";
    public const string Range24Hours = "24h";
    public const string Range7Days = "7d";

    private static readonly IReadOnlyList<OverviewWidgetDefinition> _widgetDefinitions =
    [
        new()
        {
            Id = PrimaryMetricsWidgetId,
            Title = "Traffic Snapshot",
            Description = "Core volume, node, and ingress metrics for the cluster.",
            IsVisibleByDefault = true,
        },
        new()
        {
            Id = HealthMetricsWidgetId,
            Title = "Health Snapshot",
            Description = "Replication, leader, and partition health indicators.",
            IsVisibleByDefault = true,
        },
        new()
        {
            Id = TopologyWidgetId,
            Title = "Broker Topology",
            Description = "Broker role, status, CPU, and memory across the cluster.",
            IsVisibleByDefault = true,
        },
        new()
        {
            Id = ThroughputWidgetId,
            Title = "Throughput History",
            Description = "Historical ingress and egress throughput for the selected window.",
            IsVisibleByDefault = true,
        }
    ];

    private static readonly IReadOnlyList<OverviewWidgetPreference> _defaultWidgetPreferences = _widgetDefinitions
        .Select(definition => new OverviewWidgetPreference { Id = definition.Id, IsVisible = definition.IsVisibleByDefault })
        .ToArray();

    private static readonly IReadOnlyList<OverviewTimeRangeOption> _timeRanges =
    [
        new()
        {
            Key = Range5Minutes,
            Label = "Last 5 minutes",
            Subtitle = "Last 5 minutes",
            Window = TimeSpan.FromMinutes(5),
            Resolution = "Raw",
        },
        new()
        {
            Key = Range1Hour,
            Label = "Last hour",
            Subtitle = "Last 1 hour",
            Window = TimeSpan.FromHours(1),
            Resolution = "Raw",
        },
        new()
        {
            Key = Range24Hours,
            Label = "Last 24 hours",
            Subtitle = "Last 24 hours",
            Window = TimeSpan.FromHours(24),
            Resolution = "FiveMinute",
        },
        new()
        {
            Key = Range7Days,
            Label = "Last 7 days",
            Subtitle = "Last 7 days",
            Window = TimeSpan.FromDays(7),
            Resolution = "Hour",
        }
    ];

    public static IReadOnlyList<OverviewWidgetDefinition> WidgetDefinitions => _widgetDefinitions;

    public static IReadOnlyList<OverviewWidgetPreference> DefaultWidgetPreferences => _defaultWidgetPreferences;

    public static IReadOnlyList<OverviewTimeRangeOption> TimeRanges => _timeRanges;

    public static OverviewWidgetDefinition GetWidgetDefinition(string? widgetId)
        => _widgetDefinitions.FirstOrDefault(definition =>
               string.Equals(definition.Id, widgetId, StringComparison.OrdinalIgnoreCase))
           ?? _widgetDefinitions[0];

    public static IReadOnlyList<OverviewWidgetPreference> NormalizeWidgetPreferences(
        IEnumerable<OverviewWidgetPreference>? preferences)
    {
        var normalized = new List<OverviewWidgetPreference>(_widgetDefinitions.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var preference in preferences ?? [])
        {
            if (string.IsNullOrWhiteSpace(preference.Id))
                continue;

            var definition = _widgetDefinitions.FirstOrDefault(candidate =>
                string.Equals(candidate.Id, preference.Id, StringComparison.OrdinalIgnoreCase));

            if (definition is null || !seen.Add(definition.Id))
                continue;

            normalized.Add(new OverviewWidgetPreference
            {
                Id = definition.Id,
                IsVisible = preference.IsVisible,
            });
        }

        foreach (var definition in _widgetDefinitions)
        {
            if (seen.Add(definition.Id))
            {
                normalized.Add(new OverviewWidgetPreference
                {
                    Id = definition.Id,
                    IsVisible = definition.IsVisibleByDefault,
                });
            }
        }

        return normalized;
    }

    public static IReadOnlyList<OverviewWidgetPreference> MoveWidget(
        IEnumerable<OverviewWidgetPreference>? preferences,
        string draggedWidgetId,
        string targetWidgetId)
    {
        var normalized = NormalizeWidgetPreferences(preferences).ToList();
        var draggedIndex = normalized.FindIndex(widget => string.Equals(widget.Id, draggedWidgetId, StringComparison.OrdinalIgnoreCase));
        var targetIndex = normalized.FindIndex(widget => string.Equals(widget.Id, targetWidgetId, StringComparison.OrdinalIgnoreCase));

        if (draggedIndex < 0 || targetIndex < 0 || draggedIndex == targetIndex)
            return normalized;

        var draggedWidget = normalized[draggedIndex];
        normalized.RemoveAt(draggedIndex);

        if (draggedIndex < targetIndex)
            targetIndex--;

        normalized.Insert(targetIndex, draggedWidget);
        return normalized;
    }

    public static IReadOnlyList<OverviewWidgetPreference> ShiftWidget(
        IEnumerable<OverviewWidgetPreference>? preferences,
        string widgetId,
        int direction)
    {
        var normalized = NormalizeWidgetPreferences(preferences).ToList();
        var index = normalized.FindIndex(widget => string.Equals(widget.Id, widgetId, StringComparison.OrdinalIgnoreCase));

        if (index < 0)
            return normalized;

        var targetIndex = Math.Clamp(index + direction, 0, normalized.Count - 1);
        if (targetIndex == index)
            return normalized;

        var widget = normalized[index];
        normalized.RemoveAt(index);
        normalized.Insert(targetIndex, widget);
        return normalized;
    }

    public static IReadOnlyList<OverviewWidgetPreference> SetWidgetVisibility(
        IEnumerable<OverviewWidgetPreference>? preferences,
        string widgetId,
        bool isVisible)
        => NormalizeWidgetPreferences(preferences)
            .Select(widget => string.Equals(widget.Id, widgetId, StringComparison.OrdinalIgnoreCase)
                ? widget with { IsVisible = isVisible }
                : widget)
            .ToArray();

    public static OverviewTimeRangeOption GetTimeRangeOption(string? rangeKey)
        => _timeRanges.FirstOrDefault(range => string.Equals(range.Key, rangeKey, StringComparison.OrdinalIgnoreCase))
           ?? _timeRanges[0];

    public static MetricHistoryQueryDto BuildHistoryQuery(string metricName, string? rangeKey, DateTimeOffset now)
    {
        var range = GetTimeRangeOption(rangeKey);

        return new MetricHistoryQueryDto
        {
            MetricName = metricName,
            From = now - range.Window,
            To = now,
            Resolution = range.Resolution,
        };
    }

    public static MetricSeriesDto MapHistorySeries(MetricHistoryDto? history)
    {
        var orderedPoints = (history?.Points ?? [])
            .OrderBy(point => point.Timestamp)
            .ToArray();

        return new MetricSeriesDto
        {
            MetricName = history?.MetricName ?? string.Empty,
            Points = orderedPoints,
        };
    }

    // ── Display format helpers (shared with Overview.razor template) ──────────

    public static string FormatBytes(double bytes) => (long)bytes switch
    {
        >= 1_073_741_824 => $"{bytes / 1_073_741_824.0:F1} GB/s",
        >= 1_048_576     => $"{bytes / 1_048_576.0:F1} MB/s",
        >= 1_024         => $"{bytes / 1_024.0:F1} KB/s",
        _                => $"{(long)bytes} B/s"
    };

    public static string FormatCount(double count) => (long)count switch
    {
        >= 1_000_000 => $"{count / 1_000_000.0:F1}M",
        >= 1_000     => $"{count / 1_000.0:F1}k",
        _            => ((long)count).ToString()
    };

    public static string FormatAlertMetric(string metric)
        => NormalizeAlertMetric(metric) switch
        {
            "consumer_lag"         => "Consumer Lag",
            "messages_in_rate"     => "Messages In Rate",
            "messages_out_rate"    => "Messages Out Rate",
            "error_rate"           => "Error Rate",
            "partition_throughput" => "Partition Throughput",
            var fallback           => fallback.Replace('_', ' '),
        };

    public static string FormatAlertOperator(string alertOperator)
        => alertOperator.Trim().ToLowerInvariant() switch
        {
            ">" or "gt"   => ">",
            ">=" or "gte" => ">=",
            "<" or "lt"   => "<",
            "<=" or "lte" => "<=",
            _             => alertOperator,
        };

    public static string FormatAlertDuration(string duration)
        => duration.Trim().ToUpperInvariant() switch
        {
            "PT1M"  => "1 min",
            "PT5M"  => "5 min",
            "PT15M" => "15 min",
            "PT30M" => "30 min",
            "PT1H"  => "1 hr",
            _       => duration,
        };

    public static string FormatAlertThreshold(double threshold)
        => Math.Abs(threshold % 1d) < 0.0001d
            ? threshold.ToString("N0")
            : threshold.ToString("0.##");

    public static Color GetAlertSeverityColor(string severity)
        => severity.Trim().ToLowerInvariant() switch
        {
            "critical"          => Color.Error,
            "warning" or "warn" => Color.Warning,
            "info"              => Color.Info,
            _                   => Color.Default,
        };

    public static string NormalizeAlertMetric(string? metric)
        => string.IsNullOrWhiteSpace(metric)
            ? string.Empty
            : metric.Replace('.', '_').Replace(' ', '_').Trim().ToLowerInvariant();
}

public sealed record OverviewWidgetDefinition
{
    public string Id { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public bool IsVisibleByDefault { get; init; } = true;
}

public sealed record OverviewWidgetPreference
{
    public string Id { get; init; } = string.Empty;
    public bool IsVisible { get; init; } = true;
}

public sealed record OverviewTimeRangeOption
{
    public string Key { get; init; } = string.Empty;
    public string Label { get; init; } = string.Empty;
    public string Subtitle { get; init; } = string.Empty;
    public TimeSpan Window { get; init; }
    public string Resolution { get; init; } = string.Empty;
}