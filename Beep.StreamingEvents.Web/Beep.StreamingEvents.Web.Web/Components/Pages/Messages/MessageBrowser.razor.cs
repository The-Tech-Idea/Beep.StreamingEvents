using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Web.Store.Messages;
using Fluxor;
using Fluxor.Blazor.Web.Components;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Messages;

public sealed partial class MessageBrowser : FluxorComponent
{
    [Parameter] public string TopicName { get; set; } = string.Empty;

    [Inject] private IState<MessagesState>    _messagesState { get; set; } = default!;
    [Inject] private IDispatcher               Dispatcher     { get; set; } = default!;
    [Inject] private NavigationManager         Nav            { get; set; } = default!;

    private MessageFilterViewModel _filter    = new();
    private HashSet<long>          _expanded  = [];
    private bool                   _isTailing = false;
    private bool                   _showProducer = false;

    private List<BreadcrumbItem> _breadcrumbs = [];

    private IReadOnlyList<MessageDto> Messages =>
        _messagesState.Value.Items?.Items ?? [];

    protected override void OnParametersSet()
    {
        _breadcrumbs =
        [
            new("Home",   href: "/",                    icon: Icons.Material.Filled.Home),
            new("Topics", href: "/topics",              icon: Icons.Material.Filled.List),
            new(TopicName, href: $"/topics/{Uri.EscapeDataString(TopicName)}", icon: Icons.Material.Filled.Topic),
            new("Messages", href: null, disabled: true)
        ];
    }

    protected override void OnInitialized()
    {
        base.OnInitialized();
        if (!string.IsNullOrWhiteSpace(TopicName))
            SearchMessages();
    }

    private void SearchMessages() =>
        Dispatcher.Dispatch(new LoadMessagesAction(TopicName, _filter));

    private bool IsExpanded(long offset) => _expanded.Contains(offset);

    private void ToggleRow(long offset)
    {
        if (!_expanded.Remove(offset))
            _expanded.Add(offset);
    }

    private void OnTailingChanged(bool tailing)
    {
        _isTailing = tailing;
        Dispatcher.Dispatch(new SetTailingAction(tailing));
        // SignalR wired in Phase 15
    }

    private static string FormatSize(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024.0:F1} KB",
        _ => $"{bytes / (1024.0 * 1024):F1} MB"
    };
}
