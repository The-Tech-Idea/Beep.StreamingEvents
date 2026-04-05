using Beep.StreamingEvents.Web.Contracts.Services;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.KvObjectStore;

public partial class KvObjectStorePage
{
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private IDialogService DialogService { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;

    private bool _isLoading;
    private string? _error;
    private IReadOnlyList<KvBucketSummaryDto> _kvBuckets = [];
    private IReadOnlyList<ObjectBucketSummaryDto> _objBuckets = [];

    protected override async Task OnInitializedAsync()
    {
        await LoadKvBucketsAsync();
    }

    private async Task OnTabChanged(int index)
    {
        if (index == 0)
            await LoadKvBucketsAsync();
        else
            await LoadObjectBucketsAsync();
    }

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
        var result = await AdminClient.DeleteKvBucketAsync(name);
        if (!result.IsSuccess)
        {
            _error = result.ErrorMessage ?? "Failed to delete KV bucket";
            return;
        }

        Snackbar.Add("KV bucket deleted.", Severity.Warning);
        await LoadKvBucketsAsync();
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
        var result = await AdminClient.DeleteObjectBucketAsync(name);
        if (!result.IsSuccess)
        {
            _error = result.ErrorMessage ?? "Failed to delete object bucket";
            return;
        }

        Snackbar.Add("Object bucket deleted.", Severity.Warning);
        await LoadObjectBucketsAsync();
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
}
