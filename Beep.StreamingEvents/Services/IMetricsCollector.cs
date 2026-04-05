using System.Threading;
using System.Threading.Tasks;

namespace TheTechIdea.Beep.StreamandEvents.Services;

/// <summary>
/// Abstracts metrics collection so consumers (e.g. <see cref="AlertManager"/>)
/// depend on the contract rather than the concrete <see cref="MetricsCollector"/>.
/// </summary>
public interface IMetricsCollector
{
    Task<MetricsSnapshot> CollectAsync(CancellationToken ct = default);
}
