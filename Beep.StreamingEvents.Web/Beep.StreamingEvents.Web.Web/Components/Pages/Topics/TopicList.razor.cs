using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Components.Shared;
using Beep.StreamingEvents.Web.Web.Constants;
using Beep.StreamingEvents.Web.Web.Services.Export;
using Beep.StreamingEvents.Web.Web.Services.Navigation;
using Beep.StreamingEvents.Web.Web.Services.PageServices;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Topics;

public sealed partial class TopicList
{
    private static readonly IReadOnlyList<TableExportColumn<TopicSummaryDto>> _topicExportColumns =
        TopicColumnRegistry.Columns;

    [Inject] private IStreamingAdminClient AdminClient   { get; set; } = default!;
    [Inject] private NavigationManager     Nav           { get; set; } = default!;
    [Inject] private IDialogService        DialogService { get; set; } = default!;
    [Inject] private ISnackbar             Snackbar      { get; set; } = default!;
    [Inject] private IExportPageService    ExportService { get; set; } = default!;

    [Parameter]
    [SupplyParameterFromQuery(Name = "cluster")]
    public string? ClusterId { get; set; }

    private MudTable<TopicSummaryDto>? _table;
    private readonly HashSet<string> _selectedTopicNames = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyList<TopicSummaryDto> _visibleTopics = [];
    private string _searchText = string.Empty;
    private bool _isDeletingSelected;
    private bool _isLoading;
    private string? _loadError;
    private IReadOnlyList<BreadcrumbItem> Breadcrumbs => BreadcrumbFactory.Topics(ClusterId);
    private string TopicsWorkspaceRoute => NavConstants.TopicsWorkspaceForCluster(ClusterId);
    private string TopicsWorkspaceLabel => string.IsNullOrWhiteSpace(ClusterId) ? "Topics overview" : "Cluster topics";

    private bool HasSelectedTopics => _selectedTopicNames.Count > 0;
    private bool HasDeletableVisibleTopics => GetDeletableVisibleTopics().Count > 0;
    private bool AreAllVisibleTopicsSelected => HasDeletableVisibleTopics &&
                                                GetDeletableVisibleTopics().All(topic => _selectedTopicNames.Contains(topic.Name));
    private int VisibleInternalTopicCount => _visibleTopics.Count(topic => topic.IsInternal);
    private int VisiblePartitionCount => _visibleTopics.Sum(topic => topic.PartitionCount);
    private long VisibleMessageCount => _visibleTopics.Sum(topic => topic.MessageCount);

    private async Task<TableData<TopicSummaryDto>> ServerReload(TableState state, CancellationToken ct)
    {
        _isLoading = true;
        _loadError = null;
        await InvokeAsync(StateHasChanged).ConfigureAwait(false);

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
                _selectedTopicNames.Clear();
                _loadError = result.ErrorMessage ?? "Failed to load topics";
                return new TableData<TopicSummaryDto>
                {
                    Items = [],
                    TotalItems = 0
                };
            }

            _visibleTopics = result.Value.Items.ToList();
            _selectedTopicNames.RemoveWhere(topicName => _visibleTopics.All(topic => !string.Equals(topic.Name, topicName, StringComparison.OrdinalIgnoreCase)));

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
        await ReloadTopicsAsync().ConfigureAwait(false);
    }

    private void NavigateToDetail(TopicSummaryDto? topic)
    {
        if (topic is null)
        {
            return;
        }

        Nav.NavigateTo(NavConstants.TopicDetail(topic.Name, ClusterId));
    }

    private void OnRowClicked(TableRowClickEventArgs<TopicSummaryDto> args)
    {
        if (args.Item is not null)
            NavigateToDetail(args.Item);
    }

    private async Task OpenCreateDialog()
    {
        var dialog = await DialogService.ShowAsync<CreateTopicDialog>(
            "Create Topic",
            new DialogOptions { MaxWidth = MaxWidth.Medium, FullWidth = true }).ConfigureAwait(false);

        var result = await dialog.Result.ConfigureAwait(false);
        if (result is null || result.Canceled)
            return;

        await ReloadTopicsAsync().ConfigureAwait(false);

        var createdTopicName = result.Data as string;
        if (string.IsNullOrWhiteSpace(createdTopicName))
        {
            Snackbar.Add("Topic created successfully.", Severity.Success);
            return;
        }

        Snackbar.Add($"Topic '{createdTopicName}' created.", Severity.Success, config =>
        {
            config.Action = "View topic";
            config.ActionColor = Color.Primary;
            config.ShowCloseIcon = true;
            config.VisibleStateDuration = 6000;
            config.OnClick = _ =>
            {
                Nav.NavigateTo(NavConstants.TopicDetail(createdTopicName, ClusterId));
                return Task.CompletedTask;
            };
        });
    }

    private async Task ReloadTopicsAsync()
    {
        if (_table is not null)
            await _table.ReloadServerData().ConfigureAwait(false);
    }

    private bool IsSelected(string topicName) => _selectedTopicNames.Contains(topicName);

    private void SetSelected(TopicSummaryDto topic, bool isSelected)
    {
        if (topic.IsInternal || string.IsNullOrWhiteSpace(topic.Name))
            return;

        if (isSelected)
            _selectedTopicNames.Add(topic.Name);
        else
            _selectedTopicNames.Remove(topic.Name);
    }

    private Task SetSelectedAsync(TopicSummaryDto topic, bool isSelected)
    {
        SetSelected(topic, isSelected);
        return Task.CompletedTask;
    }

    private void SetAllVisibleSelected(bool isSelected)
    {
        foreach (var topic in GetDeletableVisibleTopics())
        {
            if (isSelected)
                _selectedTopicNames.Add(topic.Name);
            else
                _selectedTopicNames.Remove(topic.Name);
        }
    }

    private async Task ConfirmBulkDeleteAsync()
    {
        var selectedNames = GetSelectedVisibleTopicNames();
        if (selectedNames.Count == 0)
            return;

        var message = TopicPageHelpers.BuildBulkDeleteMessage(selectedNames);

        var confirmed = await DialogService.ShowMessageBoxAsync(
            "Delete Topics",
            message,
            yesText: "Delete",
            cancelText: "Cancel").ConfigureAwait(false);

        if (confirmed == true)
            await DeleteSelectedTopicsAsync(selectedNames).ConfigureAwait(false);
    }

    private async Task DeleteSelectedTopicsAsync(IReadOnlyList<string> selectedNames)
    {
        _isDeletingSelected = true;
        _loadError = null;

        var failedNames = new List<string>();

        try
        {
            foreach (var topicName in selectedNames)
            {
                var result = await AdminClient.DeleteTopicAsync(topicName).ConfigureAwait(false);
                if (!result.IsSuccess)
                    failedNames.Add(topicName);
            }

            var deletedCount = selectedNames.Count - failedNames.Count;
            _selectedTopicNames.Clear();
            foreach (var failedName in failedNames)
                _selectedTopicNames.Add(failedName);

            if (deletedCount > 0)
                Snackbar.Add($"Deleted {deletedCount} topic(s).", Severity.Warning);

            if (failedNames.Count > 0)
            {
                _loadError = failedNames.Count == selectedNames.Count
                    ? "Failed to delete the selected topics."
                    : $"Deleted {deletedCount} topic(s), but {failedNames.Count} deletion(s) failed.";

                Snackbar.Add(_loadError, Severity.Error);
            }

            await ReloadTopicsAsync().ConfigureAwait(false);
        }
        finally
        {
            _isDeletingSelected = false;
        }
    }

    private Task ExportVisibleTopicsCsvAsync()
    {
        var topics = _visibleTopics;
        return ExportService.ExportAsync(
            "topics-current-page", "csv", "text/csv;charset=utf-8",
            topics, t => TableExportHelpers.ToCsv(t, _topicExportColumns),
            $"Exported {topics.Count} topic record(s) from the current page as CSV.",
            () => InvokeAsync(StateHasChanged));
    }

    private Task ExportVisibleTopicsJsonAsync()
    {
        var topics = _visibleTopics;
        return ExportService.ExportAsync(
            "topics-current-page", "json", "application/json;charset=utf-8",
            topics, t => TableExportHelpers.ToJson(t, _topicExportColumns),
            $"Exported {topics.Count} topic record(s) from the current page as JSON.",
            () => InvokeAsync(StateHasChanged));
    }

    private List<TopicSummaryDto> GetDeletableVisibleTopics() => _visibleTopics.Where(topic => !topic.IsInternal).ToList();

    private List<string> GetSelectedVisibleTopicNames() => _visibleTopics
        .Where(topic => _selectedTopicNames.Contains(topic.Name) && !topic.IsInternal)
        .Select(topic => topic.Name)
        .OrderBy(topicName => topicName, StringComparer.OrdinalIgnoreCase)
        .ToList();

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
