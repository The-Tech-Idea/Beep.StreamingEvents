using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Services.Navigation;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.TopicsWorkspace;

public sealed partial class TopicsWorkspacePage : ComponentBase
{
    [SupplyParameterFromQuery(Name = "cluster")] public string? ClusterId { get; set; }

    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private NavigationManager Nav { get; set; } = default!;

    private IReadOnlyList<BreadcrumbItem> _breadcrumbs = BreadcrumbFactory.TopicsWorkspace();

    private MudTable<TopicSummaryDto>? _table;
    private bool _isLoading;
    private string? _error;
    private string _searchText = string.Empty;
    private int _lastTotalItems;
    private IReadOnlyList<TopicSummaryDto> _visibleTopics = [];
    private string ClusterOverviewRoute => string.IsNullOrWhiteSpace(ClusterId) ? Beep.StreamingEvents.Web.Web.Constants.NavConstants.Cluster : Beep.StreamingEvents.Web.Web.Constants.NavConstants.ClusterDetail(ClusterId);

    private int VisiblePartitionCount => _visibleTopics.Sum(topic => topic.PartitionCount);

    private long VisibleMessageCount => _visibleTopics.Sum(topic => topic.MessageCount);

    protected override void OnParametersSet()
    {
        _breadcrumbs = BreadcrumbFactory.TopicsWorkspace(ClusterId);
    }

    private async Task<TableData<TopicSummaryDto>> ServerReload(TableState state, CancellationToken ct)
    {
        _isLoading = true;
        _error = null;

        try
        {
            var result = await AdminClient.GetTopicsAsync(
                page: state.Page + 1,
                pageSize: state.PageSize,
                search: _searchText,
                ct: ct).ConfigureAwait(false);

            if (!result.IsSuccess || result.Value is null)
            {
                _visibleTopics = [];
                _lastTotalItems = 0;
                _error = result.ErrorMessage ?? "Failed to load topics";

                return new TableData<TopicSummaryDto>
                {
                    Items = [],
                    TotalItems = 0
                };
            }

            _visibleTopics = result.Value.Items.ToList();
            _lastTotalItems = result.Value.TotalCount;

            return new TableData<TopicSummaryDto>
            {
                Items = result.Value.Items,
                TotalItems = result.Value.TotalCount
            };
        }
        finally
        {
            _isLoading = false;
        }
    }

    private async Task OnSearchChanged(string value)
    {
        _searchText = value;

        if (_table is not null)
            await _table.ReloadServerData().ConfigureAwait(false);
    }

    private async Task ReloadAsync()
    {
        if (_table is not null)
            await _table.ReloadServerData().ConfigureAwait(false);
    }

    private void OpenTopic(TopicSummaryDto? topic)
    {
        if (topic is null || string.IsNullOrWhiteSpace(topic.Name))
            return;

        Nav.NavigateTo(Beep.StreamingEvents.Web.Web.Constants.NavConstants.TopicServices(topic.Name, ClusterId));
    }
}