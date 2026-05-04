using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Components.Shared;
using Beep.StreamingEvents.Web.Web.Services.Export;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.KvObjectStore;

public partial class KvObjectStorePage
{
    private static readonly IReadOnlyList<TableExportColumn<KvBucketSummaryDto>> _kvBucketExportColumns =
        KvObjectStoreColumnRegistry.KvColumns;

    private static readonly IReadOnlyList<TableExportColumn<ObjectBucketSummaryDto>> _objectBucketExportColumns =
        KvObjectStoreColumnRegistry.ObjectColumns;

    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private IDialogService DialogService { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;

    private bool _isLoading;
    private bool _isExportingKv;
    private bool _isExportingObjects;
    private string? _error;
    private int _activeTabIndex;
    private string _kvSearchText = string.Empty;
    private string _objectSearchText = string.Empty;
    private IReadOnlyList<KvBucketSummaryDto> _kvBuckets = [];
    private IReadOnlyList<ObjectBucketSummaryDto> _objBuckets = [];

    private IReadOnlyList<KvBucketSummaryDto> FilteredKvBuckets => _kvBuckets
        .Where(bucket => MatchesBucketSearch(bucket.BucketName, _kvSearchText))
        .ToList();

    private IReadOnlyList<ObjectBucketSummaryDto> FilteredObjectBuckets => _objBuckets
        .Where(bucket => MatchesBucketSearch(bucket.BucketName, _objectSearchText))
        .ToList();

    private long TotalKvKeys => _kvBuckets.Sum(bucket => (long)bucket.KeyCount);
    private long TotalObjectBytes => _objBuckets.Sum(bucket => bucket.TotalSizeBytes);

    private string KvEmptyStateMessage => _kvBuckets.Count == 0
        ? "No KV buckets found."
        : "No KV buckets match the current filters.";

    private string ObjectEmptyStateMessage => _objBuckets.Count == 0
        ? "No object buckets found."
        : "No object buckets match the current filters.";

    protected override async Task OnInitializedAsync()
    {
        await LoadKvBucketsAsync();
    }

    private async Task OnTabChanged(int index)
    {
        _activeTabIndex = index;

        if (index == 0)
            await LoadKvBucketsAsync();
        else
            await LoadObjectBucketsAsync();
    }

    private Task ReloadActiveTabAsync() =>
        _activeTabIndex == 0 ? LoadKvBucketsAsync() : LoadObjectBucketsAsync();

    // ── KV ───────────────────────────────────────────────────────────────

    private async Task OpenCreateKvDialog()
    {
        var dialog = await DialogService.ShowAsync<CreateKvBucketDialog>("Create KV Bucket",
            new DialogOptions { MaxWidth = MaxWidth.Small, FullWidth = true });
        var result = await dialog.Result;
        if (result is { Canceled: false })
        {
            Snackbar.Add("KV bucket created.", Severity.Success);
            await LoadKvBucketsAsync();
        }
    }

    private async Task DeleteKv(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return;

        var bucketName = name.Trim();
        var confirmed = await DialogService.ShowMessageBoxAsync(
            "Delete KV Bucket",
            $"Are you sure you want to delete KV bucket '{bucketName}'?",
            yesText: "Delete",
            cancelText: "Cancel");

        if (confirmed != true)
            return;

        var result = await AdminClient.DeleteKvBucketAsync(bucketName);
        if (!result.IsSuccess)
        {
            _error = result.ErrorMessage ?? "Failed to delete KV bucket";
            return;
        }

        Snackbar.Add("KV bucket deleted.", Severity.Warning);
        await LoadKvBucketsAsync();
    }

    private Task ExportKvBucketsCsvAsync()
        => ExportKvBucketsAsync(
            "csv",
            "text/csv;charset=utf-8",
            items => TableExportHelpers.ToCsv(items, _kvBucketExportColumns),
            count => $"Exported {count} filtered KV bucket(s) as CSV.");

    private Task ExportKvBucketsJsonAsync()
        => ExportKvBucketsAsync(
            "json",
            "application/json;charset=utf-8",
            items => TableExportHelpers.ToJson(items, _kvBucketExportColumns),
            count => $"Exported {count} filtered KV bucket(s) as JSON.");

    private async Task ExportKvBucketsAsync(
        string extension,
        string contentType,
        Func<IReadOnlyList<KvBucketSummaryDto>, string> contentFactory,
        Func<int, string> successMessageFactory)
    {
        var items = FilteredKvBuckets;
        if (items.Count == 0)
            return;

        _isExportingKv = true;
        await InvokeAsync(StateHasChanged).ConfigureAwait(false);

        try
        {
            var content = contentFactory(items);
            var fileName = TableExportHelpers.BuildFileName("kv-buckets", extension);

            await JS.InvokeVoidAsync("fileDownloads.downloadText", fileName, content, contentType).ConfigureAwait(false);
            Snackbar.Add(successMessageFactory(items.Count), Severity.Success);
        }
        catch (InvalidOperationException)
        {
        }
        catch (JSDisconnectedException)
        {
        }
        catch (JSException ex)
        {
            Snackbar.Add(ex.Message, Severity.Error);
        }
        finally
        {
            _isExportingKv = false;
            await InvokeAsync(StateHasChanged).ConfigureAwait(false);
        }
    }

    // ── Objects ──────────────────────────────────────────────────────────

    private async Task OpenCreateObjDialog()
    {
        var dialog = await DialogService.ShowAsync<CreateObjectBucketDialog>("Create Object Bucket",
            new DialogOptions { MaxWidth = MaxWidth.Small, FullWidth = true });
        var result = await dialog.Result;
        if (result is { Canceled: false })
        {
            Snackbar.Add("Object bucket created.", Severity.Success);
            await LoadObjectBucketsAsync();
        }
    }

    private async Task DeleteObj(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return;

        var bucketName = name.Trim();
        var confirmed = await DialogService.ShowMessageBoxAsync(
            "Delete Object Bucket",
            $"Are you sure you want to delete object bucket '{bucketName}'?",
            yesText: "Delete",
            cancelText: "Cancel");

        if (confirmed != true)
            return;

        var result = await AdminClient.DeleteObjectBucketAsync(bucketName);
        if (!result.IsSuccess)
        {
            _error = result.ErrorMessage ?? "Failed to delete object bucket";
            return;
        }

        Snackbar.Add("Object bucket deleted.", Severity.Warning);
        await LoadObjectBucketsAsync();
    }

    private Task ExportObjectBucketsCsvAsync()
        => ExportObjectBucketsAsync(
            "csv",
            "text/csv;charset=utf-8",
            items => TableExportHelpers.ToCsv(items, _objectBucketExportColumns),
            count => $"Exported {count} filtered object bucket(s) as CSV.");

    private Task ExportObjectBucketsJsonAsync()
        => ExportObjectBucketsAsync(
            "json",
            "application/json;charset=utf-8",
            items => TableExportHelpers.ToJson(items, _objectBucketExportColumns),
            count => $"Exported {count} filtered object bucket(s) as JSON.");

    private async Task ExportObjectBucketsAsync(
        string extension,
        string contentType,
        Func<IReadOnlyList<ObjectBucketSummaryDto>, string> contentFactory,
        Func<int, string> successMessageFactory)
    {
        var items = FilteredObjectBuckets;
        if (items.Count == 0)
            return;

        _isExportingObjects = true;
        await InvokeAsync(StateHasChanged).ConfigureAwait(false);

        try
        {
            var content = contentFactory(items);
            var fileName = TableExportHelpers.BuildFileName("object-buckets", extension);

            await JS.InvokeVoidAsync("fileDownloads.downloadText", fileName, content, contentType).ConfigureAwait(false);
            Snackbar.Add(successMessageFactory(items.Count), Severity.Success);
        }
        catch (InvalidOperationException)
        {
        }
        catch (JSDisconnectedException)
        {
        }
        catch (JSException ex)
        {
            Snackbar.Add(ex.Message, Severity.Error);
        }
        finally
        {
            _isExportingObjects = false;
            await InvokeAsync(StateHasChanged).ConfigureAwait(false);
        }
    }

    private async Task LoadKvBucketsAsync()
    {
        _isLoading = true;
        _error = null;

        try
        {
            var result = await AdminClient.ListKvBucketsAsync();
            if (!result.IsSuccess || result.Value is null)
            {
                _kvBuckets = [];
                _error = result.ErrorMessage ?? "Failed to load KV buckets";
                return;
            }

            _kvBuckets = result.Value;
        }
        finally
        {
            _isLoading = false;
        }
    }

    private async Task LoadObjectBucketsAsync()
    {
        _isLoading = true;
        _error = null;

        try
        {
            var result = await AdminClient.ListObjectBucketsAsync();
            if (!result.IsSuccess || result.Value is null)
            {
                _objBuckets = [];
                _error = result.ErrorMessage ?? "Failed to load object buckets";
                return;
            }

            _objBuckets = result.Value;
        }
        finally
        {
            _isLoading = false;
        }
    }

    // ── Helpers ──────────────────────────────────────────────────────────

    private static string FormatBytes(long bytes) => bytes switch
    {
        < 1024          => $"{bytes} B",
        < 1024 * 1024   => $"{bytes / 1024.0:F1} KB",
        < 1024 * 1024 * 1024 => $"{bytes / (1024.0 * 1024):F1} MB",
        _               => $"{bytes / (1024.0 * 1024 * 1024):F2} GB"
    };

    private static bool MatchesBucketSearch(string? bucketName, string searchText)
        => string.IsNullOrWhiteSpace(searchText)
            || (!string.IsNullOrWhiteSpace(bucketName)
                && bucketName.Contains(searchText, StringComparison.OrdinalIgnoreCase));
}
