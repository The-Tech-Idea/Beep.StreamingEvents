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

    [Inject] private IState<MessagesState>    _messagesState { get; set; } = default!;
    [Inject] private IDispatcher              Dispatcher     { get; set; } = default!;
    [Inject] private NavigationManager        Nav            { get; set; } = default!;
    [Inject] private IStreamingAdminClient    AdminClient    { get; set; } = default!;
    [Inject] private IJSRuntime               JS             { get; set; } = default!;
    [Inject] private IMessageTailingService  TailingService  { get; set; } = default!;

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
                await LoadTopicsAsync();

            return;
        }

        _breadcrumbs = BreadcrumbFactory.MessageBrowser(TopicName);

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
        await base.OnAfterRenderAsync(firstRender);

        if (_isTailing && _autoScroll && Messages.Count > _lastRenderedMessageCount)
            await JS.InvokeVoidAsync("messageBrowser.scrollToAnchor", "message-browser-end");

        _lastRenderedMessageCount = Messages.Count;
    }

    private async Task LoadTopicsAsync()
    {
        _isLoadingTopics = true;
        _topicLoadError = null;
        try
        {
            var result = await AdminClient.GetTopicsAsync(page: 1, pageSize: 1000);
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
        if (string.IsNullOrWhiteSpace(_topicSearch))
        {
            _filteredTopics = _allTopics
                .OrderBy(topic => topic.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        else
            _filteredTopics = _allTopics
                .Where(t => t.Name.Contains(_topicSearch, StringComparison.OrdinalIgnoreCase))
                .OrderBy(topic => topic.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
    }

    private void SelectTopic(string? topicName)
    {
        if (string.IsNullOrWhiteSpace(topicName))
            return;

        Nav.NavigateTo(NavConstants.TopicMessages(topicName));
    }

    private void SearchMessages(bool append = false, long? fromOffsetOverride = null)
    {
        if (string.IsNullOrWhiteSpace(TopicName))
            return;

        Dispatcher.Dispatch(new LoadMessagesAction(TopicName, BuildRequestFilter(fromOffsetOverride), append));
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
        await InvokeAsync(StateHasChanged);
    }

    private void ResetAndSearch()
    {
        ClearFilters();
        SearchMessages();
    }

    private void ClearFilters()
    {
        var pageSize = _filter.PageSize <= 0 ? 50 : _filter.PageSize;
        _filter = new MessageFilterViewModel { PageSize = pageSize };
        _timeRange = new DateRange(null, null);
        _expanded.Clear();
    }

    private MessageFilterViewModel BuildRequestFilter(long? fromOffsetOverride = null)
        => new()
        {
            PageSize = Math.Clamp(_filter.PageSize <= 0 ? 50 : _filter.PageSize, 1, 10_000),
            FromOffset = Math.Max(0, fromOffsetOverride ?? _filter.FromOffset),
            KeyFilter = NormalizeFilterTerm(_filter.KeyFilter),
            ValueFilter = NormalizeFilterTerm(_filter.ValueFilter),
            HeaderFilter = NormalizeFilterTerm(_filter.HeaderFilter),
            FromTimestamp = ToRangeStart(_timeRange.Start),
            ToTimestamp = ToRangeEnd(_timeRange.End),
        };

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
            });
        });
    }


    private long GetTailStartOffset()
        => Messages.Count == 0
            ? Math.Max(0, _filter.FromOffset)
            : Math.Max(_filter.FromOffset, Messages[^1].Offset + 1);

    private static string? NormalizeFilterTerm(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static DateTimeOffset? ToRangeStart(DateTime? value)
    {
        if (!value.HasValue)
            return null;

        var local = DateTime.SpecifyKind(value.Value.Date, DateTimeKind.Local);
        return new DateTimeOffset(local);
    }

    private static DateTimeOffset? ToRangeEnd(DateTime? value)
    {
        if (!value.HasValue)
            return null;

        var local = DateTime.SpecifyKind(value.Value.Date.AddDays(1).AddTicks(-1), DateTimeKind.Local);
        return new DateTimeOffset(local);
    }

    private string? FormatTimeRange()
    {
        if (!_timeRange.Start.HasValue && !_timeRange.End.HasValue)
            return null;

        var from = _timeRange.Start?.ToString("yyyy-MM-dd") ?? "Any";
        var to = _timeRange.End?.ToString("yyyy-MM-dd") ?? "Any";
        return $"{from} to {to}";
    }

    private static string FormatSize(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024.0:F1} KB",
        _ => $"{bytes / (1024.0 * 1024):F1} MB"
    };

    private static string FormatCount(long count) => count switch
    {
        >= 1_000_000 => $"{count / 1_000_000.0:F1}M",
        >= 1_000     => $"{count / 1_000.0:F1}k",
        _            => count.ToString()
    };

    public void Dispose() => TailingService.Dispose();
}
