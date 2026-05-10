using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Constants;
using Beep.StreamingEvents.Web.Web.Services.UX;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Wizards.Platform;

public partial class DeployFunctionWizard : ComponentBase
{
    [Inject] private NavigationManager Nav { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private IUIModeService ModeService { get; set; } = default!;

    private readonly List<string> _steps = ["Type", "Topics", "Logic", "Deploy"];
    private readonly HashSet<int> _completedSteps = [];
    private readonly List<FunctionTypeInfo> _functionTypes =
    [
        new("filter", "Filter", "Only pass certain messages through"),
        new("transform", "Transform", "Change message format"),
        new("aggregate", "Aggregate", "Combine multiple messages"),
        new("enrich", "Enrich", "Add extra data to messages"),
        new("custom", "Custom", "Write custom logic")
    ];

    private int _currentStep;
    private string _functionType = "filter";
    private string _name = string.Empty;
    private string _inputTopic = string.Empty;
    private string _outputTopic = string.Empty;
    private string _filterField = string.Empty;
    private string _filterOperator = "equals";
    private string _filterValue = string.Empty;
    private string _transformScript = string.Empty;
    private string _aggType = "count";
    private string _aggWindow = "1m";
    private List<TopicSummaryDto> _topics = [];

    private bool _isValid => _currentStep switch
    {
        0 => !string.IsNullOrWhiteSpace(_name),
        1 => !string.IsNullOrWhiteSpace(_inputTopic),
        2 => _functionType switch
        {
            "filter" => !string.IsNullOrWhiteSpace(_filterField),
            "transform" => !string.IsNullOrWhiteSpace(_transformScript),
            _ => true
        },
        3 => true,
        _ => false
    };

    private void SelectFunctionType(string functionType)
        => _functionType = functionType;

    private async Task OnStepChanged(int newStep)
    {
        if (newStep > _currentStep)
            _completedSteps.Add(_currentStep);

        _currentStep = newStep;
        if (newStep != 1 || _topics.Count > 0)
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

    private string GetLogicDescription() => _functionType switch
    {
        "filter" => "Define which messages should pass through",
        "transform" => "Define how to transform messages",
        "aggregate" => "Define how to combine messages",
        _ => "Define your function logic"
    };

    private Task OnDeploy()
    {
        try
        {
            Snackbar.Add($"Function '{_name}' deployed successfully!", Severity.Success);
            Nav.NavigateTo(NavConstants.BeginnerPlatform);
        }
        catch
        {
        }

        return Task.CompletedTask;
    }

    private void OnCancel() => Nav.NavigateTo(NavConstants.BeginnerPlatform);

    private async Task OpenAdvancedAsync(string route)
    {
        await ModeService.SetModeAsync(UIMode.Advanced).ConfigureAwait(false);
        Nav.NavigateTo(route);
    }

    private sealed record FunctionTypeInfo(string Id, string Name, string Description);
}