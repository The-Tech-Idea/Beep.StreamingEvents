using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Services;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Topics;

public sealed partial class TopicList
{
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private NavigationManager     Nav         { get; set; } = default!;

    private MudTable<TopicSummaryDto>? _table;
    private string _searchText = string.Empty;
    private bool   _showCreateDialog;
    private bool   _isLoading;
    private string? _loadError;

    private async Task<TableData<TopicSummaryDto>> ServerReload(TableState state, CancellationToken ct)
    {
        _isLoading = true;
        _loadError = null;
        await InvokeAsync(StateHasChanged);

        try
        {
            var result = await AdminClient.GetTopicsAsync(
                page: state.Page + 1,
                pageSize: state.PageSize,
                search: _searchText,
                ct: ct);

            if (!result.IsSuccess || result.Value is null)
            {
                _loadError = result.ErrorMessage ?? "Failed to load topics";
                return new TableData<TopicSummaryDto>
                {
                    Items = [],
                    TotalItems = 0
                };
            }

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
            await _table.ReloadServerData();
    }

    private void NavigateToDetail(TopicSummaryDto topic) =>
        Nav.NavigateTo($"/topics/{Uri.EscapeDataString(topic.Name)}");

    private void OpenCreateDialog()  => _showCreateDialog = true;
    private async Task CloseCreateDialog()
    {
        _showCreateDialog = false;
        if (_table is not null)
            await _table.ReloadServerData();
    }

    private static string FormatCount(long count) => count switch
    {
        >= 1_000_000 => $"{count / 1_000_000.0:F1}M",
        >= 1_000     => $"{count / 1_000.0:F1}k",
        _            => count.ToString()
    };

    private static string FormatSize(long bytes) => bytes switch
    {
        >= 1_073_741_824 => $"{bytes / 1_073_741_824.0:F1} GB",
        >= 1_048_576     => $"{bytes / 1_048_576.0:F1} MB",
        >= 1_024         => $"{bytes / 1_024.0:F1} KB",
        _                => $"{bytes} B"
    };
}
