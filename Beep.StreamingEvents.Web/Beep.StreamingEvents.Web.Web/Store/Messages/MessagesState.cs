using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Models.ViewModels;
using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Messages;

[FeatureState]
public sealed record MessagesState
{
    public bool                       IsLoading { get; init; } = false;
    public bool                       IsTailing { get; init; } = false;
    public string?                    Error     { get; init; }
    public PagedResult<MessageDto>?   Items     { get; init; }
    public MessageFilterViewModel     Filter    { get; init; } = new();
}
