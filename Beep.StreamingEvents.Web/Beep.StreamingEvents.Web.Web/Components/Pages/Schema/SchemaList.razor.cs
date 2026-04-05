using Microsoft.AspNetCore.Components;
using Beep.StreamingEvents.Web.Contracts.Services;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;
using MudBlazor;

namespace Beep.StreamingEvents.Web.Web.Components.Pages.Schema;

/// <summary>View model for the grouped subject row.</summary>
public sealed record SubjectSummary(
    string Subject, int VersionCount, string Format,
    string Compatibility, DateTimeOffset LastRegistered, int LatestVersion);

public sealed partial class SchemaList
{
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;

    private const int PageSize = 250;
    private string _searchTerm = string.Empty;
    private string _formatFilter = string.Empty;
    private bool _showRegister;
    private bool _isLoading;
    private string? _error;
    private SubjectSummary? _deleteTarget;
    private IReadOnlyList<SchemaDto> _items = [];
    private MudMessageBox? _deleteBox;

    protected override async Task OnInitializedAsync()
    {
        await LoadSchemasAsync();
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
                var result = await AdminClient.GetSchemasAsync(page, PageSize);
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

    private void OpenRegisterDialog() => _showRegister = true;

    private async Task CloseRegisterDialog(bool registered)
    {
        _showRegister = false;
        if (registered)
        {
            Snackbar.Add("Schema registered successfully.", Severity.Success);
            await LoadSchemasAsync();
        }
    }

    private async Task PromptDelete(SubjectSummary subject)
    {
        _deleteTarget = subject;
        StateHasChanged();

        var result = await _deleteBox!.ShowAsync();
        if (result == true)
        {
            var deleteResult = await AdminClient.DeleteSchemaAsync(subject.Subject, subject.LatestVersion);
            if (!deleteResult.IsSuccess)
            {
                _error = deleteResult.ErrorMessage ?? $"Failed to delete schema '{subject.Subject}' v{subject.LatestVersion}";
            }
            else
            {
                Snackbar.Add($"Schema '{subject.Subject}' v{subject.LatestVersion} deleted.", Severity.Warning);
                await LoadSchemasAsync();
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
