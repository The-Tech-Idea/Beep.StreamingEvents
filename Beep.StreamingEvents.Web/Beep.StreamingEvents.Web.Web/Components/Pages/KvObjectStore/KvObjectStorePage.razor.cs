using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Components.Shared;
using Beep.StreamingEvents.Web.Web.Services.KvObjectStore;
using Beep.StreamingEvents.Web.Web.Services.Export;
using Beep.StreamingEvents.Web.Web.Services.Navigation;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents.Admin;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.KvObjectStore;

public partial class KvObjectStorePage
{
    private static readonly IReadOnlyList<TableExportColumn<KvBucketSummaryDto>> _kvBucketExportColumns =
        KvObjectStoreColumnRegistry.KvColumns;
    private static readonly IReadOnlyList<BreadcrumbItem> _breadcrumbs = BreadcrumbFactory.KvStore();

    private static readonly IReadOnlyList<TableExportColumn<ObjectBucketSummaryDto>> _objectBucketExportColumns =
        KvObjectStoreColumnRegistry.ObjectColumns;

    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private IKvObjectStoreDomainService DomainService { get; set; } = default!;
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

    private IReadOnlyList<KvBucketSummaryDto> FilteredKvBuckets =>
        DomainService.FilterKvBuckets(_kvBuckets, _kvSearchText);

    private IReadOnlyList<ObjectBucketSummaryDto> FilteredObjectBuckets =>
        DomainService.FilterObjectBuckets(_objBuckets, _objectSearchText);

    private long TotalKvKeys => DomainService.GetTotalKvKeys(_kvBuckets);
    private long TotalObjectBytes => DomainService.GetTotalObjectBytes(_objBuckets);

    private string KvEmptyStateMessage => DomainService.GetEmptyStateMessage(_kvBuckets.Count, "KV buckets");

    private string ObjectEmptyStateMessage => DomainService.GetEmptyStateMessage(_objBuckets.Count, "object buckets");

    private string KvSummaryText => DomainService.GetShowingSummary(FilteredKvBuckets.Count, _kvBuckets.Count, "KV bucket(s)");
    private string ObjectSummaryText => DomainService.GetShowingSummary(FilteredObjectBuckets.Count, _objBuckets.Count, "object bucket(s)");

    protected override async Task OnInitializedAsync()
    {
        await LoadKvBucketsAsync().ConfigureAwait(false);
    }

    private async Task OnTabChanged(int index)
    {
        _activeTabIndex = index;

        if (index == 0)
            await LoadKvBucketsAsync().ConfigureAwait(false);
        else
            await LoadObjectBucketsAsync().ConfigureAwait(false);
    }

    private Task ReloadActiveTabAsync() =>
        _activeTabIndex == 0 ? LoadKvBucketsAsync() : LoadObjectBucketsAsync();

    // ── KV ───────────────────────────────────────────────────────────────

    private Task OpenCreateKvDialog()
        => OpenCreateDialogAsync<CreateKvBucketDialog>("Create KV Bucket", "KV bucket created.", LoadKvBucketsAsync);

    private Task DeleteKv(string name)
        => DeleteBucketAsync(
            name,
            "Delete KV Bucket",
            bucketName => $"Are you sure you want to delete KV bucket '{bucketName}'?",
            bucketName => AdminClient.DeleteKvBucketAsync(bucketName),
            LoadKvBucketsAsync,
            "Failed to delete KV bucket",
            "KV bucket deleted.");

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

    private Task ExportKvBucketsAsync(
        string extension,
        string contentType,
        Func<IReadOnlyList<KvBucketSummaryDto>, string> contentFactory,
        Func<int, string> successMessageFactory)
        => ExportBucketsAsync(
            FilteredKvBuckets,
            "kv-buckets",
            extension,
            contentType,
            contentFactory,
            isBusy => _isExportingKv = isBusy,
            successMessageFactory);

    // ── Objects ──────────────────────────────────────────────────────────

    private Task OpenCreateObjDialog()
        => OpenCreateDialogAsync<CreateObjectBucketDialog>("Create Object Bucket", "Object bucket created.", LoadObjectBucketsAsync);

    private Task DeleteObj(string name)
        => DeleteBucketAsync(
            name,
            "Delete Object Bucket",
            bucketName => $"Are you sure you want to delete object bucket '{bucketName}'?",
            bucketName => AdminClient.DeleteObjectBucketAsync(bucketName),
            LoadObjectBucketsAsync,
            "Failed to delete object bucket",
            "Object bucket deleted.");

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

    private Task ExportObjectBucketsAsync(
        string extension,
        string contentType,
        Func<IReadOnlyList<ObjectBucketSummaryDto>, string> contentFactory,
        Func<int, string> successMessageFactory)
        => ExportBucketsAsync(
            FilteredObjectBuckets,
            "object-buckets",
            extension,
            contentType,
            contentFactory,
            isBusy => _isExportingObjects = isBusy,
            successMessageFactory);

    private Task LoadKvBucketsAsync()
        => LoadBucketsAsync(
            () => AdminClient.ListKvBucketsAsync(),
            buckets => _kvBuckets = buckets,
            "Failed to load KV buckets");

    private Task LoadObjectBucketsAsync()
        => LoadBucketsAsync(
            () => AdminClient.ListObjectBucketsAsync(),
            buckets => _objBuckets = buckets,
            "Failed to load object buckets");

    // ── Helpers ──────────────────────────────────────────────────────────

    private string FormatBytes(long bytes)
        => DomainService.FormatBytes(bytes);

    private async Task OpenCreateDialogAsync<TDialog>(
        string title,
        string successMessage,
        Func<Task> reloadAsync)
        where TDialog : IComponent
    {
        var dialog = await DialogService.ShowAsync<TDialog>(
            title,
            new DialogOptions { MaxWidth = MaxWidth.Small, FullWidth = true }).ConfigureAwait(false);

        var result = await dialog.Result.ConfigureAwait(false);
        if (result is not { Canceled: false })
            return;

        Snackbar.Add(successMessage, Severity.Success);
        await reloadAsync().ConfigureAwait(false);
    }

    private async Task DeleteBucketAsync(
        string name,
        string dialogTitle,
        Func<string, string> confirmationMessageFactory,
        Func<string, Task<OperationResult<bool>>> deleteAsync,
        Func<Task> reloadAsync,
        string failureMessage,
        string successMessage)
    {
        if (string.IsNullOrWhiteSpace(name))
            return;

        var bucketName = name.Trim();
        var confirmed = await DialogService.ShowMessageBoxAsync(
            dialogTitle,
            confirmationMessageFactory(bucketName),
            yesText: "Delete",
            cancelText: "Cancel").ConfigureAwait(false);

        if (confirmed != true)
            return;

        var result = await deleteAsync(bucketName).ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            _error = result.ErrorMessage ?? failureMessage;
            return;
        }

        Snackbar.Add(successMessage, Severity.Warning);
        await reloadAsync().ConfigureAwait(false);
    }

    private async Task LoadBucketsAsync<TBucket>(
        Func<Task<OperationResult<IReadOnlyList<TBucket>>>> loadAsync,
        Action<IReadOnlyList<TBucket>> setBuckets,
        string failureMessage)
    {
        _isLoading = true;
        _error = null;

        try
        {
            var result = await loadAsync().ConfigureAwait(false);
            if (!result.IsSuccess || result.Value is null)
            {
                setBuckets([]);
                _error = result.ErrorMessage ?? failureMessage;
                return;
            }

            setBuckets(result.Value);
        }
        finally
        {
            _isLoading = false;
        }
    }

    private async Task ExportBucketsAsync<TBucket>(
        IReadOnlyList<TBucket> items,
        string filePrefix,
        string extension,
        string contentType,
        Func<IReadOnlyList<TBucket>, string> contentFactory,
        Action<bool> setBusy,
        Func<int, string> successMessageFactory)
    {
        if (items.Count == 0)
            return;

        setBusy(true);
        await InvokeAsync(StateHasChanged).ConfigureAwait(false);

        try
        {
            var content = contentFactory(items);
            var fileName = TableExportHelpers.BuildFileName(filePrefix, extension);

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
            setBusy(false);
            await InvokeAsync(StateHasChanged).ConfigureAwait(false);
        }
    }
}
