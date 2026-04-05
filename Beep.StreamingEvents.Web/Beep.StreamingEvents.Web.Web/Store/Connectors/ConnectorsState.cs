using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Connectors;

[FeatureState]
public sealed record ConnectorsState
{
    public bool                                IsLoading   { get; init; }
    public bool                                IsCreating  { get; init; }
    public string?                             Error       { get; init; }
    public IReadOnlyList<ConnectorSummaryDto>?  Items       { get; init; }
    public ConnectorDetailDto?                 Selected    { get; init; }
    public IReadOnlyList<ConnectorTypeDto>?    Types       { get; init; }
}
