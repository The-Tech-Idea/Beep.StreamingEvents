using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Services;

/// <summary>
/// Accepts externally-raised alerts and feeds them into the alert pipeline.
/// </summary>
public interface IAlertSink
{
    Task RaiseAsync(string source, string severity, string message, double? metricValue = null, CancellationToken ct = default);
}
