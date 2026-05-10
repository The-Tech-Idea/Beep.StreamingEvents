using Beep.StreamingEvents.Web.Web.Constants;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Dashboard;

public static class OverviewPageHelpers
{
    public const string Range5Minutes = "5m";
    public const string Range1Hour = "1h";
    public const string Range24Hours = "24h";
    public const string Range7Days = "7d";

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

    public static IReadOnlyList<OverviewTimeRangeOption> TimeRanges => _timeRanges;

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
            : metric.Trim().Replace('.', '_').Replace(' ', '_').ToLowerInvariant();
}

public sealed record OverviewTimeRangeOption
{
    public string Key { get; init; } = string.Empty;
    public string Label { get; init; } = string.Empty;
    public string Subtitle { get; init; } = string.Empty;
    public TimeSpan Window { get; init; }
    public string Resolution { get; init; } = string.Empty;
}