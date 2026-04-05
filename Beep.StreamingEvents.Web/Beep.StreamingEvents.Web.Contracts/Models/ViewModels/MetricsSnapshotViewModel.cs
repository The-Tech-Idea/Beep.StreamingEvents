using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Contracts.Models.ViewModels;

/// <summary>Push payload containing the latest metrics snapshot for all monitored streams.</summary>
public sealed record MetricsSnapshotViewModel
{
    public required IReadOnlyList<StreamMetricDto> Metrics  { get; init; }
    public          DateTimeOffset                 At       { get; init; } = DateTimeOffset.UtcNow;
}
