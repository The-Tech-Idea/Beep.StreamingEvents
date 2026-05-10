using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Services.Navigation;
using Beep.StreamingEvents.Web.Web.Services.Tools;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Tools;

public partial class ImportExportPage : ComponentBase
{
    private static readonly IReadOnlyList<BreadcrumbItem> _breadcrumbs = BreadcrumbFactory.ToolsImportExport();

    [Inject] private NavigationManager Nav { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private IImportExportWorkflowDomainService WorkflowService { get; set; } = default!;

    private string _exportType = "config";
    private bool _exportTopics = true;
    private bool _exportConsumers = true;
    private bool _exportSchemas = true;
    private bool _exportConnectors;
    private string _exportTopic = string.Empty;
    private int _maxMessages = 1000;
    private bool _exporting;
    private string? _exportResult;
    private List<TopicSummaryDto> _topics = [];

    private IBrowserFile? _importFile;
    private string _importType = "config";
    private bool _dryRunImport = true;
    private bool _overwriteExisting;
    private ImportResultInfo? _importResult;

    private IReadOnlyList<ImportExportWorkflowDefinition> ExportWorkflows => WorkflowService.GetExportWorkflows();
    private IReadOnlyList<ImportExportWorkflowDefinition> ImportWorkflows => WorkflowService.GetImportWorkflows();
    private ImportExportWorkflowDefinition SelectedExportWorkflow => WorkflowService.GetExportWorkflow(_exportType);
    private ImportExportWorkflowDefinition SelectedImportWorkflow => WorkflowService.GetImportWorkflow(_importType);
    private string ExportActionText => WorkflowService.GetExportActionText(_exportType);
    private string ImportActionText => WorkflowService.GetImportActionText(_importType, _dryRunImport);
    private string ImportFileLabel => _importFile?.Name ?? "None";
    private string LastImportSummary => WorkflowService.GetLastImportSummary(_importResult?.SuccessCount, _importResult?.FailureCount);
    private string ImportPreviewText => WorkflowService.BuildImportPreviewText(_importType, _importFile?.Name ?? string.Empty, _dryRunImport, _overwriteExisting);
    private string ImportResultMessage => WorkflowService.GetImportResultMessage(_importResult?.DryRun ?? false, _importResult?.SuccessCount ?? 0, _importResult?.FailureCount ?? 0);
    private Severity ImportResultSeverity => (_importResult?.FailureCount ?? 0) > 0 ? Severity.Warning : Severity.Success;

    protected override async Task OnInitializedAsync()
    {
        try
        {
            var result = await AdminClient.GetTopicsAsync(page: 1, pageSize: 100).ConfigureAwait(false);
            if (result.IsSuccess && result.Value is not null)
            {
                _topics = result.Value.Items.ToList();
                _exportTopic = _topics.FirstOrDefault()?.Name ?? string.Empty;
            }
        }
        catch
        {
        }
    }

    private void SelectExportWorkflow(string workflowKey)
    {
        _exportType = workflowKey;
        _exportResult = null;
    }

    private void SelectImportWorkflow(string workflowKey)
    {
        _importType = workflowKey;
        _importResult = null;
    }

    private async Task DoExport()
    {
        _exporting = true;
        await Task.Delay(1500).ConfigureAwait(false);
        _exporting = false;
        _exportResult = WorkflowService.BuildExportFileName(_exportType, DateTime.Now);
    }

    private void DownloadExport()
        => Snackbar.Add($"{SelectedExportWorkflow.Title} download started (simulated).", Severity.Info);

    private void OnFileUpload(IBrowserFile? file)
    {
        _importFile = file;
        _importResult = null;
    }

    private Task PreviewImport()
    {
        Snackbar.Add(ImportPreviewText, Severity.Info);
        return Task.CompletedTask;
    }

    private async Task DoImport()
    {
        await Task.Delay(1000).ConfigureAwait(false);
        _importResult = new ImportResultInfo(
            SuccessCount: 3,
            FailureCount: 0,
            Errors: Array.Empty<string>(),
            DryRun: _dryRunImport);
    }

    private sealed record ImportResultInfo(int SuccessCount, int FailureCount, IEnumerable<string> Errors, bool DryRun);
}