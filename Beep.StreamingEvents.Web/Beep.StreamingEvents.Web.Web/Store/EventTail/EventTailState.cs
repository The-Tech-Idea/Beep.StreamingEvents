using Beep.StreamingEvents.Web.Contracts.Models.ViewModels;
using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.EventTail;

[FeatureState]
public sealed record EventTailState
{
    public IReadOnlyList<EventTailEntryViewModel> Entries  { get; init; } = [];
    public bool                                   IsPaused { get; init; } = false;
}
