using System.Globalization;
using Microsoft.AspNetCore.Components;
using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Components.Shared;
using Beep.StreamingEvents.Web.Web.Constants;
using Beep.StreamingEvents.Web.Web.Services.Navigation;
using Microsoft.JSInterop;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Schema;

/// <summary>View model for the grouped subject row.</summary>
public sealed record SubjectSummary(
    string Subject, int VersionCount, string Format,
    string Compatibility, DateTimeOffset LastRegistered, int LatestVersion);

public sealed partial class SchemaList
{
    private static readonly IReadOnlyList<TableExportColumn<SubjectSummary>> _subjectExportColumns =
    [
        new("Subject", item => item.Subject),
        new("Versions", item => item.VersionCount),
        new("Format", item => item.Format),
        new("Compatibility", item => item.Compatibility),
        new("Last Registered", item => item.LastRegistered.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture)),
        new("Latest Version", item => item.LatestVersion),
    ];

    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;

    [Parameter]
    [SupplyParameterFromQuery(Name = "topic")]
    public string? TopicName { get; set; }

    [Parameter]
    [SupplyParameterFromQuery(Name = "stream")]
    public string? LegacyTopicName { get; set; }

    [Parameter]
    [SupplyParameterFromQuery(Name = "cluster")]
    public string? ClusterId { get; set; }

    private const int PageSize = 250;
    private string _searchTerm = string.Empty;
    private string _formatFilter = string.Empty;
    private bool _showRegister;
    private bool _isLoading;
    private bool _isExporting;
    private string? _error;
    private string? _appliedTopicName;
    private SubjectSummary? _deleteTarget;
    private IReadOnlyList<SchemaDto> _items = [];
    private MudMessageBox? _deleteBox;

    private string? SelectedTopicName => string.IsNullOrWhiteSpace(TopicName) ? LegacyTopicName : TopicName;

    private IReadOnlyList<BreadcrumbItem> Breadcrumbs => BreadcrumbFactory.Schemas(SelectedTopicName, ClusterId);
    private string TopicsWorkspaceRoute => NavConstants.TopicsWorkspaceForCluster(ClusterId);
    private string TopicsWorkspaceLabel => string.IsNullOrWhiteSpace(ClusterId) ? "Topics overview" : "Cluster topics";
    private string TopicServicesRoute => string.IsNullOrWhiteSpace(SelectedTopicName)
        ? TopicsWorkspaceRoute
        : NavConstants.TopicServices(SelectedTopicName, ClusterId);

    protected override async Task OnInitializedAsync()
    {
        ApplyTopicFilterFromRoute();
        await LoadSchemasAsync().ConfigureAwait(false);
    }

    protected override void OnParametersSet()
    {
        ApplyTopicFilterFromRoute();
    }

    private void ApplyTopicFilterFromRoute()
    {
        if (string.Equals(_appliedTopicName, SelectedTopicName, StringComparison.Ordinal))
            return;

        _appliedTopicName = SelectedTopicName;
        _searchTerm = SelectedTopicName ?? string.Empty;
    }

    private async Task LoadSchemasAsync()
    {
        _isLoading = true;
        _error = null;

        try
        {
            var schemas = new List<SchemaDto>();
            var page = 1;

            while (true)
            {
                var result = await AdminClient.GetSchemasAsync(page, PageSize).ConfigureAwait(false);
                if (!result.IsSuccess || result.Value is null)
                {
                    _items = [];
                    _error = result.ErrorMessage ?? "Failed to load schemas";
                    return;
                }

                schemas.AddRange(result.Value.Items);

                if (schemas.Count >= result.Value.TotalCount || result.Value.Items.Count == 0)
                    break;

                page++;
            }

            _items = schemas;
        }
        finally
        {
            _isLoading = false;
        }
    }

    private IEnumerable<SubjectSummary> FilteredSubjects =>
        _items
        .GroupBy(s => s.Subject)
        .Select(g =>
        {
            var latest = g.OrderByDescending(x => x.Version).First();
            return new SubjectSummary(
                g.Key, g.Count(), latest.Format,
                latest.Compatibility, latest.RegisteredAt ?? default, latest.Version);
        })
        .Where(s =>
            (string.IsNullOrEmpty(_formatFilter) || s.Format.Equals(_formatFilter, StringComparison.OrdinalIgnoreCase)) &&
            (string.IsNullOrWhiteSpace(_searchTerm) || s.Subject.Contains(_searchTerm, StringComparison.OrdinalIgnoreCase)));

    private Task ExportSubjectsCsvAsync()
        => ExportSubjectsAsync(
            "csv",
            "text/csv;charset=utf-8",
            items => TableExportHelpers.ToCsv(items, _subjectExportColumns),
            count => $"Exported {count} filtered schema subject(s) as CSV.");

    private Task ExportSubjectsJsonAsync()
        => ExportSubjectsAsync(
            "json",
            "application/json;charset=utf-8",
            items => TableExportHelpers.ToJson(items, _subjectExportColumns),
            count => $"Exported {count} filtered schema subject(s) as JSON.");

    private async Task ExportSubjectsAsync(
        string extension,
        string contentType,
        Func<IReadOnlyList<SubjectSummary>, string> contentFactory,
        Func<int, string> successMessageFactory)
    {
        var items = FilteredSubjects.ToList();
        if (items.Count == 0)
            return;

        _isExporting = true;
        await InvokeAsync(StateHasChanged).ConfigureAwait(false);

        try
        {
            var content = contentFactory(items);
            var fileName = TableExportHelpers.BuildFileName("schema-subjects", extension);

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
            _isExporting = false;
            await InvokeAsync(StateHasChanged).ConfigureAwait(false);
        }
    }

    private void OpenRegisterDialog() => _showRegister = true;

    private async Task CloseRegisterDialog(bool registered)
    {
        _showRegister = false;
        if (registered)
        {
            Snackbar.Add("Schema registered successfully.", Severity.Success);
            await LoadSchemasAsync().ConfigureAwait(false);
        }
    }

    private async Task PromptDelete(SubjectSummary subject)
    {
        _deleteTarget = subject;
        StateHasChanged();

        var result = await _deleteBox!.ShowAsync().ConfigureAwait(false);
        if (result == true)
        {
            var deleteResult = await AdminClient.DeleteSchemaAsync(subject.Subject, subject.LatestVersion).ConfigureAwait(false);
            if (!deleteResult.IsSuccess)
            {
                _error = deleteResult.ErrorMessage ?? $"Failed to delete schema '{subject.Subject}' v{subject.LatestVersion}";
            }
            else
            {
                Snackbar.Add($"Schema '{subject.Subject}' v{subject.LatestVersion} deleted.", Severity.Warning);
                await LoadSchemasAsync().ConfigureAwait(false);
            }
        }

        _deleteTarget = null;
    }

    private static MudBlazor.Color FormatColor(string format) => format.ToLowerInvariant() switch
    {
        "json"     => MudBlazor.Color.Primary,
        "avro"     => MudBlazor.Color.Secondary,
        "protobuf" => MudBlazor.Color.Info,
        _          => MudBlazor.Color.Default
    };

    private static MudBlazor.Color CompatColor(string compat) => compat.ToUpperInvariant() switch
    {
        "BACKWARD" => MudBlazor.Color.Info,
        "FORWARD"  => MudBlazor.Color.Warning,
        "FULL"     => MudBlazor.Color.Success,
        _          => MudBlazor.Color.Default
    };
}
