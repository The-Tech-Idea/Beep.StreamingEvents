using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Services.Navigation;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Storage;

public sealed partial class PartitionStorageViewer
{
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private IDialogService DialogService { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;

    private static readonly IReadOnlyList<BreadcrumbItem> _breadcrumbs = BreadcrumbFactory.StoragePartitions();

    private string _topic = string.Empty;
    private int _partition;
    private bool _isLoading;
    private string? _error;
    private IReadOnlyList<SegmentInfoDto> _segments = [];

    private void OnTopicChanged(string value)
    {
        _topic = value;
    }

    private void OnPartitionChanged(int value)
    {
        _partition = value;
    }

    private async Task LoadSegments()
    {
        if (string.IsNullOrEmpty(_topic)) return;

        _isLoading = true;
        _error = null;

        try
        {
            var result = await AdminClient.GetPartitionSegmentsAsync(_topic, _partition).ConfigureAwait(false);
            if (!result.IsSuccess || result.Value is null)
            {
                _segments = [];
                _error = result.ErrorMessage ?? "Failed to load partition segments";
                return;
            }

            _segments = result.Value;
        }
        finally
        {
            _isLoading = false;
        }
    }

    private async Task DeleteOld()
    {
        if (string.IsNullOrEmpty(_topic)) return;

        var confirmed = await DialogService.ShowMessageBoxAsync(
            "Delete Old Segments",
            $"Are you sure you want to delete old segments for topic '{_topic}' partition {_partition}?",
            yesText: "Delete",
            cancelText: "Cancel").ConfigureAwait(false);

        if (confirmed != true)
            return;

        var result = await AdminClient.DeleteOldSegmentsAsync(_topic, _partition).ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            _error = result.ErrorMessage ?? "Failed to delete old segments";
            return;
        }

        Snackbar.Add($"Old segments deleted for '{_topic}' partition {_partition}.", Severity.Warning);
        await LoadSegments().ConfigureAwait(false);
    }

    private static string FormatBytes(long bytes) => bytes switch
    {
        >= 1_073_741_824 => $"{bytes / 1_073_741_824.0:F1} GB",
        >= 1_048_576 => $"{bytes / 1_048_576.0:F1} MB",
        >= 1_024 => $"{bytes / 1_024.0:F1} KB",
        _ => $"{bytes} B",
    };

    private static string FormatDate(DateTimeOffset? dto) =>
        dto is null ? "—" : dto.Value.ToString("yyyy-MM-dd");
}
