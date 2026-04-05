using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Functions;

[FeatureState]
public sealed record FunctionsState
{
    public bool                                IsLoading   { get; init; }
    public bool                                IsDeploying { get; init; }
    public string?                             Error       { get; init; }
    public IReadOnlyList<FunctionSummaryDto>?  Items       { get; init; }
    public FunctionDetailDto?                  Selected    { get; init; }
}
