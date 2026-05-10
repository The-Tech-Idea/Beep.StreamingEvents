using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Constants;
using Beep.StreamingEvents.Web.Web.Services.Messages;
using Beep.StreamingEvents.Web.Web.Services.Navigation;
using Beep.StreamingEvents.Web.Web.Store.Messages;
using Fluxor;
using Fluxor.Blazor.Web.Components;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Messages;

public sealed partial class MessageBrowser : FluxorComponent, IDisposable
{
    [Parameter]
    [SupplyParameterFromQuery]
    public string? TopicName { get; set; }

    [Parameter]
    [SupplyParameterFromQuery(Name = "cluster")]
    public string? ClusterId { get; set; }

    [Inject] private IState<MessagesState>    _messagesState { get; set; } = default!;
    [Inject] private IDispatcher              Dispatcher     { get; set; } = default!;
    [Inject] private NavigationManager        Nav            { get; set; } = default!;
    [Inject] private IStreamingAdminClient    AdminClient    { get; set; } = default!;
    [Inject] private IJSRuntime               JS             { get; set; } = default!;
    [Inject] private IMessageTailingService   TailingService  { get; set; } = default!;
    [Inject] private IMessageBrowserDomainService BrowserDomainService { get; set; } = default!;

    private MessageFilterViewModel _filter    = new();
    private HashSet<long>          _expanded  = [];
    private bool                   _isTailing = false;
    private bool                   _showProducer = false;
    private bool                   _autoScroll = true;
    private DateRange              _timeRange = new(null, null);
    private int                    _lastRenderedMessageCount;

    private List<BreadcrumbItem> _breadcrumbs = [];

    private List<TopicSummaryDto> _allTopics = [];
    private List<TopicSummaryDto> _filteredTopics = [];
    private string _topicSearch = string.Empty;
    private string? _loadedTopicName;
    private bool _isLoadingTopics;
    private string? _topicLoadError;
    private IReadOnlyList<BreadcrumbItem> HomeBreadcrumbs => BreadcrumbFactory.Messages(ClusterId);
    private string TopicsWorkspaceRoute => NavConstants.TopicsWorkspaceForCluster(ClusterId);
    private string TopicsWorkspaceLabel => string.IsNullOrWhiteSpace(ClusterId) ? "Topics overview" : "Cluster topics";
    private string TopicServicesRoute => string.IsNullOrWhiteSpace(TopicName)
        ? TopicsWorkspaceRoute
        : NavConstants.TopicServices(TopicName, ClusterId);

    private string TopicSearch
    {
        get => _topicSearch;
        set
        {
            if (string.Equals(_topicSearch, value, StringComparison.Ordinal))
                return;

            _topicSearch = value;
            ApplyTopicFilter();
        }
    }

    private IReadOnlyList<MessageDto> Messages =>
        _messagesState.Value.Items?.Items ?? [];

    protected override async Task OnParametersSetAsync()
    {
        if (string.IsNullOrWhiteSpace(TopicName))
        {
            if (_isTailing)
            {
                _isTailing = false;
                Dispatcher.Dispatch(new SetTailingAction(false));
            }

            TailingService.Stop();
            _breadcrumbs = [];
            _loadedTopicName = null;

            if (_allTopics.Count == 0 && !_isLoadingTopics)
                await LoadTopicsAsync().ConfigureAwait(false);

            return;
        }

        _breadcrumbs = BreadcrumbFactory.MessageBrowser(TopicName, ClusterId);

        if (!string.Equals(_loadedTopicName, TopicName, StringComparison.Ordinal))
        {
            _loadedTopicName = TopicName;
            _expanded.Clear();
            ClearFilters();
            SearchMessages();

            if (_isTailing)
                StartTailing();
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        await base.OnAfterRenderAsync(firstRender).ConfigureAwait(false);

        if (_isTailing && _autoScroll && Messages.Count > _lastRenderedMessageCount)
            await JS.InvokeVoidAsync("messageBrowser.scrollToAnchor", "message-browser-end").ConfigureAwait(false);

        _lastRenderedMessageCount = Messages.Count;
    }

    private async Task LoadTopicsAsync()
    {
        _isLoadingTopics = true;
        _topicLoadError = null;
        try
        {
            var result = await AdminClient.GetTopicsAsync(page: 1, pageSize: 1000).ConfigureAwait(false);
            if (result.IsSuccess && result.Value is not null)
            {
                _allTopics = result.Value.Items.ToList();
                ApplyTopicFilter();
            }
            else
            {
                _topicLoadError = result.ErrorMessage ?? "Failed to load topics";
            }
        }
        catch (Exception ex)
        {
            _topicLoadError = ex.Message;
        }
        finally
        {
            _isLoadingTopics = false;
        }
    }

    private void ApplyTopicFilter()
    {
        _filteredTopics = BrowserDomainService.FilterTopics(_allTopics, _topicSearch).ToList();
    }

    private void SelectTopic(string? topicName)
    {
        if (string.IsNullOrWhiteSpace(topicName))
            return;

        Nav.NavigateTo(NavConstants.TopicMessages(topicName, ClusterId));
    }

    private void SearchMessages(bool append = false, long? fromOffsetOverride = null)
    {
        if (string.IsNullOrWhiteSpace(TopicName))
            return;

        Dispatcher.Dispatch(new LoadMessagesAction(
            TopicName,
            BrowserDomainService.BuildRequestFilter(_filter, _timeRange, fromOffsetOverride),
            append));
    }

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

        if (tailing)
            StartTailing();
        else
            TailingService.Stop();
    }

    private async Task HandleProducedAsync()
    {
        var append = _isTailing && Messages.Count > 0;
        SearchMessages(append, append ? GetTailStartOffset() : null);
        await InvokeAsync(StateHasChanged).ConfigureAwait(false);
    }

    private void ResetAndSearch()
    {
        ClearFilters();
        SearchMessages();
    }

    private void ClearFilters()
    {
        _filter = BrowserDomainService.CreateDefaultFilter(_filter);
        _timeRange = new DateRange(null, null);
        _expanded.Clear();
    }

    private void StartTailing()
    {
        if (string.IsNullOrWhiteSpace(TopicName))
            return;

        TailingService.Start(async () =>
        {
            await InvokeAsync(() =>
            {
                if (string.IsNullOrWhiteSpace(TopicName))
                    return Task.CompletedTask;

                var append = Messages.Count > 0;
                SearchMessages(append, append ? GetTailStartOffset() : null);
                return Task.CompletedTask;
            }).ConfigureAwait(false);
        });
    }


    private long GetTailStartOffset()
        => BrowserDomainService.GetTailStartOffset(Messages, _filter.FromOffset);

    private string? FormatTimeRange()
        => BrowserDomainService.FormatTimeRange(_timeRange);

    private string FormatSize(long bytes)
        => BrowserDomainService.FormatSize(bytes);

    private string FormatCount(long count)
        => BrowserDomainService.FormatCount(count);

    public void Dispose() => TailingService.Dispose();
}
