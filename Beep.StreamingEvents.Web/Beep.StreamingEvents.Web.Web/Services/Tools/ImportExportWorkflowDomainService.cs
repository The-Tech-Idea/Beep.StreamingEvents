using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Services.Tools;

public interface IImportExportWorkflowDomainService
{
    IReadOnlyList<ImportExportWorkflowDefinition> GetExportWorkflows();
    IReadOnlyList<ImportExportWorkflowDefinition> GetImportWorkflows();
    ImportExportWorkflowDefinition GetExportWorkflow(string key);
    ImportExportWorkflowDefinition GetImportWorkflow(string key);
    string GetLastImportSummary(int? successCount, int? failureCount);
    string GetExportActionText(string workflowKey);
    string GetImportActionText(string workflowKey, bool dryRun);
    string GetImportResultMessage(bool dryRun, int successCount, int failureCount);
    string BuildExportFileName(string workflowKey, DateTime timestamp);
    string BuildImportPreviewText(string workflowKey, string fileName, bool dryRun, bool overwriteExisting);
}

public sealed class ImportExportWorkflowDomainService : IImportExportWorkflowDomainService
{
    private static readonly IReadOnlyList<ImportExportWorkflowDefinition> ExportWorkflows =
    [
        new("config", "Cluster package", "Export cluster structure, topic definitions, schema settings, and operator configuration.", "Use this when you need a restorable package of how the platform is configured today.", Icons.Material.Filled.SettingsSuggest, Color.Primary),
        new("data", "Topic snapshot", "Take a bounded export of one topic for replay, diagnostics, or offline handoff.", "Use this when the goal is moving message data rather than full environment setup.", Icons.Material.Filled.Topic, Color.Success),
        new("schemas", "Schema bundle", "Capture schema registry subjects and versions into one portable file.", "Use this when payload contracts need to move ahead of the data itself.", Icons.Material.Filled.Schema, Color.Info),
        new("connectors", "Connector package", "Export connector definitions for deployment review or environment promotion.", "Use this when integration setup must move without copying topic data.", Icons.Material.Filled.Cable, Color.Warning)
    ];

    private static readonly IReadOnlyList<ImportExportWorkflowDefinition> ImportWorkflows =
    [
        new("config", "Restore cluster package", "Validate or restore a previously exported cluster configuration package.", "Use dry run first when you want to see what would change before applying it.", Icons.Material.Filled.UploadFile, Color.Primary),
        new("data", "Replay topic snapshot", "Validate or import a topic snapshot into the current environment.", "Use this when you need to seed or replay data into a topic workflow.", Icons.Material.Filled.Publish, Color.Success)
    ];

    public IReadOnlyList<ImportExportWorkflowDefinition> GetExportWorkflows() => ExportWorkflows;

    public IReadOnlyList<ImportExportWorkflowDefinition> GetImportWorkflows() => ImportWorkflows;

    public ImportExportWorkflowDefinition GetExportWorkflow(string key)
        => ExportWorkflows.FirstOrDefault(workflow => string.Equals(workflow.Key, key, StringComparison.OrdinalIgnoreCase))
           ?? ExportWorkflows[0];

    public ImportExportWorkflowDefinition GetImportWorkflow(string key)
        => ImportWorkflows.FirstOrDefault(workflow => string.Equals(workflow.Key, key, StringComparison.OrdinalIgnoreCase))
           ?? ImportWorkflows[0];

    public string GetLastImportSummary(int? successCount, int? failureCount)
    {
        if (!successCount.HasValue && !failureCount.HasValue)
            return "Not run";

        var failed = failureCount ?? 0;
        var succeeded = successCount ?? 0;
        return failed > 0
            ? $"{succeeded} ok / {failed} failed"
            : $"{succeeded} ok";
    }

    public string GetExportActionText(string workflowKey) => workflowKey switch
    {
        "config" => "Create cluster package",
        "data" => "Create topic snapshot",
        "schemas" => "Create schema bundle",
        "connectors" => "Create connector package",
        _ => "Create export"
    };

    public string GetImportActionText(string workflowKey, bool dryRun)
    {
        if (dryRun)
            return "Run validation";

        return workflowKey switch
        {
            "config" => "Restore package",
            "data" => "Import topic data",
            _ => "Import"
        };
    }

    public string GetImportResultMessage(bool dryRun, int successCount, int failureCount)
    {
        if (dryRun)
            return $"Validation complete. {successCount} item(s) ready to apply{(failureCount > 0 ? $", {failureCount} issue(s) found." : ".")}";

        return $"Import complete! {successCount} succeeded, {failureCount} failed.";
    }

    public string BuildExportFileName(string workflowKey, DateTime timestamp)
    {
        var prefix = workflowKey switch
        {
            "config" => "beep-cluster-package",
            "data" => "beep-topic-snapshot",
            "schemas" => "beep-schema-bundle",
            "connectors" => "beep-connector-package",
            _ => "beep-export"
        };

        return $"{prefix}-{timestamp:yyyyMMdd-HHmmss}.json";
    }

    public string BuildImportPreviewText(string workflowKey, string fileName, bool dryRun, bool overwriteExisting)
    {
        var workflow = GetImportWorkflow(workflowKey);
        var target = string.IsNullOrWhiteSpace(fileName) ? "the selected file" : fileName;
        var mode = dryRun ? "validate" : "apply";
        var overwrite = overwriteExisting ? " Existing items may be replaced." : " Existing items will be preserved when possible.";
        return $"{workflow.Title}: {mode} {target}.{overwrite}";
    }
}

public sealed record ImportExportWorkflowDefinition(
    string Key,
    string Title,
    string Description,
    string Guidance,
    string Icon,
    Color Color);