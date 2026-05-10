using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Components.Pages.Topics;
using Beep.StreamingEvents.Web.Web.Constants;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Cluster;

/// <summary>
/// Embeddable server-paginated topic panel with Create and Delete CRUD.
/// Accepts an optional ClusterId that is forwarded to topic-service navigation only;
/// the API is cluster-agnostic so all topics are always visible.
/// </summary>
public sealed partial class TopicInventoryPanel : ComponentBase, IAsyncDisposable
{
    /// <summary>Cluster context forwarded to <see cref="NavConstants.TopicServices"/> links.</summary>
    [Parameter] public string? ClusterId { get; set; }
    [Parameter] public bool ShowHeading { get; set; } = true;

    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private IDialogService DialogService { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;
    [Inject] private NavigationManager Nav { get; set; } = default!;

    private MudTable<TopicSummaryDto>? _table;
    private bool _isLoading;
    private bool _isWorking;
    private string? _loadError;
    private string? _workError;
    private string _searchText = string.Empty;
    private int _lastTotalItems;
    private IReadOnlyList<TopicSummaryDto> _visibleTopics = [];

    // Cancelled on dispose so any in-flight API calls do not write back into UI state
    // after the component is torn down.
    private readonly CancellationTokenSource _cts = new();

    private int VisiblePartitionCount => _visibleTopics.Sum(t => t.PartitionCount);
    private long VisibleMessageCount => _visibleTopics.Sum(t => t.MessageCount);

    public async ValueTask DisposeAsync()
    {
        await _cts.CancelAsync().ConfigureAwait(false);
        _cts.Dispose();
    }

    // MudTable calls this on every page/sort/search change. We link the component's own
    // CancellationToken so navigation away cancels the inflight request cleanly.
    private async Task<TableData<TopicSummaryDto>> ServerReload(TableState state, CancellationToken ct)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, _cts.Token);

        _isLoading = true;
        _loadError = null;

        try
        {
            var result = await AdminClient.GetTopicsAsync(
                page: state.Page + 1,
                pageSize: state.PageSize,
                search: _searchText,
                ct: linked.Token).ConfigureAwait(false);

            if (linked.Token.IsCancellationRequested)
                return new TableData<TopicSummaryDto> { Items = [], TotalItems = 0 };

            if (!result.IsSuccess || result.Value is null)
            {
                _visibleTopics = [];
                _lastTotalItems = 0;
                _loadError = result.ErrorMessage ?? "Failed to load topics.";
                return new TableData<TopicSummaryDto> { Items = [], TotalItems = 0 };
            }

            _visibleTopics = result.Value.Items.ToList();
            _lastTotalItems = result.Value.TotalCount;
            return new TableData<TopicSummaryDto>
            {
                Items = result.Value.Items,
                TotalItems = result.Value.TotalCount,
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

    private void OpenTopic(TopicSummaryDto topic)
        => Nav.NavigateTo(NavConstants.TopicServices(topic.Name, ClusterId));

    private async Task OpenCreateTopicDialog()
    {
        var dialog = await DialogService.ShowAsync<CreateTopicDialog>(
            "Create Topic",
            new DialogOptions { MaxWidth = MaxWidth.Medium, FullWidth = true, CloseButton = true })
            .ConfigureAwait(false);

        var result = await dialog.Result.ConfigureAwait(false);
        if (result is not null && !result.Canceled && _table is not null)
            await _table.ReloadServerData().ConfigureAwait(false);
    }

    private async Task ConfirmDeleteTopic(TopicSummaryDto topic)
    {
        if (topic.IsInternal)
        {
            Snackbar.Add("Internal topics cannot be deleted.", Severity.Warning);
            return;
        }

        var confirmed = await DialogService.ShowMessageBoxAsync(
            "Delete Topic",
            $"Permanently delete topic '{topic.Name}'? All messages will be lost and this cannot be undone.",
            yesText: "Delete", cancelText: "Cancel").ConfigureAwait(false);

        if (confirmed != true)
            return;

        _workError = null;
        _isWorking = true;

        try
        {
            var result = await AdminClient.DeleteTopicAsync(topic.Name).ConfigureAwait(false);
            if (!result.IsSuccess)
            {
                _workError = result.ErrorMessage ?? $"Failed to delete topic '{topic.Name}'.";
                return;
            }

            Snackbar.Add($"Topic '{topic.Name}' deleted.", Severity.Success);
            if (_table is not null)
                await _table.ReloadServerData().ConfigureAwait(false);
        }
        finally
        {
            _isWorking = false;
        }
    }

    private void ClearWorkError() => _workError = null;
}
