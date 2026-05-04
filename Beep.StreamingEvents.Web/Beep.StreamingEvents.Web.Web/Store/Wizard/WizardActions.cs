namespace Beep.StreamingEvents.Web.Web.Store.Wizard;

public sealed record StartWizardAction(string WizardId, int TotalSteps);
public sealed record NextStepAction;
public sealed record PreviousStepAction;
public sealed record CompleteWizardAction;
public sealed record CancelWizardAction;
public sealed record MarkStepValidAction(int Step, bool IsValid);
