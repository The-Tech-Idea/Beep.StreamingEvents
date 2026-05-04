namespace Beep.StreamingEvents.Web.Web.Services.UX;

public sealed class WizardStateChangedEventArgs : EventArgs
{
    public string? WizardId { get; init; }
    public int CurrentStep { get; init; }
    public int TotalSteps { get; init; }
    public bool CanProceed { get; init; }
    public bool CanGoBack { get; init; }
    public bool IsComplete { get; init; }
    public IReadOnlyDictionary<int, bool> StepValidation { get; init; } = new Dictionary<int, bool>();
}

public interface IWizardNavigationService
{
    string? ActiveWizardId { get; }
    int CurrentStep { get; }
    int TotalSteps { get; }
    bool CanProceed { get; }
    bool CanGoBack { get; }
    bool IsComplete { get; }
    Task StartWizardAsync(string wizardId, int totalSteps, CancellationToken ct = default);
    Task NextStepAsync(CancellationToken ct = default);
    Task PreviousStepAsync(CancellationToken ct = default);
    Task CompleteWizardAsync(CancellationToken ct = default);
    Task CancelWizardAsync(CancellationToken ct = default);
    Task MarkStepValidAsync(int step, bool isValid, CancellationToken ct = default);
    event EventHandler<WizardStateChangedEventArgs>? StateChanged;
}

public sealed class WizardNavigationService : IWizardNavigationService
{
    private string? _wizardId;
    private int _currentStep;
    private int _totalSteps;
    private readonly Dictionary<int, bool> _stepValidation = new();

    public string? ActiveWizardId => _wizardId;
    public int CurrentStep => _currentStep;
    public int TotalSteps => _totalSteps;
    public bool CanProceed => _currentStep < _totalSteps - 1 && IsValid(_currentStep);
    public bool CanGoBack => _currentStep > 0;
    public bool IsComplete => _currentStep >= _totalSteps;

    public event EventHandler<WizardStateChangedEventArgs>? StateChanged;

    private bool IsValid(int step) => !_stepValidation.TryGetValue(step, out var valid) || valid;

    public Task StartWizardAsync(string wizardId, int totalSteps, CancellationToken ct = default)
    {
        _wizardId = wizardId;
        _totalSteps = totalSteps;
        _currentStep = 0;
        _stepValidation.Clear();
        RaiseStateChanged();
        return Task.CompletedTask;
    }

    public Task NextStepAsync(CancellationToken ct = default)
    {
        if (CanProceed && _currentStep < _totalSteps - 1)
        {
            _currentStep++;
            RaiseStateChanged();
        }
        return Task.CompletedTask;
    }

    public Task PreviousStepAsync(CancellationToken ct = default)
    {
        if (CanGoBack)
        {
            _currentStep--;
            RaiseStateChanged();
        }
        return Task.CompletedTask;
    }

    public Task CompleteWizardAsync(CancellationToken ct = default)
    {
        _currentStep = _totalSteps;
        RaiseStateChanged();
        return Task.CompletedTask;
    }

    public Task CancelWizardAsync(CancellationToken ct = default)
    {
        _wizardId = null;
        _currentStep = 0;
        _totalSteps = 0;
        _stepValidation.Clear();
        RaiseStateChanged();
        return Task.CompletedTask;
    }

    public Task MarkStepValidAsync(int step, bool isValid, CancellationToken ct = default)
    {
        _stepValidation[step] = isValid;
        RaiseStateChanged();
        return Task.CompletedTask;
    }

    private void RaiseStateChanged() =>
        StateChanged?.Invoke(this, new WizardStateChangedEventArgs
        {
            WizardId = _wizardId,
            CurrentStep = _currentStep,
            TotalSteps = _totalSteps,
            CanProceed = CanProceed,
            CanGoBack = CanGoBack,
            IsComplete = IsComplete,
            StepValidation = new Dictionary<int, bool>(_stepValidation)
        });
}
