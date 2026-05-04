using Fluxor;

namespace Beep.StreamingEvents.Web.Web.Store.Demo;

public record DemoModeState
{
    public bool IsActive { get; init; }
    public string? Scenario { get; init; }
    public bool DemoDataLoaded { get; init; }
    public bool IsLoading { get; init; }
}

public sealed record EnableDemoAction(string Scenario = "default");
public sealed record DisableDemoAction;
public sealed record LoadDemoDataAction;
public sealed record DemoDataLoadedAction;

public sealed class DemoReducers
{
    [ReducerMethod]
    public static DemoModeState ReduceEnableDemoAction(DemoModeState state, EnableDemoAction action) =>
        state with { IsActive = true, Scenario = action.Scenario, IsLoading = true };

    [ReducerMethod]
    public static DemoModeState ReduceDisableDemoAction(DemoModeState state, DisableDemoAction action) =>
        new();

    [ReducerMethod]
    public static DemoModeState ReduceDemoDataLoadedAction(DemoModeState state, DemoDataLoadedAction action) =>
        state with { DemoDataLoaded = true, IsLoading = false };
}
