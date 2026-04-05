using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TheTechIdea.Beep.StreamandEvents;

namespace TheTechIdea.Beep.StreamandEvents.Health;

/// <summary>
/// Reports DLQ health: warns when any dead-letter messages are present.
/// </summary>
public sealed class DlqHealthContributor : IHealthContributor
{
    private readonly IDlqReprocessor? _dlq;
    private readonly IStreamStorageProvider? _storage;

    public string Name => "DLQ";

    public DlqHealthContributor(
        IDlqReprocessor? dlq = null,
        IStreamStorageProvider? storage = null)
    {
        _dlq     = dlq;
        _storage = storage;
    }

    public async Task<HealthCheckResult> CheckAsync(CancellationToken ct = default)
    {
        if (_dlq == null || _storage == null)
            return new HealthCheckResult(HealthStatus.Healthy, "DLQ not configured");
        try
        {
            var topics    = await _storage.ListTopicsAsync(ct).ConfigureAwait(false);
            var dlqTopics = topics.Where(t => t.EndsWith(".dlq", StringComparison.OrdinalIgnoreCase)).ToList();

            if (dlqTopics.Count == 0)
                return new HealthCheckResult(HealthStatus.Healthy, "No DLQ topics");

            long total = 0;
            foreach (var t in dlqTopics)
                total += await _dlq.GetDlqDepthAsync(t, ct).ConfigureAwait(false);

            var status = total > 0 ? HealthStatus.Warning : HealthStatus.Healthy;
            var detail = total == 0
                ? $"{dlqTopics.Count} DLQ topic{(dlqTopics.Count == 1 ? "" : "s")}, empty"
                : $"{total:N0} dead-letter message{(total == 1 ? "" : "s")} across {dlqTopics.Count} topic{(dlqTopics.Count == 1 ? "" : "s")}";

            return new HealthCheckResult(status, detail);
        }
        catch (Exception ex)
        {
            return new HealthCheckResult(HealthStatus.Unhealthy, ex.Message);
        }
    }
}
