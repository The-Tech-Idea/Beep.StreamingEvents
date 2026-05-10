using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Services.Navigation;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Reliability;

public sealed partial class ReliabilityOverview : ComponentBase
{
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;

    private static readonly IReadOnlyList<BreadcrumbItem> _breadcrumbs = BreadcrumbFactory.Reliability();

    private bool _isLoading;
    private string? _error;
    private int _dlqCount;
    private int _affectedTopicCount;
    private int _sagaCount;
    private int _outboxCount;

    protected override async Task OnInitializedAsync()
    {
        await LoadOverviewAsync().ConfigureAwait(false);
    }

    private async Task LoadOverviewAsync()
    {
        _isLoading = true;
        _error = null;

        try
        {
            var dlqTask = AdminClient.GetDlqEntriesAsync(page: 1, pageSize: 250);
            var sagaTask = AdminClient.GetSagaInstancesAsync(page: 1, pageSize: 250);
            var outboxTask = AdminClient.GetOutboxEntriesAsync(page: 1, pageSize: 250);

            await Task.WhenAll(dlqTask, sagaTask, outboxTask).ConfigureAwait(false);

            var dlqResult = await dlqTask.ConfigureAwait(false);
            if (!dlqResult.IsSuccess || dlqResult.Value is null)
            {
                _dlqCount = 0;
                _affectedTopicCount = 0;
                _error ??= dlqResult.ErrorMessage ?? "Failed to load DLQ summary";
            }
            else
            {
                _dlqCount = dlqResult.Value.TotalCount;
                _affectedTopicCount = dlqResult.Value.Items
                    .Select(item => item.Topic)
                    .Where(topic => !string.IsNullOrWhiteSpace(topic))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Count();
            }

            var sagaResult = await sagaTask.ConfigureAwait(false);
            if (!sagaResult.IsSuccess || sagaResult.Value is null)
            {
                _sagaCount = 0;
                _error ??= sagaResult.ErrorMessage ?? "Failed to load saga summary";
            }
            else
            {
                _sagaCount = sagaResult.Value.TotalCount;
            }

            var outboxResult = await outboxTask.ConfigureAwait(false);
            if (!outboxResult.IsSuccess || outboxResult.Value is null)
            {
                _outboxCount = 0;
                _error ??= outboxResult.ErrorMessage ?? "Failed to load outbox summary";
            }
            else
            {
                _outboxCount = outboxResult.Value.TotalCount;
            }
        }
        catch (Exception ex)
        {
            _error = ex.Message;
            _dlqCount = 0;
            _affectedTopicCount = 0;
            _sagaCount = 0;
            _outboxCount = 0;
        }
        finally
        {
            _isLoading = false;
        }
    }
}