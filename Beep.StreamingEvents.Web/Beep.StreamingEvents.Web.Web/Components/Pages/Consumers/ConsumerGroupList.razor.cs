using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Services;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Consumers;

public sealed partial class ConsumerGroupList
{
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private NavigationManager Nav { get; set; } = default!;

    private MudTable<ConsumerGroupSummaryDto>? _table;
    private string _searchText = string.Empty;
    private string? _stateFilter;
    private bool _isLoading;
    private string? _loadError;

    private async Task<TableData<ConsumerGroupSummaryDto>> ServerReload(TableState state, CancellationToken ct)
    {
        _isLoading = true;
        _loadError = null;
        await InvokeAsync(StateHasChanged);

        try
        {
            var result = await AdminClient.GetConsumerGroupsAsync(state.Page + 1, state.PageSize, _searchText, _stateFilter, ct);
            if (!result.IsSuccess || result.Value is null)
            {
                _loadError = result.ErrorMessage ?? "Failed to load consumer groups";
                return new TableData<ConsumerGroupSummaryDto>
                {
                    Items = [],
                    TotalItems = 0
                };
            }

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

    private static Color StateColor(string state) => state switch
    {
        "Stable" => Color.Success,
        "Rebalancing" => Color.Warning,
        "Dead" => Color.Error,
        "Empty" => Color.Default,
        _ => Color.Default
    };

    private static Color LagTextColor(long lag) =>
        lag == 0 ? Color.Success : lag <= 1_000 ? Color.Warning : Color.Error;

    private static IEnumerable<string> TopicChips(IReadOnlyList<string>? topics) =>
        topics is { Count: > 0 } ? topics : [];
}
