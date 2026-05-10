using System.Text.RegularExpressions;
using Beep.StreamingEvents.Web.Contracts.Services;
using Beep.StreamingEvents.Web.Web.Components.Shared.Beginner;
using Beep.StreamingEvents.Web.Web.Constants;
using Beep.StreamingEvents.Web.Web.Services.UX;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

namespace Beep.StreamingEvents.Web.Web.Components.Wizards.Topics;

public partial class CreateTopicWizard : BeginnerClusterScopedComponentBase
{
    [Inject] private IStreamingAdminClient AdminClient { get; set; } = default!;
    [Inject] private IUIModeService ModeService { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;

    private static readonly List<PurposeOption> _purposes =
    [
        new("events", "Simple Events", "Notifications, logs, basic events", Icons.Material.Filled.Notifications, 1, "7d"),
        new("orders", "Order Processing", "Business transactions, orders", Icons.Material.Filled.ShoppingCart, 4, "30d"),
        new("iot", "IoT Data Stream", "Sensor data, telemetry, analytics", Icons.Material.Filled.SensorWindow, 8, "30d"),
        new("custom", "Custom", "I know exactly what I need", Icons.Material.Filled.Tune, 3, "7d")
    ];

    private readonly List<string> _steps = ["Purpose & Naming", "Configuration", "Review & Create"];
    private readonly HashSet<int> _completedSteps = [];

    private int _currentStep;
    private string? _error;
    private string _topicName = string.Empty;
    private string? _description;
    private string _purpose = "events";
    private int _partitions = 3;
    private string _retention = "7d";
    private int _replication = 1;
    private bool _enableSchema;

    private string TopicsRoute => NavConstants.BeginnerClusterMyTopics(CurrentClusterId);

    private bool _isValid => _currentStep switch
    {
        0 => !string.IsNullOrWhiteSpace(_topicName) && IsValidTopicName(_topicName),
        1 => _partitions >= 1 && _partitions <= 12,
        2 => true,
        _ => false
    };

    private void SelectPurpose(string purposeId)
    {
        _purpose = purposeId;
        ApplyPurposeDefaults();
    }

    private Task OnStepChanged(int newStep)
    {
        if (newStep > _currentStep)
            _completedSteps.Add(_currentStep);

        _currentStep = newStep;
        _error = null;
        return Task.CompletedTask;
    }

    private async Task OnCreate()
    {
        _error = null;

        try
        {
            var vm = new TopicCreateViewModel
            {
                TopicName = _topicName.Trim(),
                PartitionCount = _partitions,
                ReplicationFactor = _replication,
                RetentionMs = ParseRetentionToMs(_retention),
                Config = new Dictionary<string, string>
                {
                    ["beep.ui.purpose"] = _purpose,
                    ["beep.ui.schema_validation"] = _enableSchema.ToString().ToLowerInvariant()
                }
            };

            var result = await AdminClient.CreateTopicAsync(vm).ConfigureAwait(false);
            if (result.IsSuccess)
            {
                Snackbar.Add($"Topic '{_topicName}' created successfully!", Severity.Success);
                Nav.NavigateTo(TopicsRoute);
            }
            else
            {
                _error = result.ErrorMessage ?? "Failed to create topic";
            }
        }
        catch (Exception ex)
        {
            _error = $"Error: {ex.Message}";
        }
    }

    private void OnCancel() => Nav.NavigateTo(ClusterWorkspaceRoute);

    private async Task OpenAdvancedAsync(string route)
    {
        await ModeService.SetModeAsync(UIMode.Advanced).ConfigureAwait(false);
        Nav.NavigateTo(route);
    }

    private void ApplyPurposeDefaults()
    {
        var purpose = _purposes.FirstOrDefault(option => option.Id == _purpose);
        if (purpose is null)
            return;

        _partitions = purpose.DefaultPartitions;
        _retention = purpose.DefaultRetention;
    }

    private static bool IsValidTopicName(string name)
        => !string.IsNullOrWhiteSpace(name) && Regex.IsMatch(name, @"^[a-zA-Z0-9_-]+$");

    private static long? ParseRetentionToMs(string retention) => retention switch
    {
        "1h" => 3_600_000,
        "1d" => 86_400_000,
        "7d" => 604_800_000,
        "30d" => 2_592_000_000,
        "90d" => 7_776_000_000,
        _ => 604_800_000
    };

    private sealed record PurposeOption(
        string Id,
        string Name,
        string Description,
        string Icon,
        int DefaultPartitions,
        string DefaultRetention);
}