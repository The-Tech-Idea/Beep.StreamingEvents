using System.Text;

namespace TheTechIdea.Beep.StreamandEvents.Services;

/// <summary>
/// Exports a <see cref="MetricsSnapshot"/> as Prometheus text/plain 0.0.4 format.
/// </summary>
public sealed class PrometheusExporter
{
    public string Export(MetricsSnapshot s)
    {
        var sb  = new StringBuilder();
        var lbl = $"{{node=\"{Escape(s.NodeId)}\"}}";

        Gauge(sb, "beep_messages_in_total",      "Total messages produced",          s.TotalMessagesIn,      lbl);
        Gauge(sb, "beep_messages_out_total",     "Total messages consumed",          s.TotalMessagesOut,     lbl);
        Gauge(sb, "beep_pending_messages",       "Messages pending delivery",        s.PendingMessages,      lbl);
        Gauge(sb, "beep_stored_bytes",           "Bytes stored in all partitions",   s.StoredBytes,          lbl);
        Gauge(sb, "beep_topic_count",            "Number of topics",                 s.TopicCount,           lbl);
        Gauge(sb, "beep_active_consumer_groups", "Active consumer groups",           s.ActiveConsumerGroups, lbl);
        Gauge(sb, "beep_total_nodes",            "Total cluster nodes",              s.TotalNodes,           lbl);
        Gauge(sb, "beep_healthy_nodes",          "Healthy cluster nodes",            s.HealthyNodes,         lbl);
        Gauge(sb, "beep_faulted_nodes",          "Faulted cluster nodes",            s.FaultedNodes,         lbl);
        Gauge(sb, "beep_outbox_pending",         "Outbox records awaiting dispatch", s.OutboxPending,        lbl);
        Gauge(sb, "beep_dlq_total",              "Dead-letter messages in all DLQs", s.DlqTotal,             lbl);
        Gauge(sb, "beep_uptime_seconds",         "Node uptime seconds",              (long)s.Uptime.TotalSeconds, lbl);
        return sb.ToString();
    }

    private static void Gauge(StringBuilder sb, string name, string help, long value, string labels)
    {
        sb.AppendLine($"# HELP {name} {help}");
        sb.AppendLine($"# TYPE {name} gauge");
        sb.AppendLine($"{name}{labels} {value}");
    }

    private static string Escape(string s) =>
        s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n");
}
