using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Wizard;

public sealed class WizardReducers
{
    [ReducerMethod]
    public static WizardState ReduceStartWizardAction(WizardState state, StartWizardAction action) =>
        state with
        {
            ActiveWizardId = action.WizardId,
            CurrentStep = 0,
            TotalSteps = action.TotalSteps,
            StepValidation = new Dictionary<int, bool>(),
            IsComplete = false
        };

    [ReducerMethod]
    public static WizardState ReduceNextStepAction(WizardState state, NextStepAction action) =>
        state with { CurrentStep = state.CurrentStep < state.TotalSteps - 1 ? state.CurrentStep + 1 : state.CurrentStep };

    [ReducerMethod]
    public static WizardState ReducePreviousStepAction(WizardState state, PreviousStepAction action) =>
        state with { CurrentStep = state.CurrentStep > 0 ? state.CurrentStep - 1 : state.CurrentStep };

    [ReducerMethod]
    public static WizardState ReduceCompleteWizardAction(WizardState state, CompleteWizardAction action) =>
        state with { IsComplete = true, CurrentStep = state.TotalSteps };

    [ReducerMethod]
    public static WizardState ReduceCancelWizardAction(WizardState state, CancelWizardAction action) =>
        new();

    [ReducerMethod]
    public static WizardState ReduceMarkStepValidAction(WizardState state, MarkStepValidAction action)
    {
        var validation = new Dictionary<int, bool>(state.StepValidation);
        validation[action.Step] = action.IsValid;
        return state with { StepValidation = validation };
    }
}
