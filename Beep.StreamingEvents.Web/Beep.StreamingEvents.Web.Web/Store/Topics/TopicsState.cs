using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Topics;

[FeatureState]
public sealed record TopicsState
{
    public bool                          IsLoading     { get; init; } = false;
    public bool                          IsCreating    { get; init; } = false;
    public bool                          IsDeleting    { get; init; } = false;
    public bool                          IsSavingConfig { get; init; } = false;
    public string?                       Error         { get; init; }
    public PagedResult<TopicSummaryDto>? Items         { get; init; }
    public TopicDetailDto?               SelectedTopic { get; init; }
}
