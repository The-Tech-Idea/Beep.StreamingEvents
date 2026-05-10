using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Services.Navigation;
using Beep.StreamingEvents.Web.Web.Services.Tools;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Tools;

public sealed partial class ToolsOverview : ComponentBase
{
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private IDiagnosticsWorkflowDomainService DiagnosticsWorkflowService { get; set; } = default!;
    [Inject] private IImportExportWorkflowDomainService ImportExportWorkflowService { get; set; } = default!;

    private static readonly IReadOnlyList<BreadcrumbItem> _breadcrumbs = BreadcrumbFactory.Tools();

    private bool _isLoading;
    private string? _error;
    private int _topicCount;
    private int _diagnosticWorkflowCount;
    private int _importExportWorkflowCount;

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
            _diagnosticWorkflowCount = DiagnosticsWorkflowService.GetWorkflows().Count;
            _importExportWorkflowCount = ImportExportWorkflowService.GetExportWorkflows().Count + ImportExportWorkflowService.GetImportWorkflows().Count;

            var topicsResult = await AdminClient.GetTopicsAsync(page: 1, pageSize: 250).ConfigureAwait(false);
            if (!topicsResult.IsSuccess || topicsResult.Value is null)
            {
                _topicCount = 0;
                _error = topicsResult.ErrorMessage ?? "Failed to load tool overview";
                return;
            }

            _topicCount = topicsResult.Value.TotalCount;
        }
        catch (Exception ex)
        {
            _topicCount = 0;
            _diagnosticWorkflowCount = 0;
            _importExportWorkflowCount = 0;
            _error = ex.Message;
        }
        finally
        {
            _isLoading = false;
        }
    }
}