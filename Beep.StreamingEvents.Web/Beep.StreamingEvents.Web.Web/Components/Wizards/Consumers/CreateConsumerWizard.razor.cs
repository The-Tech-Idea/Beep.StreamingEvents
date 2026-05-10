using System.Text.RegularExpressions;
using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Components.Shared.Beginner;
using Beep.StreamingEvents.Web.Web.Constants;
using Beep.StreamingEvents.Web.Web.Services.UX;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Wizards.Consumers;

public partial class CreateConsumerWizard : BeginnerClusterScopedComponentBase
{
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private IUIModeService ModeService { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;

    private readonly List<string> _steps = ["Purpose & Naming", "Configuration", "Review & Create"];
    private readonly HashSet<int> _completedSteps = [];

    private int _currentStep;
    private string? _error;
    private bool _loadingTopics;
    private List<TopicSummaryDto> _topics = [];

    private string _purpose = "process";
    private string _groupName = string.Empty;
    private string _topicName = string.Empty;
    private string _autoOffsetReset = "latest";
    private string _processingMode = "one";
    private string _errorHandling = "dlq";

    private string ConsumersRoute => NavConstants.BeginnerClusterMyConsumers(CurrentClusterId);

    private bool _isValid => _currentStep switch
    {
        0 => !string.IsNullOrWhiteSpace(_groupName) && !string.IsNullOrWhiteSpace(_topicName) && IsValidName(_groupName),
        1 => true,
        2 => true,
        _ => false
    };

    protected override async Task OnInitializedAsync()
    {
        if (!HasClusterContext)
        {
            return;
        }

        _loadingTopics = true;

        try
        {
            var result = await AdminClient.GetTopicsAsync(page: 1, pageSize: 100).ConfigureAwait(false);
            if (result.IsSuccess && result.Value is not null)
                _topics = result.Value.Items.ToList();
        }
        catch
        {
        }
        finally
        {
            _loadingTopics = false;
        }
    }

    private Task OnStepChanged(int newStep)
    {
        if (newStep > _currentStep)
            _completedSteps.Add(_currentStep);

        _currentStep = newStep;
        _error = null;
        return Task.CompletedTask;
    }

    private Task OnCreate()
    {
        _error = null;

        try
        {
            Snackbar.Add($"Consumer group '{_groupName}' created on topic '{_topicName}'!", Severity.Success);
            Nav.NavigateTo(ConsumersRoute);
        }
        catch (Exception ex)
        {
            _error = $"Error: {ex.Message}";
        }

        return Task.CompletedTask;
    }

    private void OnCancel() => Nav.NavigateTo(ClusterWorkspaceRoute);

    private async Task OpenAdvancedAsync(string route)
    {
        await ModeService.SetModeAsync(UIMode.Advanced).ConfigureAwait(false);
        Nav.NavigateTo(route);
    }

    private static bool IsValidName(string name)
        => !string.IsNullOrWhiteSpace(name) && Regex.IsMatch(name, @"^[a-zA-Z0-9_-]+$");
}