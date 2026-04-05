using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Models.ViewModels;
using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Consumers;

[FeatureState]
public sealed record ConsumersState
{
    public bool                                   IsLoading       { get; init; } = false;
    public bool                                   IsResettingOffset { get; init; } = false;
    public string?                                Error           { get; init; }
    public PagedResult<ConsumerGroupSummaryDto>?  Groups          { get; init; }
    public ConsumerGroupDetailDto?                SelectedGroup   { get; init; }
    public IReadOnlyList<ConsumerLagUpdateViewModel> LiveLagUpdates { get; init; } = [];
}
