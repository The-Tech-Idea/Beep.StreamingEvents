using System.Linq;
using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Services.Navigation;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Platform;

public sealed partial class PlatformOverview : ComponentBase
{
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;

    private static readonly IReadOnlyList<BreadcrumbItem> _breadcrumbs = BreadcrumbFactory.Platform();

    private bool _isLoading;
    private string? _error;
    private int _connectorCount;
    private int _runningFunctionCount;
    private int _remoteClusterCount;
    private int _storageBucketCount;

    protected override async Task OnInitializedAsync()
    {
        await LoadOverviewAsync().ConfigureAwait(false);
    }

    private async Task LoadOverviewAsync()
    {
        _isLoading = true;
        _error = null;
        var successfulSummaryCount = 0;

        try
        {
            var connectorsTask = AdminClient.ListConnectorsAsync();
            var functionsTask = AdminClient.ListFunctionsAsync();
            var remoteClustersTask = AdminClient.ListRemoteClustersAsync();
            var kvBucketsTask = AdminClient.ListKvBucketsAsync();
            var objectBucketsTask = AdminClient.ListObjectBucketsAsync();

            await Task.WhenAll(connectorsTask, functionsTask, remoteClustersTask, kvBucketsTask, objectBucketsTask).ConfigureAwait(false);

            var connectorsResult = await connectorsTask.ConfigureAwait(false);
            if (!connectorsResult.IsSuccess || connectorsResult.Value is null)
            {
                _connectorCount = 0;
            }
            else
            {
                _connectorCount = connectorsResult.Value.Count;
                successfulSummaryCount++;
            }

            var functionsResult = await functionsTask.ConfigureAwait(false);
            if (!functionsResult.IsSuccess || functionsResult.Value is null)
            {
                _runningFunctionCount = 0;
            }
            else
            {
                _runningFunctionCount = functionsResult.Value.Count(item => string.Equals(item.Status, "Running", StringComparison.OrdinalIgnoreCase));
                successfulSummaryCount++;
            }

            var remoteClustersResult = await remoteClustersTask.ConfigureAwait(false);
            if (!remoteClustersResult.IsSuccess || remoteClustersResult.Value is null)
            {
                _remoteClusterCount = 0;
            }
            else
            {
                _remoteClusterCount = remoteClustersResult.Value.Count;
                successfulSummaryCount++;
            }

            var kvBucketsResult = await kvBucketsTask.ConfigureAwait(false);
            var objectBucketsResult = await objectBucketsTask.ConfigureAwait(false);
            var kvBucketCount = kvBucketsResult.IsSuccess && kvBucketsResult.Value is not null
                ? kvBucketsResult.Value.Count
                : 0;
            var objectBucketCount = objectBucketsResult.IsSuccess && objectBucketsResult.Value is not null
                ? objectBucketsResult.Value.Count
                : 0;
            _storageBucketCount = kvBucketCount + objectBucketCount;

            if (kvBucketsResult.IsSuccess || objectBucketsResult.IsSuccess)
            {
                successfulSummaryCount++;
            }

            if (successfulSummaryCount == 0)
            {
                _error = connectorsResult.ErrorMessage
                    ?? functionsResult.ErrorMessage
                    ?? remoteClustersResult.ErrorMessage
                    ?? kvBucketsResult.ErrorMessage
                    ?? objectBucketsResult.ErrorMessage
                    ?? "Platform overview data is currently unavailable.";
            }
        }
        catch (Exception ex)
        {
            _error = ex.Message;
            _connectorCount = 0;
            _runningFunctionCount = 0;
            _remoteClusterCount = 0;
            _storageBucketCount = 0;
        }
        finally
        {
            _isLoading = false;
        }
    }
}