using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Onboarding;

public record OnboardingState
{
    public bool HasCompletedTour { get; init; }
    public DateTime? TourLastCompletedAt { get; init; }
    public HashSet<string> DismissedCards { get; init; } = new();
    public int CurrentStep { get; init; }
}

public sealed record CompleteTourAction;
public sealed record DismissCardAction(string CardId);
public sealed record ResetOnboardingAction;

public sealed class OnboardingReducers
{
    [ReducerMethod]
    public static OnboardingState ReduceCompleteTourAction(OnboardingState state, CompleteTourAction action) =>
        state with { HasCompletedTour = true, TourLastCompletedAt = DateTime.UtcNow };

    [ReducerMethod]
    public static OnboardingState ReduceDismissCardAction(OnboardingState state, DismissCardAction action)
    {
        var dismissed = new HashSet<string>(state.DismissedCards) { action.CardId };
        return state with { DismissedCards = dismissed };
    }

    [ReducerMethod]
    public static OnboardingState ReduceResetOnboardingAction(OnboardingState state, ResetOnboardingAction action) =>
        new();
}
