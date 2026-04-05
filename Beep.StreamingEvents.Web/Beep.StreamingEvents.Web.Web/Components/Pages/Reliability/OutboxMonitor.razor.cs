using Microsoft.AspNetCore.Components;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Web.Store.Reliability;
using Fluxor;
using Fluxor.Blazor.Web.Components;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Reliability;

public sealed partial class OutboxMonitor : FluxorComponent
{
    [Inject] private IState<ReliabilityState> _state { get; set; } = default!;
    [Inject] private IDispatcher Dispatcher { get; set; } = default!;

    private string _searchTerm = string.Empty;
    private bool _pendingOnly;

    protected override void OnInitialized()
    {
        base.OnInitialized();
        Dispatcher.Dispatch(new LoadOutboxAction());
    }

    private IEnumerable<OutboxEntryDto> FilteredEntries =>
        (_state.Value.OutboxEntries?.Items ?? []).Where(e =>
            (!_pendingOnly || !e.Dispatched) &&
            (string.IsNullOrWhiteSpace(_searchTerm) ||
             e.Topic.Contains(_searchTerm, StringComparison.OrdinalIgnoreCase) ||
             (e.Key ?? string.Empty).Contains(_searchTerm, StringComparison.OrdinalIgnoreCase)));
}
