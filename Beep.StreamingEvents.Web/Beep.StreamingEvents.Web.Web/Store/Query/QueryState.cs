using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Query;

[FeatureState]
public sealed record QueryState
{
    public bool                                IsExecuting        { get; init; }
    public bool                                IsLoading          { get; init; }
    public string?                             Error              { get; init; }
    public QueryResultDto?                     LastResult         { get; init; }
    public ExecutionPlanDto?                   LastPlan           { get; init; }
    public IReadOnlyList<ContinuousQueryDto>?  ContinuousQueries { get; init; }
}
