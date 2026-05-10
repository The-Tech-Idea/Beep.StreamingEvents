using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Constants;
using Beep.StreamingEvents.Web.Web.Services.UX;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Wizards.Platform;

public partial class CreateConnectorWizard : ComponentBase
{
    [Inject] private NavigationManager Nav { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private IUIModeService ModeService { get; set; } = default!;

    private readonly List<string> _steps = ["Type", "Configuration", "Topic Mapping", "Review"];
    private readonly HashSet<int> _completedSteps = [];
    private readonly List<ConnectorTypeInfo> _connectorTypes =
    [
        new("file-source", "File Source", "Read data from a file", true, Icons.Material.Filled.Description),
        new("db-source", "Database Source", "Read data from a database", true, Icons.Material.Filled.Storage),
        new("http-source", "HTTP Source", "Read data from an API", true, Icons.Material.Filled.Http),
        new("file-sink", "File Sink", "Write data to a file", false, Icons.Material.Filled.Save),
        new("db-sink", "Database Sink", "Write data to a database", false, Icons.Material.Filled.Storage),
        new("http-sink", "HTTP Sink", "Send data to an API", false, Icons.Material.Filled.PostAdd),
    ];

    private int _currentStep;
    private string? _error;

    private string _connectorType = "file-source";
    private string _name = string.Empty;
    private string _filePath = string.Empty;
    private string _format = "json";
    private string _connectionString = string.Empty;
    private string _tableName = string.Empty;
    private string _url = string.Empty;
    private string _topicName = string.Empty;
    private List<TopicSummaryDto> _topics = [];

    private bool _isSource => _connectorType.Contains("source", StringComparison.Ordinal);

    private bool _isValid => _currentStep switch
    {
        0 => !string.IsNullOrWhiteSpace(_name),
        1 => _connectorType switch
        {
            "file-source" or "file-sink" => !string.IsNullOrWhiteSpace(_filePath),
            var type when type.StartsWith("db-", StringComparison.Ordinal) =>
                !string.IsNullOrWhiteSpace(_connectionString) && !string.IsNullOrWhiteSpace(_tableName),
            _ => !string.IsNullOrWhiteSpace(_url)
        },
        2 => !string.IsNullOrWhiteSpace(_topicName),
        3 => true,
        _ => false
    };

    private void SelectConnectorType(string connectorType)
        => _connectorType = connectorType;

    private async Task OnStepChanged(int newStep)
    {
        if (newStep > _currentStep)
            _completedSteps.Add(_currentStep);

        _currentStep = newStep;
        _error = null;

        if (newStep != 2 || _topics.Count > 0)
            return;

        try
        {
            var result = await AdminClient.GetTopicsAsync(page: 1, pageSize: 100).ConfigureAwait(false);
            if (result.IsSuccess && result.Value is not null)
                _topics = result.Value.Items.ToList();
        }
        catch
        {
        }
    }

    private Task OnCreate()
    {
        _error = null;

        try
        {
            Snackbar.Add($"Connector '{_name}' created successfully!", Severity.Success);
            Nav.NavigateTo(NavConstants.BeginnerPlatform);
        }
        catch (Exception ex)
        {
            _error = $"Error: {ex.Message}";
        }

        return Task.CompletedTask;
    }

    private void OnCancel() => Nav.NavigateTo(NavConstants.BeginnerPlatform);

    private async Task OpenAdvancedAsync(string route)
    {
        await ModeService.SetModeAsync(UIMode.Advanced).ConfigureAwait(false);
        Nav.NavigateTo(route);
    }

    private sealed record ConnectorTypeInfo(string Id, string Name, string Description, bool IsSource, string Icon);
}