using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Constants;
using Beep.StreamingEvents.Web.Web.Services.Navigation;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Consumers;

public sealed partial class ConsumerGroupList
{
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private NavigationManager Nav { get; set; } = default!;

    [Parameter]
    [SupplyParameterFromQuery(Name = "topic")]
    public string? TopicName { get; set; }

    [Parameter]
    [SupplyParameterFromQuery(Name = "cluster")]
    public string? ClusterId { get; set; }

    private MudTable<ConsumerGroupSummaryDto>? _table;
    private int _lastLoadedCount;
    private int _lastTotalItems;
    private string _searchText = string.Empty;
    private string? _stateFilter;
    private string? _appliedTopicName;
    private bool _isLoading;
    private string? _loadError;

    private IReadOnlyList<BreadcrumbItem> Breadcrumbs => BreadcrumbFactory.ConsumerGroups(TopicName, ClusterId);

    private bool HasTopicContext => !string.IsNullOrWhiteSpace(TopicName);
    private string TopicsWorkspaceRoute => NavConstants.TopicsWorkspaceForCluster(ClusterId);
    private string TopicsWorkspaceLabel => string.IsNullOrWhiteSpace(ClusterId) ? "Topics overview" : "Cluster topics";
    private string TopicServicesRoute => HasTopicContext
        ? NavConstants.TopicServices(TopicName!, ClusterId)
        : TopicsWorkspaceRoute;

    protected override async Task OnParametersSetAsync()
    {
        if (string.Equals(_appliedTopicName, TopicName, StringComparison.Ordinal))
            return;

        _appliedTopicName = TopicName;

        if (_table is not null)
            await _table.ReloadServerData().ConfigureAwait(false);
    }

    private async Task<TableData<ConsumerGroupSummaryDto>> ServerReload(TableState state, CancellationToken ct)
    {
        _isLoading = true;
        _loadError = null;
        await InvokeAsync(StateHasChanged);

        try
        {
            if (HasTopicContext)
            {
                var filteredGroups = await LoadTopicScopedGroupsAsync(ct).ConfigureAwait(false);
                var pageItems = filteredGroups
                    .Skip(state.Page * state.PageSize)
                    .Take(state.PageSize)
                    .ToList();

                _lastLoadedCount = pageItems.Count;
                _lastTotalItems = filteredGroups.Count;

                return new TableData<ConsumerGroupSummaryDto>
                {
                    Items = pageItems,
                    TotalItems = filteredGroups.Count
                };
            }

            var result = await AdminClient.GetConsumerGroupsAsync(state.Page + 1, state.PageSize, _searchText, _stateFilter, ct).ConfigureAwait(false);
            if (!result.IsSuccess || result.Value is null)
            {
                _lastLoadedCount = 0;
                _lastTotalItems = 0;
                _loadError = result.ErrorMessage ?? "Failed to load consumer groups";
                return new TableData<ConsumerGroupSummaryDto>
                {
                    Items = [],
                    TotalItems = 0
                };
            }

            _lastLoadedCount = result.Value.Items.Count;
            _lastTotalItems = result.Value.TotalCount;

            return new TableData<ConsumerGroupSummaryDto>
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

    private async Task<IReadOnlyList<ConsumerGroupSummaryDto>> LoadTopicScopedGroupsAsync(CancellationToken ct)
    {
        var groups = new List<ConsumerGroupSummaryDto>();
        var page = 1;
        const int pageSize = 250;

        while (true)
        {
            var result = await AdminClient.GetConsumerGroupsAsync(page, pageSize, search: null, stateFilter: _stateFilter, ct).ConfigureAwait(false);
            if (!result.IsSuccess || result.Value is null)
            {
                _loadError = result.ErrorMessage ?? "Failed to load consumer groups";
                return [];
            }

            groups.AddRange(result.Value.Items);

            if (groups.Count >= result.Value.TotalCount || result.Value.Items.Count == 0)
                break;

            page++;
        }

        return groups
            .Where(group => group.Topics?.Any(topic => string.Equals(topic, TopicName, StringComparison.OrdinalIgnoreCase)) == true)
            .Where(group => string.IsNullOrWhiteSpace(_searchText) || group.GroupId.Contains(_searchText, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    private async Task OnSearchChanged(string value)
    {
        _searchText = value;
        if (_table is not null)
            await _table.ReloadServerData();
    }

    private async Task OnStateFilterChanged(string? value)
    {
        _stateFilter = value;
        if (_table is not null)
            await _table.ReloadServerData();
    }

    private async Task ReloadAsync()
    {
        if (_table is not null)
            await _table.ReloadServerData().ConfigureAwait(false);
    }

    private static Color StateColor(string state) => ConsumerGroupPageHelpers.StateColor(state);

    private static string DisplayState(string state) => ConsumerGroupPageHelpers.DisplayState(state);

    private static Color LagTextColor(long lag) =>
        lag == 0 ? Color.Success : lag <= 1_000 ? Color.Warning : Color.Error;

    private static IEnumerable<string> TopicChips(IReadOnlyList<string>? topics) =>
        topics is { Count: > 0 } ? topics : [];
}
