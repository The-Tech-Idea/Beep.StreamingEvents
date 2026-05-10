using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Components.Shared;
using Beep.StreamingEvents.Web.Web.Constants;
using Beep.StreamingEvents.Web.Web.Services.Export;
using Beep.StreamingEvents.Web.Web.Services.Navigation;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Topics;

public sealed partial class TopicDetail
{
    [Parameter, EditorRequired]           public string                TopicName { get; set; } = string.Empty;
    [Parameter]
    [SupplyParameterFromQuery(Name = "cluster")]
    public string? ClusterId { get; set; }

    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;
    [Inject] private NavigationManager Nav { get; set; } = default!;
    [Inject] private IDialogService DialogService { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;

    private static readonly IReadOnlyList<TableExportColumn<PartitionInfoDto>> _partitionExportColumns =
        TopicPartitionColumnRegistry.Columns;

    private static readonly IReadOnlyList<TableExportColumn<KeyValuePair<string, string>>> _configExportColumns =
        TopicPartitionColumnRegistry.ConfigColumns;

    private TopicDetailDto? _topic;
    private Dictionary<string, string> _editableConfig = [];
    private bool _isExportingConfig;
    private bool _isExportingPartitions;
    private bool _isLoading;
    private bool _isSavingConfig;
    private string? _error;

    private PartitionInfoDto? BusiestPartition => TopicPageHelpers.FindBusiestPartition(_topic?.Partitions);
    private string TopicServicesRoute => NavConstants.TopicServices(TopicName, ClusterId);
    private string TopicInventoryRoute => NavConstants.TopicInventoryForCluster(ClusterId);

    private List<BreadcrumbItem> _breadcrumbs =>
        BreadcrumbFactory.TopicDetail(TopicName, ClusterId);

    protected override async Task OnParametersSetAsync()
    {
        if (!string.IsNullOrWhiteSpace(TopicName))
            await LoadTopicAsync().ConfigureAwait(false);
    }

    private async Task LoadTopicAsync()
    {
        _isLoading = true;
        _error = null;

        try
        {
            var result = await AdminClient.GetTopicDetailAsync(TopicName).ConfigureAwait(false);
            if (!result.IsSuccess || result.Value is null)
            {
                _topic = null;
                _editableConfig = [];
                _error = result.ErrorMessage ?? $"Failed to load topic '{TopicName}'";
                return;
            }

            _topic = result.Value;
            _editableConfig = new Dictionary<string, string>(_topic.Config);
        }
        finally
        {
            _isLoading = false;
        }
    }

    private void UpdateConfigValue(string key, string value) => _editableConfig[key] = value;

    private async Task SaveConfig()
    {
        _isSavingConfig = true;
        _error = null;

        try
        {
            var result = await AdminClient.UpdateTopicConfigAsync(TopicName, new Dictionary<string, string>(_editableConfig)).ConfigureAwait(false);
            if (!result.IsSuccess)
            {
                _error = result.ErrorMessage ?? "Failed to update topic config";
                Snackbar.Add(_error, Severity.Error);
                return;
            }

            await LoadTopicAsync().ConfigureAwait(false);
            Snackbar.Add($"Configuration saved for {TopicName}.", Severity.Success);
        }
        finally
        {
            _isSavingConfig = false;
        }
    }

    private Task ExportPartitionsCsvAsync() =>
        ExportPartitionsAsync(
            "csv",
            "text/csv",
            partitions => TableExportHelpers.ToCsv(partitions, _partitionExportColumns),
            count => $"Exported {count} partition row(s) as CSV.");

    private Task ExportPartitionsJsonAsync() =>
        ExportPartitionsAsync(
            "json",
            "application/json",
            partitions => TableExportHelpers.ToJson(partitions, _partitionExportColumns),
            count => $"Exported {count} partition row(s) as JSON.");

    private async Task ExportPartitionsAsync(
        string extension,
        string contentType,
        Func<IReadOnlyList<PartitionInfoDto>, string> exportContent,
        Func<int, string> successMessage)
    {
        if (_isExportingPartitions)
            return;

        var items = _topic?.Partitions ?? [];
        if (items.Count == 0)
        {
            Snackbar.Add("No partition data is loaded for this topic.", Severity.Info);
            return;
        }

        _isExportingPartitions = true;
        await InvokeAsync(StateHasChanged).ConfigureAwait(false);

        try
        {
            var content = exportContent(items);
            var fileName = TableExportHelpers.BuildFileName($"{TopicName}-partitions", extension);

            await JS.InvokeVoidAsync("fileDownloads.downloadText", fileName, content, contentType).ConfigureAwait(false);
            Snackbar.Add(successMessage(items.Count), Severity.Success);
        }
        finally
        {
            _isExportingPartitions = false;
            await InvokeAsync(StateHasChanged).ConfigureAwait(false);
        }
    }

    private Task ExportConfigCsvAsync() =>
        ExportConfigAsync(
            "csv",
            "text/csv",
            entries => TableExportHelpers.ToCsv(entries, _configExportColumns),
            count => $"Exported {count} configuration value(s) as CSV.");

    private Task ExportConfigJsonAsync() =>
        ExportConfigAsync(
            "json",
            "application/json",
            entries => TableExportHelpers.ToJson(entries, _configExportColumns),
            count => $"Exported {count} configuration value(s) as JSON.");

    private async Task ExportConfigAsync(
        string extension,
        string contentType,
        Func<IReadOnlyList<KeyValuePair<string, string>>, string> exportContent,
        Func<int, string> successMessage)
    {
        if (_isExportingConfig)
            return;

        var items = _editableConfig.ToList();
        if (items.Count == 0)
        {
            Snackbar.Add("No configuration values are loaded for this topic.", Severity.Info);
            return;
        }

        _isExportingConfig = true;
        await InvokeAsync(StateHasChanged).ConfigureAwait(false);

        try
        {
            var content = exportContent(items);
            var fileName = TableExportHelpers.BuildFileName($"{TopicName}-config", extension);

            await JS.InvokeVoidAsync("fileDownloads.downloadText", fileName, content, contentType).ConfigureAwait(false);
            Snackbar.Add(successMessage(items.Count), Severity.Success);
        }
        finally
        {
            _isExportingConfig = false;
            await InvokeAsync(StateHasChanged).ConfigureAwait(false);
        }
    }

    private async Task ConfirmDelete()
    {
        var confirmed = await DialogService.ShowMessageBoxAsync(
            "Delete Topic",
            $"Are you sure you want to delete '{TopicName}'? This action cannot be undone.",
            yesText: "Delete",
            cancelText: "Cancel").ConfigureAwait(false);

        if (confirmed == true)
            await ExecuteDelete().ConfigureAwait(false);
    }

    private async Task ExecuteDelete()
    {
        var result = await AdminClient.DeleteTopicAsync(TopicName).ConfigureAwait(false);
        if (result.IsSuccess)
        {
            Snackbar.Add($"Topic '{TopicName}' deleted.", Severity.Warning);
            Nav.NavigateTo(TopicInventoryRoute);
            return;
        }

        _error = result.ErrorMessage ?? $"Failed to delete topic '{TopicName}'";
        Snackbar.Add(_error, Severity.Error);
    }
}
