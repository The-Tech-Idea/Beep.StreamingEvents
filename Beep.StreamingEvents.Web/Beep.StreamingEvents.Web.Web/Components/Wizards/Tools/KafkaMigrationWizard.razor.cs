using Microsoft.AspNetCore.Components;
using MudBlazor;
using Beep.StreamingEvents.Web.Web.Constants;
using Beep.StreamingEvents.Web.Web.Services.Navigation;

namespace Beep.StreamingEvents.Web.Web.Components.Wizards.Tools;

public partial class KafkaMigrationWizard : ComponentBase
{
    private static readonly IReadOnlyList<BreadcrumbItem> _breadcrumbs = BreadcrumbFactory.ToolsMigration();

    [Inject] private NavigationManager Nav { get; set; } = default!;
    [Inject] private ISnackbar Snackbar { get; set; } = default!;

    private readonly List<string> _steps = ["Connect", "Analyze", "Plan", "Execute", "Complete"];
    private readonly HashSet<int> _completedSteps = [];

    private int _currentStep;

    // Step 0: Connection
    private string _bootstrapServers = string.Empty;
    private string _authType = "none";
    private string _username = string.Empty;
    private string _password = string.Empty;
    private string _certPath = string.Empty;
    private bool _testing;
    private bool? _connectionResult;

    // Step 1: Analysis
    private bool _analyzing;
    private ClusterAnalysis? _analysis;
    private readonly HashSet<string> _selectedTopics = [];
    private bool _selectAllTopics;
    private bool _migrateConsumerGroups = true;

    // Step 2: Plan
    private List<MigrationStepInfo> _migrationSteps = [];
    private int _estimatedDurationMinutes;
    private bool _dryRun;

    // Step 3: Execute
    private bool _migrationRunning;
    private bool _migrationPaused;
    private bool _migrationComplete;
    private MigrationStatusInfo? _migrationStatus;

    // Step 4: Results
    private int _topicsMigrated;
    private int _consumerGroupsMigrated;
    private long _messagesTransferred;
    private string _migrationDuration = string.Empty;

    private bool _isValid => _currentStep switch
    {
        0 => !string.IsNullOrWhiteSpace(_bootstrapServers) && _connectionResult == true,
        1 => _selectedTopics.Count > 0,
        2 => true,
        3 => _migrationComplete,
        4 => true,
        _ => false
    };

    private async Task OnStepChanged(int newStep)
    {
        if (newStep > _currentStep)
            _completedSteps.Add(_currentStep);

        _currentStep = newStep;

        if (newStep == 1 && _analysis is null)
            await AnalyzeCluster();

        if (newStep == 2 && _migrationSteps.Count == 0)
            await GeneratePlan();
    }

    private async Task TestConnection()
    {
        _testing = true;
        _connectionResult = null;
        await Task.Delay(1500);
        _testing = false;
        _connectionResult = !string.IsNullOrWhiteSpace(_bootstrapServers);
        StateHasChanged();
    }

    private async Task AnalyzeCluster()
    {
        _analyzing = true;
        await Task.Delay(1000);
        _analysis = new ClusterAnalysis
        {
            TopicCount = 12,
            ConsumerGroupCount = 4,
            TotalMessages = 1_500_000,
            EstimatedSizeBytes = 2_500_000_000,
            Topics =
            [
                new("orders", 6, 500_000),
                new("events", 4, 300_000),
                new("logs", 8, 700_000),
                new("notifications", 2, 50_000)
            ]
        };

        foreach (var topic in _analysis.Topics)
            _selectedTopics.Add(topic.Name);

        _selectAllTopics = true;
        _analyzing = false;
    }

    private Task GeneratePlan()
    {
        _migrationSteps = [];
        foreach (var topic in _selectedTopics)
        {
            _migrationSteps.Add(new MigrationStepInfo($"Create topic '{topic}'", topic, MigrationStepType.CreateTopic, 5));
            _migrationSteps.Add(new MigrationStepInfo($"Transfer data for '{topic}'", topic, MigrationStepType.TransferData, 30));
        }

        if (_migrateConsumerGroups)
            _migrationSteps.Add(new MigrationStepInfo("Migrate consumer groups", string.Empty, MigrationStepType.MigrateConsumerGroup, 15));

        _estimatedDurationMinutes = (int)Math.Ceiling(_migrationSteps.Sum(step => step.EstimatedDurationSeconds) / 60.0);
        return Task.CompletedTask;
    }

    private async Task StartMigration()
    {
        _migrationRunning = true;
        _migrationComplete = false;
        var startTime = DateTime.Now;

        for (int index = 0; index < _migrationSteps.Count; index++)
        {
            if (_migrationPaused)
            {
                while (_migrationPaused)
                    await Task.Delay(500);
            }

            _migrationStatus = new MigrationStatusInfo
            {
                CurrentStep = index + 1,
                TotalSteps = _migrationSteps.Count,
                ProgressPercent = ((index + 1) / (double)_migrationSteps.Count) * 100,
                CurrentMessage = _migrationSteps[index].Description,
                MessagesTransferred = (long)((index + 1) / (double)_migrationSteps.Count * _analysis!.TotalMessages)
            };

            await Task.Delay(800);
            StateHasChanged();
        }

        _migrationRunning = false;
        _migrationComplete = true;
        _topicsMigrated = _selectedTopics.Count;
        _consumerGroupsMigrated = _migrateConsumerGroups ? 4 : 0;
        _messagesTransferred = _analysis!.TotalMessages;
        _migrationDuration = $"{(DateTime.Now - startTime).TotalSeconds:F0} seconds";
        StateHasChanged();
    }

    private void PauseMigration()
    {
        _migrationPaused = !_migrationPaused;
        StateHasChanged();
    }

    private void CancelMigration()
    {
        _migrationRunning = false;
        _migrationComplete = false;
        StateHasChanged();
    }

    private void OnSelectAllTopicsChanged(bool value)
    {
        _selectAllTopics = value;
        if (value)
        {
            foreach (var topic in _analysis!.Topics)
                _selectedTopics.Add(topic.Name);
        }
        else
        {
            _selectedTopics.Clear();
        }
    }

    private void ToggleTopic(string name, bool selected)
    {
        if (selected)
            _selectedTopics.Add(name);
        else
            _selectedTopics.Remove(name);

        _selectAllTopics = _selectedTopics.Count == _analysis!.Topics.Count;
    }

    private void OnFinish() => Nav.NavigateTo(NavConstants.Topics);

    private void OnCancel() => Nav.NavigateTo(NavConstants.Tools);

    private static string FormatBytes(long bytes) => bytes switch
    {
        >= 1_000_000_000 => $"{bytes / 1_000_000_000.0:F1} GB",
        >= 1_000_000 => $"{bytes / 1_000_000.0:F1} MB",
        _ => $"{bytes / 1_000.0:F1} KB"
    };

    private static Color GetMigrationStepColor(MigrationStepType stepType) => stepType switch
    {
        MigrationStepType.CreateTopic => Color.Success,
        MigrationStepType.TransferData => Color.Primary,
        MigrationStepType.MigrateConsumerGroup => Color.Warning,
        _ => Color.Default
    };

    private static string GetMigrationStepIcon(MigrationStepType stepType) => stepType switch
    {
        MigrationStepType.CreateTopic => Icons.Material.Filled.Create,
        MigrationStepType.TransferData => Icons.Material.Filled.SyncAlt,
        MigrationStepType.MigrateConsumerGroup => Icons.Material.Filled.Group,
        _ => Icons.Material.Filled.Info,
    };

    private sealed record ClusterAnalysis
    {
        public int TopicCount { get; init; }
        public int ConsumerGroupCount { get; init; }
        public long TotalMessages { get; init; }
        public long EstimatedSizeBytes { get; init; }
        public List<TopicInfo> Topics { get; init; } = [];
    }

    private sealed record TopicInfo(string Name, int PartitionCount, long MessageCount);

    private sealed record MigrationStepInfo(string Description, string TopicName, MigrationStepType Type, int EstimatedDurationSeconds);

    private sealed record MigrationStatusInfo
    {
        public int CurrentStep { get; init; }
        public int TotalSteps { get; init; }
        public double ProgressPercent { get; init; }
        public string? CurrentMessage { get; init; }
        public long MessagesTransferred { get; init; }
    }

    private enum MigrationStepType
    {
        CreateTopic,
        TransferData,
        MigrateConsumerGroup
    }
}