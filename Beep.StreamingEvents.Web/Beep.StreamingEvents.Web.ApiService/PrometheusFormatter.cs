using System.Text;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.ApiService;

/// <summary>
/// Converts a collection of <see cref="StreamMetricDto"/> to Prometheus text exposition format.
/// </summary>
public static class PrometheusFormatter
{
    private const string ContentType = "text/plain; version=0.0.4; charset=utf-8";

    public static string GetContentType() => ContentType;

    /// <summary>Render all metrics as Prometheus text exposition lines.</summary>
    public static string FormatMetrics(IReadOnlyList<StreamMetricDto> metrics)
    {
        if (metrics.Count == 0) return string.Empty;

        var sb = new StringBuilder();

        // Group by metric base-name to emit one HELP/TYPE header per metric family
        var grouped = metrics
            .GroupBy(m => NormalizeName(m.Name))
            .OrderBy(g => g.Key);

        foreach (var group in grouped)
        {
            var metricName = group.Key;
            var first = group.First();

            sb.AppendLine($"# HELP {metricName} {first.Unit} metric for {metricName}");
            sb.AppendLine($"# TYPE {metricName} gauge");

            foreach (var m in group)
            {
                var labels = FormatLabels(m.Labels);
                sb.AppendLine($"{metricName}{labels} {m.Value.ToString("G", System.Globalization.CultureInfo.InvariantCulture)}");
            }
        }

        return sb.ToString();
    }

    private static string NormalizeName(string name)
    {
        // Replace dots and hyphens with underscores; add beep_ prefix
        var normalized = name.Replace('.', '_').Replace('-', '_');
        return $"beep_{normalized}";
    }

    private static string FormatLabels(IReadOnlyDictionary<string, string>? labels)
    {
        if (labels is null || labels.Count == 0) return string.Empty;

        var pairs = string.Join(",", labels.Select(kv =>
            $"{kv.Key}=\"{kv.Value.Replace("\\", "\\\\").Replace("\"", "\\\"")}\""));

        return $"{{{pairs}}}";
    }
}
