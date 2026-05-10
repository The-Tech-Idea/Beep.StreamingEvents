using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Constants;
using Beep.StreamingEvents.Web.Web.Services.Navigation;
using Microsoft.AspNetCore.Components;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Schema;

public sealed partial class SchemaDetail
{
    [Parameter] public string Subject { get; set; } = string.Empty;

    [Parameter]
    [SupplyParameterFromQuery(Name = "topic")]
    public string? TopicName { get; set; }

    [Parameter]
    [SupplyParameterFromQuery(Name = "stream")]
    public string? LegacyTopicName { get; set; }

    [Parameter]
    [SupplyParameterFromQuery(Name = "cluster")]
    public string? ClusterId { get; set; }

    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private NavigationManager Nav { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;

    private const int PageSize = 250;
    private int _selectedVersion = 1;
    private bool _showRegister;
    private bool _showValidate;
    private bool _showCompat;
    private bool _showDiff;
    private bool _isLoading;
    private string? _error;
    private SchemaDto? _schema;
    private SchemaDto? _previousSchema;
    private IReadOnlyList<SchemaDto> _subjectVersions = [];
    private MudMessageBox? _deleteBox;

    private List<BreadcrumbItem> _breadcrumbs = [];
    private string? SelectedTopicName => string.IsNullOrWhiteSpace(TopicName) ? LegacyTopicName : TopicName;
    private string SchemasRoute => string.IsNullOrWhiteSpace(SelectedTopicName)
        ? NavConstants.SchemasForCluster(ClusterId)
        : NavConstants.TopicSchemas(SelectedTopicName, ClusterId);
    private string SchemasRouteLabel => string.IsNullOrWhiteSpace(SelectedTopicName)
        ? (string.IsNullOrWhiteSpace(ClusterId) ? "All schemas" : "Cluster schemas")
        : "Topic schemas";

    /// <summary>All versions of this subject from the schema list.</summary>
    private IReadOnlyList<int> AvailableVersions =>
        _subjectVersions
        .Where(s => s.Subject.Equals(Subject, StringComparison.OrdinalIgnoreCase))
        .Select(s => s.Version)
        .OrderBy(v => v)
        .ToList();

    protected override async Task OnParametersSetAsync()
    {
        _breadcrumbs = BreadcrumbFactory.SchemaDetail(Subject, SelectedTopicName, ClusterId);

        _showDiff = false;
        _previousSchema = null;

        if (!string.IsNullOrWhiteSpace(Subject))
            await LoadSubjectAsync().ConfigureAwait(false);
    }

    private async Task LoadSubjectAsync()
    {
        await LoadSubjectVersionsAsync().ConfigureAwait(false);

        var versions = AvailableVersions;
        if (versions.Count == 0)
        {
            _schema = null;
            return;
        }

        if (!versions.Contains(_selectedVersion))
            _selectedVersion = versions[^1];

        await LoadCurrentVersionAsync().ConfigureAwait(false);
    }

    private async Task LoadSubjectVersionsAsync()
    {
        _error = null;

        var items = new List<SchemaDto>();
        var page = 1;

        while (true)
        {
            var result = await AdminClient.GetSchemasAsync(page, PageSize).ConfigureAwait(false);
            if (!result.IsSuccess || result.Value is null)
            {
                _subjectVersions = [];
                _error = result.ErrorMessage ?? $"Failed to load schema versions for '{Subject}'";
                return;
            }

            items.AddRange(result.Value.Items.Where(s => s.Subject.Equals(Subject, StringComparison.OrdinalIgnoreCase)));

            if (page * PageSize >= result.Value.TotalCount || result.Value.Items.Count == 0)
                break;

            page++;
        }

        _subjectVersions = items
            .OrderBy(s => s.Version)
            .ToList();
    }

    private async Task OnVersionChanged(int version)
    {
        _selectedVersion = version;
        _showDiff = false;
        _previousSchema = null;
        await LoadCurrentVersionAsync().ConfigureAwait(false);
    }

    private async Task LoadCurrentVersionAsync()
    {
        if (_selectedVersion <= 0)
            return;

        _isLoading = true;
        _error = null;

        try
        {
            var result = await AdminClient.GetSchemaDetailAsync(Subject, _selectedVersion).ConfigureAwait(false);
            if (!result.IsSuccess || result.Value is null)
            {
                _schema = null;
                _error = result.ErrorMessage ?? $"Failed to load schema '{Subject}' v{_selectedVersion}";
                return;
            }

            _schema = result.Value;
        }
        finally
        {
            _isLoading = false;
        }
    }

    private async Task ToggleDiff()
    {
        _showDiff = !_showDiff;

        if (!_showDiff)
        {
            _previousSchema = null;
            return;
        }

        if (_previousSchema is null && _selectedVersion > 1)
        {
            var previousResult = await AdminClient.GetSchemaDetailAsync(Subject, _selectedVersion - 1).ConfigureAwait(false);
            if (!previousResult.IsSuccess || previousResult.Value is null)
            {
                _showDiff = false;
                _error = previousResult.ErrorMessage ?? $"Failed to load previous schema version for '{Subject}'";
                return;
            }

            _previousSchema = previousResult.Value;
        }
    }

    private void OpenRegisterDialog() => _showRegister = true;

    private async Task CloseRegisterDialog(bool registered)
    {
        _showRegister = false;
        if (registered)
        {
            Snackbar.Add("New version registered.", Severity.Success);
            await LoadSubjectVersionsAsync().ConfigureAwait(false);
            if (AvailableVersions.Count > 0)
            {
                _selectedVersion = AvailableVersions[^1];
                await LoadCurrentVersionAsync().ConfigureAwait(false);
            }
        }
    }

    private void OpenValidateDialog()  => _showValidate = true;
    private void OpenCompatDialog()    => _showCompat   = true;

    private async Task PromptDelete()
    {
        var result = await _deleteBox!.ShowAsync().ConfigureAwait(false);
        if (result == true)
        {
            var deleteResult = await AdminClient.DeleteSchemaAsync(Subject, _selectedVersion).ConfigureAwait(false);
            if (!deleteResult.IsSuccess)
            {
                _error = deleteResult.ErrorMessage ?? $"Failed to delete schema '{Subject}' v{_selectedVersion}";
                return;
            }

            Snackbar.Add($"Deleted {Subject} v{_selectedVersion}.", Severity.Warning);
            await LoadSubjectVersionsAsync().ConfigureAwait(false);

            if (AvailableVersions.Count == 0)
            {
                Nav.NavigateTo(SchemasRoute);
                return;
            }

            _selectedVersion = AvailableVersions[^1];
            _showDiff = false;
            _showValidate = false;
            _showCompat = false;
            _previousSchema = null;
            await LoadCurrentVersionAsync().ConfigureAwait(false);
        }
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
