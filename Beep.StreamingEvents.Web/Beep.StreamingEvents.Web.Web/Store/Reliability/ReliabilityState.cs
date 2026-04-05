using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Models.ViewModels;
using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Reliability;

[FeatureState]
public sealed record ReliabilityState
{
    public bool                          IsLoadingDlq    { get; init; } = false;
    public bool                          IsLoadingSagas  { get; init; } = false;
    public bool                          IsLoadingOutbox { get; init; } = false;
    public bool                          IsReplaying     { get; init; } = false;
    public string?                       Error           { get; init; }
    public PagedResult<DlqEntryDto>?     DlqEntries      { get; init; }
    public PagedResult<SagaInstanceDto>? SagaInstances   { get; init; }
    public SagaInstanceDto?              SelectedSaga    { get; init; }
    public PagedResult<OutboxEntryDto>?  OutboxEntries   { get; init; }
    public IReadOnlyList<DlqAlertViewModel> LiveDlqAlerts { get; init; } = [];
}
