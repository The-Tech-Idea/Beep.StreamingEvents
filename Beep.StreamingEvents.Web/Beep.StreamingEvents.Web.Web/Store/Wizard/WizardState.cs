namespace Beep.StreamingEvents.Web.Web.Store.Wizard;

public record WizardState
{
    public string? ActiveWizardId { get; init; }
    public int CurrentStep { get; init; }
    public int TotalSteps { get; init; }
    public Dictionary<int, bool> StepValidation { get; init; } = new();
    public bool IsComplete { get; init; }
    public bool CanProceed => CurrentStep < TotalSteps - 1 && IsValid(CurrentStep);
    public bool CanGoBack => CurrentStep > 0;
    private bool IsValid(int step) => !StepValidation.TryGetValue(step, out var valid) || valid;
}
