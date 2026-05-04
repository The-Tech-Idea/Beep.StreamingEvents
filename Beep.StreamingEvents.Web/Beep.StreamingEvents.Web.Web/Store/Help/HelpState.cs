using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Help;

public record HelpState
{
    public HashSet<string> DismissedKeys { get; init; } = new();
    public HashSet<string> PinnedConcepts { get; init; } = new();
}

public sealed record DismissHelpAction(string Key);
public sealed record PinConceptAction(string Key);

public sealed class HelpReducers
{
    [ReducerMethod]
    public static HelpState ReduceDismissHelpAction(HelpState state, DismissHelpAction action)
    {
        var dismissed = new HashSet<string>(state.DismissedKeys) { action.Key };
        return state with { DismissedKeys = dismissed };
    }

    [ReducerMethod]
    public static HelpState ReducePinConceptAction(HelpState state, PinConceptAction action)
    {
        var pinned = new HashSet<string>(state.PinnedConcepts);
        if (pinned.Contains(action.Key)) pinned.Remove(action.Key); else pinned.Add(action.Key);
        return state with { PinnedConcepts = pinned };
    }
}
